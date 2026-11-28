using System.Text.Json.Serialization;

namespace SwimLog.Web.Domain;

/// <summary>
/// A node in a section's set tree. Either a <see cref="SwimItem"/> (leaf) or a
/// <see cref="GroupItem"/> (a block of items repeated N times).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(SwimItem), "swim")]
[JsonDerivedType(typeof(GroupItem), "group")]
public abstract class SetItem
{
    public int Repeat { get; set; } = 1;

    /// <summary>Send-off interval, e.g. "@1:30".</summary>
    public TimeSpan? SendOff { get; set; }

    /// <summary>Fixed rest after each rep / round, e.g. ":30 rest".</summary>
    public TimeSpan? RestAfter { get; set; }

    public string? Notes { get; set; }

    [JsonIgnore]
    public abstract int TotalDistance { get; }
}

/// <summary>A distance swum <see cref="SetItem.Repeat"/> times, e.g. "3 x 300 @ 4:30".</summary>
public sealed class SwimItem : SetItem
{
    public int Distance { get; set; }
    public Activity Activity { get; set; } = Activity.Swim;
    public Stroke Stroke { get; set; } = Stroke.Free;
    public Effort? Effort { get; set; }
    public EffortPattern Pattern { get; set; } = EffortPattern.Steady;
    public Equipment Equipment { get; set; } = Equipment.None;

    /// <summary>
    /// Continuous parts of a single rep (no rest between them), e.g. a 300 broken
    /// 150 easy / 100 strong / 50 race. When present, must sum to <see cref="Distance"/>.
    /// </summary>
    public List<Segment> Segments { get; set; } = [];

    public override int TotalDistance => Repeat * Distance;
}

/// <summary>A block of items repeated <see cref="SetItem.Repeat"/> times, e.g. "3 rounds of ...".</summary>
public sealed class GroupItem : SetItem
{
    public List<SetItem> Children { get; set; } = [];

    public override int TotalDistance => Repeat * Children.Sum(c => c.TotalDistance);
}

/// <summary>
/// A continuous portion of one rep. Stroke/activity default to the parent swim's when null.
/// Properties are settable so the editor can bind to them directly.
/// </summary>
public sealed record Segment
{
    public int Distance { get; set; }
    public Effort Effort { get; set; }
    public Stroke? Stroke { get; set; }
    public Activity? Activity { get; set; }
    public string? Notes { get; set; }
}
