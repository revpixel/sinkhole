using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sinkhole.Core;

/// <summary>
/// The parts of the overview, in their usual order. The names are saved in the settings file, so don't rename them. A new
/// one can go anywhere: existing layouts get it after the section it follows here.
/// </summary>
public enum DashboardSection { Summary, Traffic, TopDomains, TopClients, Activity, QueryTypes, Upstreams, Server }

/// <param name="Full">Always has a row to itself. Otherwise it shares one with a neighbour that doesn't mind either, if there is room.</param>
public sealed record SectionLayout(DashboardSection Id, bool Visible, bool Full);

/// <summary>Which sections of the overview show, in what order and how wide. Always holds every section exactly once.</summary>
[JsonConverter(typeof(Converter))]
public sealed class DashboardLayout : IEquatable<DashboardLayout>
{
    public static DashboardLayout Default { get; } = new([.. Enum.GetValues<DashboardSection>().Select(Usual)]);

    public IReadOnlyList<SectionLayout> Sections { get; }
    public bool IsDefault => Equals(Default);

    private DashboardLayout(IReadOnlyList<SectionLayout> sections) => Sections = sections;

    private static SectionLayout Usual(DashboardSection id) => new(id, Visible: true, Full: id is DashboardSection.Summary
        or DashboardSection.Traffic or DashboardSection.Activity or DashboardSection.Server);

    /// <summary>Makes a whole layout of whatever was saved: the first of any duplicates counts, and missing sections are added.</summary>
    public static DashboardLayout From(IEnumerable<SectionLayout> saved)
    {
        var sections = saved.DistinctBy(s => s.Id).ToList();
        foreach (var id in Enum.GetValues<DashboardSection>())
        {
            if (sections.Any(s => s.Id == id)) continue;
            // The one before it is always there by now. The first goes to the top.
            sections.Insert(sections.FindIndex(s => s.Id == id - 1) + 1, Usual(id));
        }
        return new DashboardLayout(sections);
    }

    public DashboardLayout With(SectionLayout changed) => new([.. Sections.Select(s => s.Id == changed.Id ? changed : s)]);

    public DashboardLayout Move(DashboardSection id, int place)
    {
        var sections = Sections.ToList();
        var section = sections.Single(s => s.Id == id);
        sections.Remove(section);
        sections.Insert(Math.Clamp(place, 0, sections.Count), section);
        return new DashboardLayout(sections);
    }

    /// <summary>How many sections go in each row, for the ones that show, in order. Nothing leaves a gap: without a willing
    /// neighbour a section gets the whole row.</summary>
    public static List<int> Rows(IReadOnlyList<bool> full, bool wide)
    {
        var rows = new List<int>();
        for (var i = 0; i < full.Count; i += rows[^1])
            rows.Add(wide && !full[i] && i + 1 < full.Count && !full[i + 1] ? 2 : 1);
        return rows;
    }

    public bool Equals(DashboardLayout? other) => other is not null && Sections.SequenceEqual(other.Sections);
    public override bool Equals(object? other) => Equals(other as DashboardLayout);
    public override int GetHashCode() => Sections.Aggregate(0, HashCode.Combine);

    /// <summary>Never fails, whatever is in the file: a damaged layout mustn't take the connection settings down with it.</summary>
    private sealed class Converter : JsonConverter<DashboardLayout>
    {
        public override bool HandleNull => true;

        public override DashboardLayout Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var saved = JsonElement.ParseValue(ref reader);
            return saved.ValueKind != JsonValueKind.Array ? Default : From(saved.EnumerateArray().Select(Section).OfType<SectionLayout>());
        }

        private static SectionLayout? Section(JsonElement saved)
        {
            // By name only. Enum.Parse would also take numbers.
            if (saved.ValueKind != JsonValueKind.Object || !saved.TryGetProperty("Id", out var name) || name.ValueKind != JsonValueKind.String) return null;
            var found = Enum.GetValues<DashboardSection>().Where(id => id.ToString() == name.GetString()).ToList();
            if (found.Count == 0) return null;
            var usual = Usual(found[0]);
            bool Flag(string property, bool otherwise) => saved.TryGetProperty(property, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? v.GetBoolean() : otherwise;
            return new SectionLayout(usual.Id, Flag("Visible", usual.Visible), Flag("Full", usual.Full));
        }

        public override void Write(Utf8JsonWriter writer, DashboardLayout value, JsonSerializerOptions options)
        {
            // Someone who never changed it should get a better default, if there ever is one.
            if (value.IsDefault) { writer.WriteNullValue(); return; }
            writer.WriteStartArray();
            foreach (var section in value.Sections)
            {
                writer.WriteStartObject();
                writer.WriteString("Id", section.Id.ToString());
                writer.WriteBoolean("Visible", section.Visible);
                writer.WriteBoolean("Full", section.Full);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
    }
}
