using SwimLog.Web.Domain;

namespace SwimLog.Web.Notation;

// The recursive-descent parser over the lexer's tokens.
public static partial class SetShorthand
{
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
