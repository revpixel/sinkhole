using Sinkhole.Core;
using static Sinkhole.Core.DashboardSection;

namespace Sinkhole.Tests;

public sealed class LayoutTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"sinkhole-{Guid.NewGuid():N}", "settings.json");
    public void Dispose() { if (Directory.Exists(Path.GetDirectoryName(_path))) Directory.Delete(Path.GetDirectoryName(_path)!, true); }

    private static DashboardSection[] Order(DashboardLayout layout) => [.. layout.Sections.Select(s => s.Id)];

    private DashboardLayout Load(string layout)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, $$"""{ "Address": "https://pi.hole", "ProtectedPassword": "kept"{{layout}} }""");
        var settings = new SettingsFile(_path).Load();
        Assert.Equal(("https://pi.hole", "kept"), (settings.Address, settings.ProtectedPassword));
        return settings.Dashboard;
    }

    [Fact]
    public void Everything_shows_in_the_usual_order_by_default()
    {
        Assert.Equal([Summary, Traffic, TopDomains, TopClients, Activity, QueryTypes, Upstreams, Server], Order(DashboardLayout.Default));
        Assert.All(DashboardLayout.Default.Sections, s => Assert.True(s.Visible));
        Assert.Equal([1, 1, 2, 1, 2, 1], DashboardLayout.Rows([.. DashboardLayout.Default.Sections.Select(s => s.Full)], wide: true));
        Assert.Same(DashboardLayout.Default, new Settings().Dashboard);
    }

    [Fact]
    public void Hiding_and_widening_keep_the_place_and_moving_keeps_the_rest()
    {
        foreach (var id in Enum.GetValues<DashboardSection>())
        {
            var wide = DashboardLayout.Default.With(new SectionLayout(id, Visible: true, Full: true));
            var hidden = wide.With(new SectionLayout(id, Visible: false, Full: true));
            Assert.Equal(Order(DashboardLayout.Default), Order(hidden));
            Assert.Equal(wide, hidden.With(new SectionLayout(id, Visible: true, Full: true)));

            var moved = hidden.Move(id, 0);
            Assert.Equal(new SectionLayout(id, false, true), moved.Sections[0]);
            Assert.Equal(Order(hidden).Where(x => x != id), Order(moved).Skip(1));
        }
        Assert.Equal(Server, DashboardLayout.Default.Move(Server, 99).Sections[^1].Id);
        Assert.Equal(Summary, DashboardLayout.Default.Move(Summary, -5).Sections[0].Id);
    }

    [Theory]
    [InlineData("", true, "")]
    [InlineData("A", true, "1")]
    [InlineData("AA", true, "2")]
    [InlineData("AAA", true, "21")]
    [InlineData("AFA", true, "111")]
    [InlineData("FAAF", true, "121")]
    [InlineData("AAAA", false, "1111")]
    public void Willing_neighbours_share_a_row_when_there_is_room(string sections, bool wide, string rows) =>
        Assert.Equal(rows, string.Concat(DashboardLayout.Rows([.. sections.Select(c => c == 'F')], wide)));

    [Fact]
    public void Survives_a_restart()
    {
        var file = new SettingsFile(_path);
        var layout = DashboardLayout.Default.Move(Server, 0).With(new SectionLayout(TopDomains, false, true));
        file.Save(new Settings { Dashboard = layout });
        Assert.Equal(layout, file.Load().Dashboard);

        // An untouched layout isn't written down, so a later default reaches it.
        file.Save(new Settings());
        Assert.Contains("\"Dashboard\": null", File.ReadAllText(_path));
        Assert.Equal(DashboardLayout.Default, file.Load().Dashboard);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""", "Dashboard": null""")]
    [InlineData(""", "Dashboard": "nonsense" """)]
    [InlineData(""", "Dashboard": { "Id": "Summary" }""")]
    [InlineData(""", "Dashboard": []""")]
    [InlineData(""", "Dashboard": [1, null, "Server", [], {}, { "Id": 3 }, { "Id": "3" }, { "Id": "server" }, { "Id": "Weather" }]""")]
    public void Missing_or_damaged_layouts_give_the_default_and_spare_the_rest(string layout) =>
        Assert.Equal(DashboardLayout.Default, Load(layout));

    [Fact]
    public void Repairs_what_it_can()
    {
        var layout = Load("""
            , "Dashboard": [ { "Id": "Upstreams", "Visible": false, "Full": true }, { "Id": "Weather" }, { "Id": "Summary", "Visible": "maybe" },
              { "Id": "Upstreams", "Visible": true }, { "Id": "TopDomains" } ]
            """);
        // The missing ones follow the section they usually follow.
        Assert.Equal([Upstreams, Server, Summary, Traffic, TopDomains, TopClients, Activity, QueryTypes], Order(layout));
        Assert.Equal(new SectionLayout(Upstreams, false, true), layout.Sections[0]);
        Assert.Equal(new SectionLayout(Summary, true, true), layout.Sections[2]);
        Assert.Equal(new SectionLayout(TopDomains, true, false), layout.Sections[4]);
    }
}
