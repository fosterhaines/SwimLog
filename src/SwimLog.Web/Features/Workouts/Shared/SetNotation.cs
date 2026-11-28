using SwimLog.Web.Domain;
using SwimLog.Web.Features.Shared;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// Compact text for sets, the way you'd write them on a whiteboard:
/// <c>3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest</c>.
/// Defaults (swim, free, steady) are left out.
/// </summary>
public static class SetNotation
{
    public static string Describe(SwimItem swim, bool includeSegments = true, bool includeNotes = false)
    {
        var parts = new List<string> { swim.Repeat > 1 ? $"{swim.Repeat}x{swim.Distance}" : $"{swim.Distance}" };

        if (swim.Activity != Activity.Swim) parts.Add(Lower(swim.Activity));
        if (swim.Stroke != Stroke.Free) parts.Add(StrokeText(swim.Stroke));
        if (swim.Effort is { } effort) parts.Add(Lower(effort));
        if (swim.Pattern != EffortPattern.Steady) parts.Add(Labels.Pattern(swim.Pattern).ToLowerInvariant());
        if (swim.Equipment != Equipment.None) parts.Add("w/ " + EquipmentText(swim.Equipment));
        if (swim.SendOff is { } sendOff) parts.Add("@" + TimeText.Format(sendOff));
        if (swim.RestAfter is { } rest) parts.Add(TimeText.FormatShort(rest) + " rest");

        var text = string.Join(' ', parts);
        if (includeSegments && swim.Segments.Count > 0)
            text += " [" + string.Join(" / ", swim.Segments.Select(s => Describe(s, includeNotes))) + "]";
        return text + NotesSuffix(swim.Notes, includeNotes);
    }

    public static string Describe(Segment segment) => Describe(segment, includeNotes: false);

    public static string Describe(Segment segment, bool includeNotes)
    {
        var parts = new List<string> { $"{segment.Distance}" };
        if (segment.Activity is { } activity) parts.Add(Lower(activity));
        if (segment.Stroke is { } stroke) parts.Add(StrokeText(stroke));
        parts.Add(Lower(segment.Effort));
        return string.Join(' ', parts) + NotesSuffix(segment.Notes, includeNotes);
    }

    /// <summary>Header text for a group, e.g. "3 rounds · 1:00 rest".</summary>
    public static string DescribeGroup(GroupItem group)
    {
        var text = group.Repeat == 1 ? "1 round" : $"{group.Repeat} rounds";
        if (group.RestAfter is { } rest) text += $" · {TimeText.FormatShort(rest)} rest";
        return text;
    }

    /// <param name="includeNotes">Append notes in quotes: the full-fidelity form <see cref="SetShorthand"/> reads back.</param>
    public static string Inline(SetItem item, bool includeNotes = false) => item switch
    {
        SwimItem swim => Describe(swim, includeNotes: includeNotes),
        GroupItem group =>
            (group.Repeat > 1 ? $"{group.Repeat}x" : "")
            + "{" + Inline(group.Children, includeNotes) + "}"
            + (group.SendOff is { } sendOff ? $" @{TimeText.Format(sendOff)}" : "")
            + (group.RestAfter is { } rest ? $" {TimeText.FormatShort(rest)} rest" : "")
            + NotesSuffix(group.Notes, includeNotes),
        _ => "",
    };

    public static string Inline(IEnumerable<SetItem> items, bool includeNotes = false) =>
        string.Join("; ", items.Select(i => Inline(i, includeNotes)));

    private static string NotesSuffix(string? notes, bool include) =>
        include && !string.IsNullOrWhiteSpace(notes) ? " " + SetShorthand.Quote(notes.Trim()) : "";

    private static string StrokeText(Stroke stroke) => stroke == Stroke.IM ? "IM" : Lower(stroke);

    private static string EquipmentText(Equipment equipment) =>
        string.Join(", ", Labels.EquipmentFlags.Where(f => equipment.HasFlag(f)).Select(f => Labels.EquipmentName(f).ToLowerInvariant()));

    private static string Lower<TEnum>(TEnum value) where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}
