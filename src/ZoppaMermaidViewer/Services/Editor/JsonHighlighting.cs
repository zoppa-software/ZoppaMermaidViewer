using System.Text.RegularExpressions;

namespace ZoppaMermaidViewer
{
    internal static partial class JsonHighlighting
    {
        // 編集途中の JSON も行ごとに色分けする。
        [GeneratedRegex(""" "(?:\\.|[^"\\])*(?:"|$) | \b(?:true|false|null)\b | -?\d+(?:\.\d+)?(?:[eE][+-]?\d+)? """, RegexOptions.IgnorePatternWhitespace)]
        private static partial Regex Tokens();

        public static Dictionary<int, List<Highlight>> Scan(string text)
        {
            var result = new Dictionary<int, List<Highlight>>();
            using var reader = new System.IO.StringReader(text);
            int index = 0;
            while (reader.ReadLine() is string line)
            {
                var highlights = new List<Highlight>();
                foreach (var match in Tokens().EnumerateMatches(line))
                {
                    var rest = line.AsSpan(match.Index + match.Length).TrimStart();
                    var kind = line[match.Index] switch
                    {
                        '"' => rest.StartsWith(":") ? TokenKind.Keyword : TokenKind.String,
                        't' or 'f' or 'n' => TokenKind.Constant,
                        _ => TokenKind.Number
                    };
                    highlights.Add(new(match.Index, match.Length, kind));
                }
                if (highlights.Count > 0) result[index] = highlights;
                index++;
            }
            return result;
        }
    }
}
