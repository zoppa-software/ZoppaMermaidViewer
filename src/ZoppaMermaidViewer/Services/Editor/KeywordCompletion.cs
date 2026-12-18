using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZoppaMermaidViewer
{
    internal sealed partial record KeywordCompletion(int Start, int Length, string[] Items)
    {
        private sealed record Node(string Description, string Template);

        private sealed class Group
        {
            public required Dictionary<string, string> Keywords { get; init; }
            public Dictionary<string, Node> Nodes { get; init; } = [];
            public Dictionary<string, string> Links { get; init; } = [];
            public Dictionary<string, string> LinkTemplates { get; init; } = [];
        }

        private sealed record Catalog(Dictionary<string, string> Aliases, Dictionary<string, string> Diagrams,
            Dictionary<string, string> Directions, Dictionary<string, Group> Groups,
            Dictionary<string, Dictionary<string, Setting>>? Settings = null)
        {
            public Group? GetGroup(string diagram) => Groups.GetValueOrDefault(Aliases.GetValueOrDefault(diagram, diagram));
        }

        private static readonly Catalog Data = LoadCatalog();
        internal static readonly string[] Diagrams = Data.Diagrams.Keys.ToArray();
        internal static readonly string[] Directions = Data.Directions.Keys.ToArray();
        private static readonly Dictionary<string, string[]> Candidates = Data.Groups.ToDictionary(
            pair => pair.Key, pair => pair.Value.Keywords.Keys.Concat(pair.Value.Nodes.Keys).Concat(pair.Value.Links.Keys).ToArray());

        internal static string[] Keywords(string diagram) =>
            Candidates.GetValueOrDefault(Data.Aliases.GetValueOrDefault(diagram, diagram)) ?? [];

        private static Catalog LoadCatalog()
        {
            const string fileName = "KeywordCompletion.json";
            try
            {
                using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, fileName));
                return ReadCatalog(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"{fileName}: {ex.Message}");
                using var defaults = typeof(KeywordCompletion).Assembly.GetManifestResourceStream(fileName)!;
                return ReadCatalog(defaults);
            }
        }

        private static Catalog ReadCatalog(Stream stream)
        {
            var data = JsonSerializer.Deserialize<Catalog>(stream, new JsonSerializerOptions
            {
                RespectNullableAnnotations = true,
                RespectRequiredConstructorParameters = true
            }) ?? throw new JsonException("補完データが空です。");

            if (data.Diagrams.Count == 0 || data.Directions.Count == 0 || data.Groups.Count == 0 ||
                data.Settings?.Values.Any(section => section == null || section.Values.Any(setting =>
                    setting == null || setting.Values.Length == 0)) == true ||
                data.Aliases.Values.Any(name => name == null || !data.Groups.ContainsKey(name)) ||
                data.Groups.Values.Any(group => group == null ||
                    group.Nodes.Values.Any(node => node == null || string.IsNullOrWhiteSpace(node.Template)) ||
                    group.LinkTemplates.Any(pair => !group.Links.ContainsKey(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))))
            {
                throw new JsonException("補完データの定義が不正です。");
            }
            return data;
        }

        internal sealed record Suggestion(string Keyword, string Description, string Category);

        private string Diagram { get; init; } = "";

        public IEnumerable<Suggestion> Suggestions
        {
            get
            {
                var group = Data.GetGroup(Diagram);
                foreach (string keyword in Items)
                {
                    if (SettingsChoices != null)
                        yield return SettingsChoices[keyword].Suggestion;
                    else if (group == null)
                        yield return new(keyword, Data.Directions.GetValueOrDefault(keyword) ?? Data.Diagrams[keyword], "キーワード");
                    else if (group.Nodes.TryGetValue(keyword, out var node))
                        yield return new(keyword, node.Description, "図形");
                    else if (group.Links.TryGetValue(keyword, out var link))
                        yield return new(keyword, link, "接続線");
                    else
                        yield return new(keyword, group.Keywords[keyword], "キーワード");
                }
            }
        }

        // コメントとラベルを読み飛ばし、接続先として参照された ID も数える。
        [GeneratedRegex("""%%[^\r\n]*|"[^"]*"|\|[^|\r\n]*\||\[[^\[\]\r\n]*\]|\([^()\r\n]*\)|\{[^{}\r\n]*\}|\bid([0-9]+)\b""")]
        private static partial Regex NodeIds();

        internal string InsertionText(string keyword, string source)
        {
            if (SettingsChoices != null) return SettingsChoices[keyword].Insertion;
            var group = Data.GetGroup(Diagram);
            if (group == null) return keyword;
            string template;
            if (group.Nodes.TryGetValue(keyword, out var node))
                template = node.Template;
            else if (group.Links.ContainsKey(keyword))
                template = group.LinkTemplates.GetValueOrDefault(keyword, keyword);
            else
                return keyword;

            if (!template.Contains("{id}", StringComparison.Ordinal)) return template + " ";

            long highest = 0;
            var ids = Diagram switch
            {
                "sequenceDiagram" => ParticipantIds(),
                "flowchart" or "graph" => NodeIds(),
                _ => DiagramIds()
            };
            foreach (Match match in ids.Matches(source))
            {
                if (long.TryParse(match.Groups[1].ValueSpan, out long number) && number <= long.MaxValue - 2)
                {
                    highest = Math.Max(highest, number);
                }
            }
            return template.Replace("{id}", $"id{highest + 1}", StringComparison.Ordinal)
                .Replace("{nextId}", $"id{highest + 2}", StringComparison.Ordinal) + " ";
        }

        // C4 の引数や複合状態の内側にも ID が現れる。
        [GeneratedRegex(@"%%[^\r\n]*|\bid([0-9]+)\b")]
        private static partial Regex DiagramIds();

        // 参加者の別名やメッセージ本文に含まれる番号は採番に使わない。
        [GeneratedRegex(@"%%[^\r\n]*|\bas[ \t]+[^;\r\n]*|:[^;\r\n]*|\bid([0-9]+)\b")]
        private static partial Regex ParticipantIds();

        private static bool IsWord(char c) => char.IsAsciiLetterOrDigit(c) || c == '-';

        public static KeywordCompletion? Find(string text, int caret, bool manual)
        {
            int start = caret;
            while (start > 0 && IsWord(text[start - 1])) start--;
            int end = caret;
            while (end < text.Length && IsWord(text[end])) end++;

            int line = text.AsSpan(0, start).LastIndexOfAny('\r', '\n') + 1;
            string before = text[line..start].Trim();
            bool direction = before is "flowchart" or "graph" or "direction";
            string prefix = text[start..caret];
            if (!manual && prefix.Length < (direction ? 1 : 2))
            {
                return null;
            }

            string diagram = "";
            string[] candidates = direction ? Directions : Diagrams;
            if (!direction)
            {
                using var reader = new System.IO.StringReader(text[..line]);
                bool header = text.StartsWith("---", StringComparison.Ordinal);
                if (header) reader.ReadLine();
                while (reader.ReadLine() is string raw)
                {
                    string row = raw.Trim();
                    if (header)
                    {
                        if (row == "---") header = false;
                        continue;
                    }
                    if (row.Length == 0 || row.StartsWith("%%", StringComparison.Ordinal)) continue;
                    diagram = row.Split([' ', '\t', ';'], 2)[0];
                    candidates = Keywords(diagram);
                    break;
                }
                if (header) return null;
                if (diagram == "sequenceDiagram" && before.Length != 0)
                {
                    if (!char.IsWhiteSpace(text[start - 1]) || before.IndexOfAny([' ', '\t', ':', '%', '>', '<']) >= 0 ||
                        candidates.Contains(before) || before.EndsWith('-')) return null;
                    candidates = Data.GetGroup(diagram)?.Links.Keys.ToArray() ?? [];
                }
                else if (before.Length != 0)
                {
                    var group = Data.GetGroup(diagram);
                    if (group == null || before.Contains("%%")) return null;
                    // 行全体を生成する関係のテンプレートは、行の途中では提示しない。
                    var links = group.Links.Keys.Where(link => !group.LinkTemplates.ContainsKey(link)).ToArray();
                    if (links.Any(link => before.EndsWith(link, StringComparison.Ordinal)))
                    {
                        if (diagram is "classDiagram" or "stateDiagram" or "stateDiagram-v2" or "erDiagram" or "block-beta")
                            return null;
                        candidates = group.Nodes.Keys.ToArray();
                    }
                    else if (char.IsWhiteSpace(text[start - 1]) &&
                        (manual || prefix.StartsWith("--", StringComparison.Ordinal)))
                    {
                        candidates = links;
                    }
                    else return null;
                }
            }

            if (!manual && candidates.Contains(text[start..end])) return null;
            var items = candidates.Where(item => item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
            return items.Length == 0 ? null : new(start, end - start, items) { Diagram = diagram };
        }
    }
}
