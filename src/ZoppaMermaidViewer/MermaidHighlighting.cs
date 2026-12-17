using System.Text.RegularExpressions;

namespace ZoppaMermaidViewer
{
    internal enum TokenKind { Keyword, Direction, Comment, String, Number, Constant }

    internal readonly record struct Highlight(int Start, int Length, TokenKind Kind);

    internal static partial class MermaidHighlighting
    {
        [GeneratedRegex("""(?<str>"(?:\\.|[^"\\])*"|(?<!\w)'(?:\\.|[^'\\])*')|(?<![\w.#])[-+]?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?(?!\w)""")]
        private static partial Regex Literals();

        [GeneratedRegex("""\[(?<label>[^\[\]]+)\]|\((?<label>[^()]+)\)|\{(?<label>[^{}]+)\}|\|(?<label>[^|]+)\|""")]
        private static partial Regex Labels();

        public static Dictionary<int, List<Highlight>> Scan(string text)
        {
            var result = new Dictionary<int, List<Highlight>>();
            bool header = text.StartsWith("---", StringComparison.Ordinal);
            string[]? keywords = null;
            bool flowchart = false;
            int index = -1;
            using var reader = new System.IO.StringReader(text);
            while (reader.ReadLine() is string raw)
            {
                var line = raw.AsSpan();
                index++;
                var row = line.TrimStart();
                if (header)
                {
                    if (index > 0 && row.TrimEnd().SequenceEqual("---")) header = false;
                    continue;
                }
                if (row.IsEmpty) continue;
                int offset = line.Length - row.Length;
                if (row.StartsWith("%%"))
                {
                    // タブ幅は TextBox の配置に合わせる。
                    var comments = new List<Highlight>();
                    foreach (var part in row.Split('\t'))
                    {
                        if (!row[part].IsEmpty)
                        {
                            comments.Add(new(offset + part.Start.Value, row[part].Length, TokenKind.Comment));
                        }
                    }
                    result[index] = comments;
                    continue;
                }

                var word = FirstWord(row).ToString();
                var candidates = keywords ?? KeywordCompletion.Diagrams;
                if (keywords == null)
                {
                    keywords = KeywordCompletion.Keywords(word);
                    flowchart = word is "flowchart" or "graph";
                }

                var tokens = new List<Highlight>();
                if (candidates.Contains(word))
                {
                    int length = word == "end" && row.StartsWith("end note") && (row.Length == 8 || char.IsWhiteSpace(row[8])) && candidates.Contains("end note")
                        ? "end note".Length : word.Length;
                    tokens.Add(new(offset, length, TokenKind.Keyword));
                    if (word is "flowchart" or "graph" or "direction")
                    {
                        var rest = row[length..].TrimStart();
                        var direction = FirstWord(rest).ToString();
                        if (KeywordCompletion.Directions.Contains(direction))
                        {
                            tokens.Add(new(line.Length - rest.Length, direction.Length, TokenKind.Direction));
                        }
                    }
                }
                int cursor = tokens.Count == 0 ? offset : tokens[^1].Start + tokens[^1].Length;
                AddLiterals(raw, cursor, flowchart, tokens);
                if (tokens.Count > 0) result[index] = tokens;
            }
            return result;
        }

        private static void AddLiterals(string line, int start, bool flowchart, List<Highlight> tokens)
        {
            var literal = Literals().Match(line, start);
            var label = flowchart ? Labels().Match(line, start) : Match.Empty;
            while (literal.Success || label.Success)
            {
                bool isLabel = label.Success && (!literal.Success || label.Index < literal.Index);
                var match = isLabel ? label : literal;
                Group value = isLabel ? label.Groups["label"] : literal;
                var kind = isLabel || literal.Groups["str"].Success ? TokenKind.String : TokenKind.Number;
                foreach (var part in value.ValueSpan.Split('\t'))
                {
                    if (!value.ValueSpan[part].IsEmpty)
                    {
                        tokens.Add(new(value.Index + part.Start.Value, value.ValueSpan[part].Length, kind));
                    }
                }
                int end = match.Index + match.Length;
                if (literal.Success && literal.Index < end) literal = Literals().Match(line, end);
                if (label.Success && label.Index < end) label = Labels().Match(line, end);
            }
        }

        private static ReadOnlySpan<char> FirstWord(ReadOnlySpan<char> row)
        {
            int end = row.IndexOfAny(' ', '\t', ';');
            return end < 0 ? row : row[..end];
        }
    }
}
