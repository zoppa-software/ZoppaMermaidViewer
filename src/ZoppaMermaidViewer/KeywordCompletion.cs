namespace ZoppaMermaidViewer
{
    internal sealed record KeywordCompletion(int Start, int Length, string[] Items)
    {
        internal static readonly string[] Diagrams =
        [
            "flowchart", "graph", "sequenceDiagram", "classDiagram", "stateDiagram-v2",
            "erDiagram", "gantt", "pie", "journey", "gitGraph", "mindmap", "timeline",
            "quadrantChart", "requirementDiagram", "C4Context", "C4Container", "C4Component",
            "C4Dynamic", "C4Deployment", "xychart-beta", "sankey-beta", "block-beta",
            "architecture-beta", "packet-beta", "kanban"
        ];

        internal static readonly string[] Directions = ["TD", "TB", "BT", "LR", "RL"];
        private static readonly string[] Flow = ["subgraph", "end", "direction", "style", "classDef", "class", "linkStyle", "click"];

        internal static string[] Keywords(string diagram) => diagram switch
        {
            "flowchart" or "graph" => Flow,
            "sequenceDiagram" => ["participant", "actor", "autonumber", "activate", "deactivate", "Note", "loop", "alt", "else", "opt", "par", "and", "critical", "option", "break", "rect", "box", "end", "create", "destroy", "link", "links"],
            "classDiagram" => ["class", "namespace", "direction", "note", "click", "style", "classDef", "cssClass"],
            "stateDiagram" or "stateDiagram-v2" => ["state", "direction", "note", "end note", "classDef", "class"],
            "erDiagram" => ["direction", "style", "classDef", "class"],
            "gantt" => ["title", "dateFormat", "axisFormat", "tickInterval", "excludes", "includes", "section", "todayMarker", "weekday", "click"],
            "gitGraph" => ["commit", "branch", "checkout", "switch", "merge", "cherry-pick"],
            "timeline" or "journey" => ["title", "section"],
            "pie" => ["title", "showData"],
            "xychart-beta" => ["title", "x-axis", "y-axis", "line", "bar"],
            "quadrantChart" => ["title", "x-axis", "y-axis", "quadrant-1", "quadrant-2", "quadrant-3", "quadrant-4"],
            "architecture-beta" => ["group", "service", "junction"],
            "block-beta" => ["columns", "block", "space", "end", "style", "classDef", "class"],
            _ => []
        };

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
            if ((!direction && before.Length != 0) || (!manual && prefix.Length < (direction ? 1 : 2)))
            {
                return null;
            }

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
                    candidates = Keywords(row.Split([' ', '\t', ';'], 2)[0]);
                    break;
                }
                if (header) return null;
            }

            if (!manual && candidates.Contains(text[start..end])) return null;
            var items = candidates.Where(item => item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
            return items.Length == 0 ? null : new(start, end - start, items);
        }
    }
}
