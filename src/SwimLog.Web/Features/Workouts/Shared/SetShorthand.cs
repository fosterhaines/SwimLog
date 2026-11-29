using System.Text.RegularExpressions;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Shared;

namespace SwimLog.Web.Features.Workouts.Shared;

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

    private static readonly Dictionary<string, SectionType> HeadingWords = new()
    {
        ["warmup"] = SectionType.WarmUp, ["wu"] = SectionType.WarmUp,
        ["preset"] = SectionType.PreSet, ["pre"] = SectionType.PreSet,
        ["mainset"] = SectionType.MainSet, ["main"] = SectionType.MainSet, ["ms"] = SectionType.MainSet,
        ["drill"] = SectionType.Drill, ["drills"] = SectionType.Drill, ["drillset"] = SectionType.Drill,
        ["kick"] = SectionType.Kick, ["kickset"] = SectionType.Kick,
        ["pull"] = SectionType.Pull, ["pullset"] = SectionType.Pull,
        ["cooldown"] = SectionType.CoolDown, ["cd"] = SectionType.CoolDown, ["warmdown"] = SectionType.CoolDown,
        ["other"] = SectionType.Other,
    };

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

    // ---------------------------------------------------------------- lexer

    private enum Kind { Number, Time, Word, Times, LBrace, RBrace, LBracket, RBracket, Slash, Comma, Semicolon, At, Text, Newline, End }

    private readonly record struct Token(Kind Kind, string Text, int Line, int Column, int Number = 0, TimeSpan Time = default);

    private static class Lexer
    {
        public static List<Token> Tokenize(IEnumerable<(int Line, int Column, string Text)> lines, List<Error> errors)
        {
            var tokens = new List<Token>();
            var last = (Line: 1, Column: 1);
            foreach (var (lineNumber, startColumn, text) in lines)
            {
                var i = 0;
                while (i < text.Length)
                {
                    var c = text[i];
                    var column = startColumn + i;

                    if (char.IsWhiteSpace(c)) { i++; continue; }

                    if (char.IsDigit(c) || (c == ':' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
                    {
                        var start = i;
                        while (i < text.Length && (char.IsDigit(text[i]) || (text[i] == ':' && i + 1 < text.Length && char.IsDigit(text[i + 1]))))
                            i++;
                        var raw = text[start..i];
                        if (raw.Contains(':'))
                        {
                            if (TimeText.TryParse(raw, bareNumberIsMinutes: false, out var time) && time is { } t)
                                tokens.Add(new Token(Kind.Time, raw, lineNumber, column, Time: t));
                            else
                                errors.Add(new Error(lineNumber, column, $"\"{raw}\" isn't a valid time; use m:ss, e.g. 1:30."));
                        }
                        else if (int.TryParse(raw, out var number))
                            tokens.Add(new Token(Kind.Number, raw, lineNumber, column, Number: number));
                        else
                            errors.Add(new Error(lineNumber, column, $"\"{raw}\" is too large."));
                        continue;
                    }

                    if (char.IsLetter(c))
                    {
                        var start = i;
                        while (i < text.Length && (char.IsLetter(text[i]) || text[i] == '-')) i++;
                        var word = text[start..i].ToLowerInvariant();

                        if (word == "x")
                        {
                            tokens.Add(new Token(Kind.Times, "x", lineNumber, column));
                            continue;
                        }
                        if (i < text.Length && text[i] == '/' && word is "w" or "odds")
                        {
                            i++;   // "w/" and "odds/evens" are single words
                            if (word == "odds")
                                while (i < text.Length && char.IsLetter(text[i])) i++;
                            word = text[start..i].ToLowerInvariant();
                        }
                        tokens.Add(new Token(Kind.Word, word, lineNumber, column));
                        continue;
                    }

                    if (c == '"')
                    {
                        var end = text.IndexOf('"', i + 1);
                        if (end < 0)
                        {
                            errors.Add(new Error(lineNumber, column, "notes are missing their closing quote."));
                            i = text.Length;
                            continue;
                        }
                        tokens.Add(new Token(Kind.Text, text[(i + 1)..end], lineNumber, column));
                        i = end + 1;
                        continue;
                    }

                    Kind? symbol = c switch
                    {
                        '×' or '*' => Kind.Times,
                        '{' => Kind.LBrace, '}' => Kind.RBrace,
                        '[' => Kind.LBracket, ']' => Kind.RBracket,
                        '/' => Kind.Slash, ',' => Kind.Comma, ';' => Kind.Semicolon, '@' => Kind.At,
                        _ => null,
                    };
                    if (symbol is { } kind)
                        tokens.Add(new Token(kind, c.ToString(), lineNumber, column));
                    else
                        errors.Add(new Error(lineNumber, column, $"unexpected \"{c}\"."));
                    i++;
                }
                tokens.Add(new Token(Kind.Newline, "end of line", lineNumber, startColumn + text.Length));
                last = (lineNumber, startColumn + text.Length);
            }
            tokens.Add(new Token(Kind.End, "end of text", last.Line, last.Column));
            return tokens;
        }
    }

    // ---------------------------------------------------------------- vocabulary

    private static readonly Dictionary<string, Effort> Efforts = new()
    {
        ["easy"] = Effort.Easy, ["ez"] = Effort.Easy, ["recovery"] = Effort.Easy,
        ["moderate"] = Effort.Moderate, ["mod"] = Effort.Moderate, ["medium"] = Effort.Moderate,
        ["strong"] = Effort.Strong,
        ["threshold"] = Effort.Threshold, ["thresh"] = Effort.Threshold,
        ["race"] = Effort.Race, ["race-pace"] = Effort.Race, ["fast"] = Effort.Race,
        ["sprint"] = Effort.Sprint, ["all-out"] = Effort.Sprint,
    };

    private static readonly Dictionary<string, Stroke> Strokes = new()
    {
        ["free"] = Stroke.Free, ["freestyle"] = Stroke.Free, ["fr"] = Stroke.Free,
        ["back"] = Stroke.Back, ["backstroke"] = Stroke.Back, ["bk"] = Stroke.Back,
        ["breast"] = Stroke.Breast, ["breaststroke"] = Stroke.Breast, ["br"] = Stroke.Breast,
        ["fly"] = Stroke.Fly, ["butterfly"] = Stroke.Fly,
        ["im"] = Stroke.IM,
        ["choice"] = Stroke.Choice, ["ch"] = Stroke.Choice,
    };

    private static readonly Dictionary<string, Activity> Activities = new()
    {
        ["swim"] = Activity.Swim, ["kick"] = Activity.Kick, ["pull"] = Activity.Pull, ["drill"] = Activity.Drill,
    };

    private static readonly Dictionary<string, EffortPattern> Patterns = new()
    {
        ["steady"] = EffortPattern.Steady,
        ["descend"] = EffortPattern.Descend, ["desc"] = EffortPattern.Descend,
        ["build"] = EffortPattern.Build,
        ["odds/evens"] = EffortPattern.OddsEvens,
        ["negative-split"] = EffortPattern.NegativeSplit,
    };

    private static readonly Dictionary<string, Equipment> EquipmentWords = new()
    {
        ["fins"] = Equipment.Fins, ["paddles"] = Equipment.Paddles, ["buoy"] = Equipment.PullBuoy,
        ["snorkel"] = Equipment.Snorkel, ["kickboard"] = Equipment.Kickboard, ["board"] = Equipment.Kickboard,
        ["band"] = Equipment.Band,
    };

    // ---------------------------------------------------------------- parser

    private sealed class Parser(List<Token> tokens, List<Error> errors)
    {
        private int _pos;

        private Token Peek => tokens[_pos];
        private Token PeekAt(int offset) => tokens[Math.Min(_pos + offset, tokens.Count - 1)];
        private Token Next() => tokens[_pos < tokens.Count - 1 ? _pos++ : _pos];

        private void Fail(Token at, string message) => errors.Add(new Error(at.Line, at.Column, message));

        public List<SetItem> ParseSection() => ParseItems(terminator: null);

        private static bool IsSeparator(Kind kind) => kind is Kind.Newline or Kind.Semicolon;

        private List<SetItem> ParseItems(Kind? terminator)
        {
            var items = new List<SetItem>();
            while (true)
            {
                while (IsSeparator(Peek.Kind)) Next();
                if (Peek.Kind == Kind.End || Peek.Kind == terminator) return items;

                var item = ParseItem();
                if (item is not null) items.Add(item);

                if (!IsSeparator(Peek.Kind) && Peek.Kind != Kind.End && Peek.Kind != terminator)
                {
                    if (item is not null) Fail(Peek, $"didn't expect \"{Peek.Text}\" here.");
                    Recover(terminator);
                }
            }
        }

        /// <summary>Skip to the next separator so one mistake doesn't cascade.</summary>
        private void Recover(Kind? terminator)
        {
            var depth = 0;
            while (Peek.Kind != Kind.End)
            {
                if (Peek.Kind == Kind.LBrace) depth++;
                if (Peek.Kind == Kind.RBrace && depth-- == 0 && terminator == Kind.RBrace) return;
                if (depth <= 0 && IsSeparator(Peek.Kind)) return;
                Next();
            }
        }

        private SetItem? ParseItem()
        {
            var repeat = 1;
            var hasCount = false;
            if (Peek.Kind == Kind.Number && PeekAt(1).Kind == Kind.Times)
            {
                hasCount = true;
                var count = Next();
                Next();
                repeat = count.Number;
                if (repeat < 1) Fail(count, "the repeat count must be at least 1.");
            }

            if (Peek.Kind == Kind.LBrace) return ParseGroup(repeat);
            if (Peek.Kind == Kind.Number) return ParseSwim(repeat);

            Fail(Peek, hasCount
                ? $"expected a distance or \"{{\" after \"{repeat}x\"."
                : $"expected a set such as 4x100, not \"{Peek.Text}\".");
            return null;
        }

        private GroupItem ParseGroup(int repeat)
        {
            var open = Next();
            var group = new GroupItem { Repeat = repeat, Children = ParseItems(Kind.RBrace) };
            if (Peek.Kind == Kind.RBrace) Next();
            else Fail(open, "this \"{\" is never closed with \"}\".");
            if (group.Children.Count == 0) Fail(open, "a group needs at least one set inside { }.");
            ParseModifiers(group);
            return group;
        }

        private SwimItem ParseSwim(int repeat)
        {
            var distance = Next();
            if (distance.Number <= 0) Fail(distance, "distance must be positive.");
            var swim = new SwimItem { Repeat = repeat, Distance = distance.Number };
            ParseModifiers(swim);
            return swim;
        }

        private void ParseModifiers(SetItem item)
        {
            var seen = new HashSet<string>();
            bool Once(string what, Token at)
            {
                if (seen.Add(what)) return true;
                Fail(at, $"{what} is given twice.");
                return false;
            }

            while (true)
            {
                var token = Peek;
                switch (token.Kind)
                {
                    case Kind.At:
                        Next();
                        if (Peek.Kind is Kind.Time or Kind.Number)
                        {
                            var value = Next();
                            if (Once("send-off", token))
                                item.SendOff = value.Kind == Kind.Time ? value.Time : TimeSpan.FromSeconds(value.Number);
                        }
                        else Fail(token, "\"@\" needs a send-off time, e.g. @1:30.");
                        break;

                    case Kind.Time:
                        Next();
                        if (Peek is { Kind: Kind.Word, Text: "rest" or "r" or "ri" })
                        {
                            Next();
                            if (Once("rest", token)) item.RestAfter = token.Time;
                        }
                        else Fail(token, $"write \"{token.Text} rest\" for rest, or \"@{token.Text}\" for a send-off.");
                        break;

                    case Kind.Word when token.Text is "rest":
                        Next();
                        if (Peek.Kind is Kind.Time)
                        {
                            var value = Next();
                            if (Once("rest", token)) item.RestAfter = value.Time;
                        }
                        else Fail(token, "\"rest\" needs a time, e.g. :15 rest.");
                        break;

                    case Kind.Text:
                        Next();
                        if (Once("notes", token)) item.Notes = token.Text.Trim() is { Length: > 0 } n ? n : null;
                        break;

                    case Kind.Word when item is SwimItem swim:
                        Next();
                        ApplySwimWord(swim, token, Once);
                        break;

                    case Kind.LBracket when item is SwimItem swim:
                        if (Once("segments", token)) ParseSegments(swim);
                        else SkipPast(Kind.RBracket);
                        break;

                    case Kind.Word or Kind.LBracket:
                        Fail(token, "after a group's \"}\" only rest, send-off and notes are allowed.");
                        Next();
                        break;

                    default:
                        return;
                }
            }
        }

        private void ApplySwimWord(SwimItem swim, Token word, Func<string, Token, bool> once)
        {
            var text = word.Text;

            if (text == "negative" && Peek is { Kind: Kind.Word, Text: "split" })
            {
                Next();
                text = "negative-split";
            }

            if (text == "w/") { ParseEquipment(swim, word, once); return; }
            if (Efforts.TryGetValue(text, out var effort)) { if (once("effort", word)) swim.Effort = effort; return; }
            if (Strokes.TryGetValue(text, out var stroke)) { if (once("stroke", word)) swim.Stroke = stroke; return; }
            if (Activities.TryGetValue(text, out var activity)) { if (once("activity", word)) swim.Activity = activity; return; }
            if (Patterns.TryGetValue(text, out var pattern)) { if (once("pattern", word)) swim.Pattern = pattern; return; }

            Fail(word, $"don't know \"{word.Text}\". Try an effort (easy, strong…), stroke (free, back…), kick/pull/drill, descend/build, or w/ fins.");
        }

        private void ParseEquipment(SwimItem swim, Token at, Func<string, Token, bool> once)
        {
            var any = false;
            while (true)
            {
                if (Peek is { Kind: Kind.Word, Text: "pull" } && PeekAt(1) is { Kind: Kind.Word, Text: "buoy" })
                {
                    Next(); Next();
                    swim.Equipment |= Equipment.PullBuoy;
                    any = true;
                }
                else if (Peek.Kind == Kind.Word && EquipmentWords.TryGetValue(Peek.Text, out var gear))
                {
                    Next();
                    swim.Equipment |= gear;
                    any = true;
                }
                else break;

                // "fins, paddles" / "fins and paddles"
                if (Peek.Kind == Kind.Comma || Peek is { Kind: Kind.Word, Text: "and" })
                {
                    if (PeekAt(1).Kind == Kind.Word && (EquipmentWords.ContainsKey(PeekAt(1).Text) || PeekAt(1).Text == "pull"))
                        Next();
                }
            }
            if (!any) Fail(at, "\"w/\" needs equipment: fins, paddles, pull buoy, snorkel, kickboard or band.");
            else once("equipment", at);
        }

        private void ParseSegments(SwimItem swim)
        {
            var open = Next();
            while (true)
            {
                if (Peek.Kind != Kind.Number)
                {
                    Fail(Peek, Peek.Kind == Kind.RBracket ? "\"[ ]\" needs at least one segment, e.g. [50 easy / 50 strong]." : "each segment starts with a distance, e.g. 50 easy.");
                    SkipPast(Kind.RBracket);
                    return;
                }

                var distance = Next();
                var segment = new Segment { Distance = distance.Number };
                Effort? effort = null;

                while (Peek.Kind is Kind.Word or Kind.Text)
                {
                    var token = Next();
                    if (token.Kind == Kind.Text) segment.Notes = token.Text.Trim() is { Length: > 0 } n ? n : null;
                    else if (Efforts.TryGetValue(token.Text, out var e)) effort = e;
                    else if (Strokes.TryGetValue(token.Text, out var s)) segment.Stroke = s;
                    else if (Activities.TryGetValue(token.Text, out var a)) segment.Activity = a;
                    else Fail(token, $"don't know \"{token.Text}\" in a segment. Use an effort, stroke or kick/pull/drill.");
                }

                if (effort is null) Fail(distance, $"segment \"{distance.Number}\" needs an effort, e.g. {distance.Number} easy.");
                segment.Effort = effort ?? Effort.Easy;
                swim.Segments.Add(segment);

                if (Peek.Kind is Kind.Slash or Kind.Comma) { Next(); continue; }
                if (Peek.Kind == Kind.RBracket) { Next(); return; }

                Fail(open, "this \"[\" is never closed with \"]\".");
                return;
            }
        }

        private void SkipPast(Kind kind)
        {
            while (Peek.Kind != Kind.End && !IsSeparator(Peek.Kind))
                if (Next().Kind == kind) return;
        }
    }
}
