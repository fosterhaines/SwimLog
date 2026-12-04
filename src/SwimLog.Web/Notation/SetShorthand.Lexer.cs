namespace SwimLog.Web.Notation;

// The lexer: turns the text of a section body into tokens, recording errors for stray characters.
public static partial class SetShorthand
{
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
                        if (i < text.Length && text[i] == '/' && (word is "w" or "odds"))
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
}
