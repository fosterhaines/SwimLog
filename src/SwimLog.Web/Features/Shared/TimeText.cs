using System.Globalization;

namespace SwimLog.Web.Features.Shared;

/// <summary>Parses and formats swim-style times: "1:30", ":30", "1:15:00".</summary>
public static class TimeText
{
    public static string Format(TimeSpan? value)
    {
        if (value is not { } t) return "";
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>Like <see cref="Format"/>, but sub-minute values render as ":30".</summary>
    public static string FormatShort(TimeSpan value) =>
        value < TimeSpan.FromMinutes(1) ? $":{value.Seconds:00}" : Format(value);

    /// <param name="bareNumberIsMinutes">
    /// How to read a number without colons: "75" is 75 minutes for a workout duration,
    /// but 75 seconds for a send-off or rest.
    /// </param>
    /// <returns>False when the text isn't a valid positive time. Blank text is valid and yields null.</returns>
    public static bool TryParse(string? text, bool bareNumberIsMinutes, out TimeSpan? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;

        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return false;

        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i].Trim();
            if (part.Length == 0 && i == 0 && parts.Length > 1) continue;    // ":30"
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
            if (i > 0 && numbers[i] >= 60) return false;
        }

        var seconds = parts.Length switch
        {
            1 => bareNumberIsMinutes ? numbers[0] * 60 : numbers[0],
            2 => numbers[0] * 60 + numbers[1],
            _ => numbers[0] * 3600 + numbers[1] * 60 + numbers[2],
        };
        if (seconds <= 0) return false;

        value = TimeSpan.FromSeconds(seconds);
        return true;
    }
}
