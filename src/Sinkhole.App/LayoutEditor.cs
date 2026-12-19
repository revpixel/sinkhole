using System.Collections.ObjectModel;
using Sinkhole.Core;

namespace Sinkhole.App;

/// <summary>One line in the list of sections.</summary>
public sealed class SectionRow(LayoutEditor editor, DashboardSection id) : Observable
{
    private bool _dragged;

    public DashboardSection Id { get; } = id;
    public string Name { get; } = id switch
    {
        DashboardSection.Summary => "Summary",
        DashboardSection.Traffic => "Queries chart",
        DashboardSection.TopDomains => "Top domains",
        DashboardSection.TopClients => "Top clients",
        DashboardSection.Activity => "Client activity",
        DashboardSection.QueryTypes => "Query types",
        DashboardSection.Upstreams => "Upstream servers",
        DashboardSection.Server => "Your Pi-hole",
        _ => id.ToString(),
    };

    private SectionLayout Saved => editor.Layout.Sections.Single(s => s.Id == Id);
    public bool Visible { get => Saved.Visible; set { if (value != Visible) editor.Change(Saved with { Visible = value }); } }
    public bool Full { get => Saved.Full; set { if (value != Full) editor.Change(Saved with { Full = value }); } }
    public bool Auto { get => !Full; set => Full = !value; }
    public bool Dragged { get => _dragged; set => Set(ref _dragged, value); }

    public string ShowLabel => $"Show {Name}";
    public string AutoLabel => $"{Name}: automatic width";
    public string FullLabel => $"{Name}: full width";
    public string UpLabel => $"Move {Name} up";
    public string DownLabel => $"Move {Name} down";

    public void Refresh() => Changed(nameof(Visible), nameof(Full), nameof(Auto));
}

/// <summary>Arranging the overview. It only ever touches this PC's settings file, never the Pi-hole.</summary>
public sealed class LayoutEditor : Observable
{
    private readonly Action<DashboardLayout> _save;
    private bool _active;
    private string _status = "";

    public LayoutEditor(DashboardLayout layout, Action<DashboardLayout> save)
    {
        (Layout, _save) = (layout, save);
        Rows = [.. layout.Sections.Select(s => new SectionRow(this, s.Id))];
        Done = new Command(() => Active = false);
        Reset = new Command(() => { Apply(DashboardLayout.Default); Save(); Status = "Back to the default layout."; }, () => !Layout.IsDefault);
        Up = new Command<SectionRow>(r => Step(r, -1), r => Rows.IndexOf(r) > 0);
        Down = new Command<SectionRow>(r => Step(r, 1), r => Rows.IndexOf(r) < Rows.Count - 1);
    }

    /// <summary>Raised after every change, also while dragging.</summary>
    public event Action? Arranged;

    public DashboardLayout Layout { get; private set; }
    public ObservableCollection<SectionRow> Rows { get; }
    public bool NothingShows => Layout.Sections.All(s => !s.Visible);

    public Command Done { get; }
    public Command Reset { get; }
    public Command<SectionRow> Up { get; }
    public Command<SectionRow> Down { get; }

    public bool Active { get => _active; set { if (Set(ref _active, value)) Status = ""; } }

    /// <summary>What just happened, for the screen and for screen readers.</summary>
    public string Status { get => _status; private set => Set(ref _status, value); }

    public void Change(SectionLayout section)
    {
        Apply(Layout.With(section));
        Save();
        var name = Rows.Single(r => r.Id == section.Id).Name;
        Status = !section.Visible ? $"{name} is hidden." : $"{name} shows, {(section.Full ? "full" : "automatic")} width.";
    }

    private void Step(SectionRow row, int by) { MoveTo(row, Rows.IndexOf(row) + by); Save(); }

    /// <summary>Doesn't save: a drag passes many places on its way.</summary>
    public void MoveTo(SectionRow row, int place)
    {
        Apply(Layout.Move(row.Id, place));
        Status = $"{row.Name} is now {Rows.IndexOf(row) + 1} of {Rows.Count}.";
    }

    public void Apply(DashboardLayout layout)
    {
        if (layout.Equals(Layout)) return;
        Layout = layout;
        for (var i = 0; i < layout.Sections.Count; i++)
        {
            var from = Rows.IndexOf(Rows.Single(r => r.Id == layout.Sections[i].Id));
            if (from != i) Rows.Move(from, i);
        }
        foreach (var row in Rows) row.Refresh();
        Changed(nameof(NothingShows));
        Arranged?.Invoke();
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    public void Save() => _save(Layout);
}
