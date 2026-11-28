using System.Text.Json.Serialization;

namespace SwimLog.Web.Domain;

public sealed class WorkoutSection
{
    public SectionType Type { get; set; }

    /// <summary>Optional display name, mainly for <see cref="SectionType.Other"/>.</summary>
    public string? Name { get; set; }

    public List<SetItem> Items { get; set; } = [];

    [JsonIgnore]
    public int TotalDistance => Items.Sum(i => i.TotalDistance);
}
