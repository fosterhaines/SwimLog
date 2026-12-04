using System.Text.RegularExpressions;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Notation;

/// <summary>
/// Text format for a whole workout, and a hand-written recursive-descent parser for it.
/// <see cref="Format"/> and <see cref="Parse"/> round-trip: Parse(Format(x)) rebuilds x.
/// <code>
/// Warm-up
/// 400 choice easy
///
/// Main set
/// 3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest "Round 3 all out"
/// </code>
/// Grammar (per section body; newlines and ';' separate items):
/// <code>
/// item     := [N 'x'] ( '{' items '}' | distance swim-word* ) modifier*
/// modifier := '@' time | time 'rest' | 'rest' time | '[' segment ('/'|',' segment)* ']' | "notes"
/// segment  := distance (effort | stroke | activity | "notes")*
/// </code>
/// </summary>
public static partial class SetShorthand
{
    public sealed record Error(int Line, int Column, string Message)
    {
        public override string ToString() => $"Line {Line}, col {Column}: {Message}";
    }

    public sealed record Result(List<WorkoutSection> Sections, IReadOnlyList<Error> Errors)
    {
        public bool Succeeded => Errors.Count == 0;
    }

    // ---------------------------------------------------------------- formatting

    public static string Format(IEnumerable<WorkoutSection> sections) =>
        string.Join("\n\n", sections.Select(FormatSection));

    private static string FormatSection(WorkoutSection section)
    {
        var header = Labels.Section(section.Type);
        if (!string.IsNullOrWhiteSpace(section.Name))
        {
            var name = section.Name.Trim();
            // A name that looks like a set would be read back as one, so quote it.
            header += ": " + (LooksLikeSet(name) ? Quote(name) : name);
        }
        return section.Items.Count == 0
            ? header
            : header + "\n" + string.Join("\n", section.Items.Select(i => SetNotation.Inline(i, includeNotes: true)));
    }

    internal static string Quote(string text) => "\"" + text.Replace('"', '\'') + "\"";

    private static bool LooksLikeSet(string text) => text.Length > 0 && (char.IsDigit(text[0]) || text[0] is '{' or '"');

    // ---------------------------------------------------------------- parsing

    public static Result Parse(string? text)
    {
        var errors = new List<Error>();
        var sections = new List<WorkoutSection>();
        var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');

        WorkoutSection? current = null;
        var body = new List<(int Line, int Column, string Text)>();

        void Flush()
        {
            if (current is null) return;
            current.Items = new Parser(Lexer.Tokenize(body, errors), errors).ParseSection();
            sections.Add(current);
            body.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var lineNumber = i + 1;

            if (TryHeader(line, out var type, out var name, out var inlineColumn))
            {
                Flush();
                current = new WorkoutSection { Type = type, Name = name };
                if (inlineColumn >= 0)
                    body.Add((lineNumber, inlineColumn + 1, line[inlineColumn..]));
                continue;
            }

            if (current is null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    errors.Add(new Error(lineNumber, 1, "start with a section heading, such as \"Main set\"."));
                continue;
            }

            body.Add((lineNumber, 1, line));
        }
        Flush();

        if (sections.Count == 0 && errors.Count == 0)
            errors.Add(new Error(1, 1, "nothing to read yet. Start with a section heading, such as \"Warm-up\" or \"Main set\"."));

        return new Result(sections, errors.OrderBy(e => e.Line).ThenBy(e => e.Column).ToList());
    }

    /// <summary>Parses sets only (no headings), e.g. for one section.</summary>
    public static (List<SetItem> Items, IReadOnlyList<Error> Errors) ParseItems(string? text)
    {
        var errors = new List<Error>();
        var lines = (text ?? "").Replace("\r\n", "\n").Split('\n').Select((l, i) => (i + 1, 1, l)).ToList();
        var items = new Parser(Lexer.Tokenize(lines, errors), errors).ParseSection();
        return (items, errors.OrderBy(e => e.Line).ThenBy(e => e.Column).ToList());
    }

    // ---------------------------------------------------------------- headings

    [GeneratedRegex(@"^\s*(?<head>[A-Za-z][A-Za-z \-]*?)\s*(?::\s*(?<rest>.*?))?\s*$")]
    private static partial Regex HeadingPattern();

    /// <param name="inlineColumn">Index where sets written on the heading line start ("Main: 10x100"), or -1.</param>
    private static bool TryHeader(string line, out SectionType type, out string? name, out int inlineColumn)
    {
        type = default;
        name = null;
        inlineColumn = -1;

        var match = HeadingPattern().Match(line);
        if (!match.Success) return false;

        var key = match.Groups["head"].Value.Replace(" ", "").Replace("-", "").ToLowerInvariant();
        if (!HeadingWords.TryGetValue(key, out type)) return false;

        var rest = match.Groups["rest"];
        if (rest.Success && rest.Value.Length > 0)
        {
            var value = rest.Value;
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                name = value[1..^1];                  // quoted name
            else if (LooksLikeSet(value))
                inlineColumn = rest.Index;           // sets on the heading line
            else
                name = value;
        }
        return true;
    }
}
