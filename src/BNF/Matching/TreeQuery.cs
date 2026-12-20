using Abnf;
using System.Globalization;

namespace Bnf
{
    /// <summary>BNF の規則名検索と TOML のキー検索に共通の構文と評価処理です。</summary>
    internal sealed class TreeQuery
    {
        private const string Grammar = """
            query      = ws / ws [ direct ] seg *( direct seg )
            direct     = ">" ws
            seg        = step / step range
            step       = [ mode ] name ws
            mode       = "^" / "$" / "*"
            name       = name-start *name-char
            name-start = ALPHA
            name-char  = name-start / DIGIT / "-"
            ALPHA      = %x41-5A / %x61-7A
            DIGIT      = %x30-39
            range      = ":" bound ".." bound
            bound      = ws [ 1*DIGIT ws ]
            ws         = *SP
            SP         = %x20
            """;

        private readonly Lazy<AbnfByteParser> _parser;
        private readonly StringComparison _comparison;
        private readonly bool _preserveUnicodeSpaces;
        private readonly Func<string, string>? _decode;

        // 文法ごとに解析した条件だけを保持し、検索対象や結果は共有しない。
        private const int CacheCapacity = 128;
        private const int MaxCachedLength = 1024;
        private readonly Dictionary<string, Lazy<Step>[]> _cache = new(StringComparer.Ordinal);
        private readonly Queue<string> _insertionOrder = new();
        private readonly record struct Step(char Mode, string Name, int Start, int End);

        internal TreeQuery(StringComparison comparison, string extraRules = "", Func<string, string>? decode = null,
            bool preserveUnicodeSpaces = false)
        {
            _comparison = comparison;
            _decode = decode;
            _preserveUnicodeSpaces = preserveUnicodeSpaces;
            _parser = new(() => new AbnfByteParser(AbnfParser.Parse(Grammar + "\r\n" + extraRules + "\r\n")));
        }

        private string TrimQuery(string query) => _preserveUnicodeSpaces ? query.Trim(' ') : query.Trim();

        internal void Validate(string query)
        {
            var text = TrimQuery(query);
            if (text.Length == 0) return;

            // 検索では到達しない段も含めて、範囲とキーのデコードを評価する。
            foreach (var step in GetSteps(text))
            {
                _ = step.Value;
            }
        }

        internal List<T> Find<T>(string query, bool empty, Func<bool, IEnumerable<T>> roots,
            Func<T, IEnumerable<T>> children, Func<T, string> getName)
        {
            if (query is null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            var text = TrimQuery(query);
            if (text.Length == 0)
            {
                return empty ? new() : roots(false).ToList();
            }

            var steps = GetSteps(text);
            if (empty)
            {
                return new();
            }
            var candidates = roots(text[0] == '>');
            var selected = new List<T>();
            foreach (var step in steps)
            {
                var (mode, name, start, end) = step.Value;
                if (start == end)
                {
                    return new();
                }

                selected = new List<T>();
                int index = 0;
                foreach (var item in candidates)
                {
                    string key = getName(item);
                    bool matches = mode switch
                    {
                        '^' => key.StartsWith(name, _comparison),
                        '$' => key.EndsWith(name, _comparison),
                        '*' => key.IndexOf(name, _comparison) >= 0,
                        _ => string.Equals(key, name, _comparison)
                    };
                    if (!matches)
                    {
                        continue;
                    }
                    if (index >= start)
                    {
                        selected.Add(item);
                    }
                    if (++index == end)
                    {
                        break;
                    }
                }
                if (selected.Count == 0)
                {
                    break;
                }
                candidates = selected.SelectMany(children);
            }
            return selected;
        }

        private Lazy<Step>[] GetSteps(string text)
        {
            if (text.Length > MaxCachedLength)
            {
                return ParseSteps(text);
            }
            lock (_cache)
            {
                if (_cache.TryGetValue(text, out var cached))
                {
                    return cached;
                }
            }

            // 他の検索を待たせないよう、解析中はロックを解放する。
            var steps = ParseSteps(text);
            lock (_cache)
            {
                if (_cache.TryGetValue(text, out var cached))
                {
                    return cached;
                }
                if (_cache.Count == CacheCapacity)
                {
                    _cache.Remove(_insertionOrder.Dequeue());
                }
                _cache.Add(text, steps);
                _insertionOrder.Enqueue(text);
                return steps;
            }
        }

        private Lazy<Step>[] ParseSteps(string text)
        {
            var syntax = _parser.Value.Parse("query", text)
                ?? throw new FormatException(BnfMessages.Get("InvalidQuerySyntax"));
            return syntax.Children.Where(c => c.RuleName == "seg").Select(CreateStep).ToArray();
        }

        private Lazy<Step> CreateStep(BnfByteMatch segment)
        {
            var step = segment.Children[0];
            char mode = step.Children[0].RuleName == "mode" ? step.Children[0].Value[0] : '\0';
            string name = step.Children[mode == '\0' ? 0 : 1].Value;
            var bounds = segment.Children.Count > 1 ? segment.Children[1].Children : null;
            string lower = bounds?[0].Value ?? "";
            string upper = bounds?[1].Value ?? "";

            // 前段で候補がなくなった場合、後続の段の範囲は従来どおり評価しない。
            return new Lazy<Step>(() =>
            {
                var decoded = _decode?.Invoke(name) ?? name;
                int start = Bound(lower, 0);
                int end = Bound(upper, int.MaxValue);
                if (start > end)
                {
                    throw new FormatException(BnfMessages.Get("QueryStartExceedsEnd"));
                }
                return new Step(mode, decoded, start, end);
            }, LazyThreadSafetyMode.PublicationOnly);
        }

        private static int Bound(string text, int fallback)
        {
            text = text.Trim();
            if (text.Length == 0)
            {
                return fallback;
            }
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                ? value : throw new FormatException(BnfMessages.Get("InvalidQueryBound"));
        }
    }
}
