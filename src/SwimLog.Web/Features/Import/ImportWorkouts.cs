using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Export;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Import;

/// <summary>
/// Brings workouts in from either a JSON export (see <see cref="ExportWorkouts"/>) or a text file
/// of workouts in the typed format, each starting with a header line:
/// <code>
/// === 2026-09-16 · SCY · Challenge 50s ===
/// > a workout note
/// Warm-up
/// 3x{3x50 kick build; 150 build}
/// </code>
/// Nothing is saved until <see cref="SaveAsync"/>; <see cref="PrepareAsync"/> builds a preview first.
/// </summary>
public static partial class ImportWorkouts
{
    public enum Status { New, AlreadyHere, Invalid }

    /// <param name="Line">Where this workout starts in the file (1-based; 0 for JSON).</param>
    public sealed record Candidate(int Line, DateOnly? Date, string Label, Workout? Workout, Status Status, IReadOnlyList<string> Problems);

    /// <param name="FileProblem">Set when the file as a whole can't be read; then there are no candidates.</param>
    public sealed record Preview(IReadOnlyList<Candidate> Items, string? FileProblem = null)
    {
        public int NewCount => Items.Count(i => i.Status == Status.New);
    }

    /// <summary>Parses the file, validates each workout and marks the ones already in the database.</summary>
    public static async Task<Preview> PrepareAsync(AppDbContext db, string content, CancellationToken ct = default)
    {
        var parsed = content.TrimStart().StartsWith('{') ? ParseJson(content) : ParseText(content);
        if (parsed.FileProblem is not null) return parsed;
        return parsed with { Items = await MarkDuplicatesAsync(db, parsed.Items, ct) };
    }

    /// <summary>Saves every <see cref="Status.New"/> workout in one transaction.</summary>
    public static async Task<int> SaveAsync(AppDbContext db, Preview preview, CancellationToken ct = default)
    {
        var workouts = preview.Items.Where(i => i.Status == Status.New).Select(i => i.Workout!).ToList();
        db.Workouts.AddRange(workouts);
        await db.SaveChangesAsync(ct);
        return workouts.Count;
    }

    // ---------------------------------------------------------------- text

    [GeneratedRegex(@"^\s*===\s*(?<date>\S+)(?<rest>.*?)===\s*$")]
    private static partial Regex Header();

    public static Preview ParseText(string content)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(i => Header().IsMatch(lines[i])).ToList();
        if (starts.Count == 0)
            return new Preview([], "No workouts found. Each one starts with a line like \"=== 2026-09-16 · SCY ===\".");
        // Before the first workout, only blank lines and "# comments" (e.g. where the file came from).
        if (FirstStrayLine(lines[..starts[0]]) is { } stray)
            return new Preview([], $"Line {stray}: text before the first \"=== date ===\" line.");

        var items = new List<Candidate>();
        for (var b = 0; b < starts.Count; b++)
        {
            var start = starts[b];
            var end = b + 1 < starts.Count ? starts[b + 1] : lines.Length;
            items.Add(ParseBlock(lines[start], start + 1, lines[(start + 1)..end]));
        }
        return new Preview(items);
    }

    /// <summary>The 1-based number of the first line that is neither blank nor a "# comment", or null.</summary>
    private static int? FirstStrayLine(string[] lines)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length > 0 && !line.StartsWith('#'))
                return i + 1;
        }
        return null;
    }

    private static Candidate ParseBlock(string header, int headerLine, string[] body)
    {
        var problems = new List<string>();
        var match = Header().Match(header);

        DateOnly? date = DateOnly.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : null;
        if (date is null)
            problems.Add($"Line {headerLine}: \"{match.Groups["date"].Value}\" isn't a date like 2026-09-16.");

        var course = PoolCourse.SCY;
        string? title = null;
        foreach (var part in match.Groups["rest"].Value.Split('·', '|').Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            if (Enum.TryParse<PoolCourse>(part, ignoreCase: true, out var c) && Enum.IsDefined(c) && !int.TryParse(part, out _))
                course = c;
            else
                title = title is null ? part : $"{title} · {part}";
        }

        // "> " lines are notes about the whole workout; blank them out so parser line numbers still match the file.
        var notes = body.Where(l => l.TrimStart().StartsWith('>')).Select(l => l.TrimStart()[1..].Trim()).ToList();
        var sets = body.Select(l => l.TrimStart().StartsWith('>') ? "" : l);
        var parsed = SetShorthand.Parse(string.Join("\n", sets));
        problems.AddRange(parsed.Errors.Select(e => $"Line {headerLine + e.Line}: {e.Message}"));

        var label = title ?? "Workout";
        if (date is null || !parsed.Succeeded)
            return new Candidate(headerLine, date, label, null, Status.Invalid, problems);

        var workout = new Workout
        {
            Date = date.Value,
            Course = course,
            Title = title,
            Notes = notes.Count > 0 ? string.Join("\n", notes) : null,
            Sections = parsed.Sections,
        };
        return Validated(headerLine, label, workout);
    }

    // ---------------------------------------------------------------- json

    public static Preview ParseJson(string content)
    {
        ExportWorkouts.Envelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ExportWorkouts.Envelope>(content, WorkoutJson.Options);
        }
        catch (JsonException ex)
        {
            return new Preview([], $"This isn't a SwimLog export: {ex.Message}");
        }
        if (envelope?.Workouts is null)
            return new Preview([], "This isn't a SwimLog export: it has no \"workouts\" list.");
        if (envelope.SchemaVersion > Workout.CurrentSchemaVersion)
            return new Preview([], $"This export comes from a newer SwimLog (format version {envelope.SchemaVersion}; this one reads up to {Workout.CurrentSchemaVersion}).");

        return new Preview(envelope.Workouts.Select(w => Validated(0, w.Title ?? "Workout", w)).ToList());
    }

    // ---------------------------------------------------------------- shared

    private static Candidate Validated(int line, string label, Workout workout)
    {
        WorkoutCleanup.Normalize(workout);
        var errors = WorkoutRules.Validate(workout);
        return new Candidate(line, workout.Date, label, workout, errors.Count == 0 ? Status.New : Status.Invalid,
            errors.Select(e => line > 0 ? $"Line {line}: {e}" : e).ToList());
    }

    /// <summary>
    /// The same workout imported twice is skipped: by Id for JSON exports, and for text
    /// (which has no Ids) by the same date with exactly the same sets. Repeats within the file count too.
    /// </summary>
    private static async Task<List<Candidate>> MarkDuplicatesAsync(AppDbContext db, IReadOnlyList<Candidate> items, CancellationToken ct)
    {
        var ids = items.Where(i => i.Workout is not null).Select(i => i.Workout!.Id).ToList();
        var dates = items.Where(i => i.Date is not null).Select(i => i.Date!.Value).Distinct().ToList();

        var existingIds = (await db.Workouts.Where(w => ids.Contains(w.Id)).Select(w => w.Id).ToListAsync(ct)).ToHashSet();
        var seen = (await db.Workouts.AsNoTracking().Where(w => dates.Contains(w.Date)).ToListAsync(ct))
            .Select(Fingerprint).ToHashSet();

        var result = new List<Candidate>();
        foreach (var item in items)
        {
            if (item.Status == Status.New && (existingIds.Contains(item.Workout!.Id) || !seen.Add(Fingerprint(item.Workout!))))
                result.Add(item with { Status = Status.AlreadyHere });
            else
                result.Add(item);
        }
        return result;
    }

    private static string Fingerprint(Workout w) => $"{w.Date:yyyy-MM-dd}|{WorkoutJson.Serialize(w.Sections)}";
}
