using Bnf;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace Tom
{
    public abstract class TomlNode
    {
        internal TomlNode() { }

        /// <summary>親テーブル内のキー。ルートと配列要素にはキーがありません。</summary>
        public string? Key { get; internal set; }

        /// <summary>このノード自身を除く子孫を検索します。TomlTable 型の添字はキーの直接参照です。</summary>
        public IReadOnlyList<TomlNode> this[string query] => FindByKey(query);

        /// <summary>このノードを起点に <see cref="TomlDocument.FindByKey"/> と同じ式で子孫を検索します。</summary>
        public IReadOnlyList<TomlNode> FindByKey(string query)
            => TomlDocument.Search(this, query);
    }

    public sealed class TomlTable : TomlNode
    {
        internal enum Definition { Implicit, Dotted, Header, Inline }
        internal Definition Origin;
        internal readonly Dictionary<string, TomlNode> Entries = new(StringComparer.Ordinal);

        internal TomlTable(Definition origin)
        {
            Origin = origin;
            Values = new ReadOnlyDictionary<string, TomlNode>(Entries);
        }

        public IReadOnlyDictionary<string, TomlNode> Values { get; }
        /// <summary>直下のキーを直接参照します。検索式には FindByKey を使用してください。</summary>
        public new TomlNode this[string key] => Values[key];
        public bool IsInline => Origin == Definition.Inline;

        internal void Add(string key, TomlNode node)
        {
            Entries.Add(key, node);
            node.Key = key;
        }
    }

    public sealed class TomlArray : TomlNode
    {
        internal readonly List<TomlNode> Elements = new();

        internal TomlArray(bool isTableArray)
        {
            IsTableArray = isTableArray;
            Items = Elements.AsReadOnly();
        }

        public bool IsTableArray { get; }
        public IReadOnlyList<TomlNode> Items { get; }
        public TomlNode this[int index] => Items[index];
    }

    public enum TomlKind
    {
        String, Boolean, Integer, Float, OffsetDateTime, LocalDateTime, LocalDate, LocalTime
    }

    public sealed class TomlScalar : TomlNode
    {
        internal TomlScalar(TomlKind kind, string raw, object value)
        {
            Kind = kind;
            Raw = raw;
            Value = value;
        }

        public TomlKind Kind { get; }
        public string Raw { get; }
        /// <summary>文字列、bool、long、double のいずれか。日時は精度と時差を保つため原文の文字列です。</summary>
        public object Value { get; }
    }

    public sealed partial class TomlDocument
    {
        internal TomlDocument() { }

        public TomlTable Root { get; } = new(TomlTable.Definition.Header);

        /// <summary>解析済みの toml 規則の一致結果から文書を構築します。</summary>
        public static TomlDocument FromMatch(BnfByteMatch match)
        {
            if (match.RuleName != "toml")
            {
                throw new ArgumentException(BnfMessages.Get("ExpectedTomlMatch"), nameof(match));
            }

            var document = new TomlDocument();
            document.Append(match, document.Root, 0);
            return document;
        }

        internal TomlTable Append(BnfByteMatch match, TomlTable current, long offset)
        {
            foreach (var expression in match.Children.Where(c => c.RuleName == "expression"))
            {
                foreach (var item in expression.Children)
                {
                    if (item.RuleName == "keyval")
                    {
                        Assign(current, item, offset);
                    }
                    else if (item.RuleName == "table")
                    {
                        current = OpenTable(Root, item.Children.Single(), offset);
                    }
                }
            }
            return current;
        }

        private static FormatException Conflict(BnfByteMatch key, long offset)
            => new(BnfMessages.Format("TomlKeyConflict", key.Value, offset + key.Offset));

        private static (TomlTable Parent, string Name) Resolve(TomlTable parent, BnfByteMatch key, bool header, long offset)
        {
            // key = simple-key / dotted-key。引用符内のピリオドは分割しない。
            var first = key.Children[0];
            if (first.RuleName == "simple-key")
            {
                return (parent, Decode(first.Value));
            }

            var parts = first.Children;
            for (int i = 0; i < parts.Count - 1; i++)
            {
                if (parts[i].RuleName != "simple-key")
                {
                    continue;
                }
                string name = Decode(parts[i].Value);
                if (!parent.Entries.TryGetValue(name, out var node))
                {
                    node = new TomlTable(TomlTable.Definition.Implicit);
                    parent.Add(name, node);
                }
                // 配列テーブルの子ヘッダーは直近の要素に属する。
                if (header && node is TomlArray { IsTableArray: true } array)
                {
                    node = array[array.Items.Count - 1];
                }
                if (node is not TomlTable table || table.IsInline)
                {
                    throw Conflict(key, offset);
                }
                if (!header)
                {
                    if (table.Origin == TomlTable.Definition.Header)
                    {
                        throw Conflict(key, offset);
                    }
                    table.Origin = TomlTable.Definition.Dotted;
                }
                parent = table;
            }
            return (parent, Decode(parts[parts.Count - 1].Value));
        }

        private static TomlTable OpenTable(TomlTable root, BnfByteMatch header, long offset)
        {
            var key = header.Children.Single(c => c.RuleName == "key");
            var (parent, name) = Resolve(root, key, true, offset);
            parent.Entries.TryGetValue(name, out var previous);
            if (header.RuleName == "array-table")
            {
                if (previous is null)
                {
                    previous = new TomlArray(true);
                    parent.Add(name, previous);
                }
                if (previous is not TomlArray { IsTableArray: true } array)
                {
                    throw Conflict(key, offset);
                }
                var element = new TomlTable(TomlTable.Definition.Header);
                array.Elements.Add(element);
                return element;
            }

            if (previous is null)
            {
                var table = new TomlTable(TomlTable.Definition.Header);
                parent.Add(name, table);
                return table;
            }
            if (previous is TomlTable { Origin: TomlTable.Definition.Implicit } implicitTable)
            {
                implicitTable.Origin = TomlTable.Definition.Header;
                return implicitTable;
            }
            throw Conflict(key, offset);
        }

        private static void Assign(TomlTable table, BnfByteMatch pair, long offset)
        {
            var key = pair.Children.Single(c => c.RuleName == "key");
            var (parent, name) = Resolve(table, key, false, offset);
            if (parent.Entries.ContainsKey(name))
            {
                throw Conflict(key, offset);
            }
            parent.Add(name, ReadValue(pair.Children.Single(c => c.RuleName == "val"), offset));
        }

        // 配列とインラインテーブルの再帰規則を同じ深さの要素として列挙する。
        private static IEnumerable<BnfByteMatch> Members(BnfByteMatch container, string list, string element)
        {
            var cursor = container.Children.FirstOrDefault(c => c.RuleName == list);
            while (cursor != null)
            {
                yield return cursor.Children.Single(c => c.RuleName == element);
                cursor = cursor.Children.FirstOrDefault(c => c.RuleName == list);
            }
        }

        private static TomlNode ReadValue(BnfByteMatch value, long offset)
        {
            var node = value.Children.Single();
            switch (node.RuleName)
            {
                case "array":
                    var array = new TomlArray(false);
                    foreach (var item in Members(node, "array-values", "val"))
                    {
                        array.Elements.Add(ReadValue(item, offset));
                    }
                    return array;
                case "inline-table":
                    var table = new TomlTable(TomlTable.Definition.Inline);
                    foreach (var pair in Members(node, "inline-table-keyvals", "keyval"))
                    {
                        Assign(table, pair, offset);
                    }
                    return table;
                case "string":
                    return new TomlScalar(TomlKind.String, node.Value, Decode(node.Value));
                case "boolean":
                    return new TomlScalar(TomlKind.Boolean, node.Value, bool.Parse(node.Value));
                case "integer":
                    return new TomlScalar(TomlKind.Integer, node.Value, Integer(node.Value.Replace("_", "")));
                case "float":
                    return new TomlScalar(TomlKind.Float, node.Value, Float(node.Value.Replace("_", "")));
                case "date-time":
                    var kind = node.Children.Single().RuleName switch
                    {
                        "offset-date-time" => TomlKind.OffsetDateTime,
                        "local-date-time" => TomlKind.LocalDateTime,
                        "local-date" => TomlKind.LocalDate,
                        "local-time" => TomlKind.LocalTime,
                        _ => throw new FormatException(BnfMessages.Format("InvalidTomlDateTime", node.Value))
                    };
                    return new TomlScalar(kind, node.Value, node.Value);
                default:
                    throw new FormatException(BnfMessages.Format("UnexpectedTomlValueRule", node.RuleName));
            }
        }

        private static long Integer(string text)
        {
            int radix = text.Length > 2 && text[0] == '0'
                ? text[1] switch { 'x' => 16, 'o' => 8, 'b' => 2, _ => 10 }
                : 10;
            return radix == 10 ? long.Parse(text, CultureInfo.InvariantCulture)
                : checked((long)Convert.ToUInt64(text.Substring(2), radix));
        }

        private static double Float(string text) => text switch
        {
            "nan" or "+nan" or "-nan" => double.NaN,
            "inf" or "+inf" => double.PositiveInfinity,
            "-inf" => double.NegativeInfinity,
            _ => double.Parse(text, CultureInfo.InvariantCulture)
        };

        private static string Decode(string text)
        {
            if (text[0] != '"' && text[0] != '\'')
            {
                return text;
            }
            int quotes = text.StartsWith("\"\"\"", StringComparison.Ordinal)
                || text.StartsWith("'''", StringComparison.Ordinal) ? 3 : 1;
            string body = text.Substring(quotes, text.Length - 2 * quotes);
            if (quotes == 3)
            {
                body = body.Replace("\r\n", "\n");
                if (body.StartsWith("\n", StringComparison.Ordinal))
                {
                    body = body.Substring(1);
                }
            }
            if (text[0] == '\'' || !body.Contains("\\"))
            {
                return body;
            }

            var result = new StringBuilder();
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != '\\')
                {
                    result.Append(body[i]);
                    continue;
                }
                char escape = body[++i];
                if (escape is 'u' or 'U')
                {
                    int digits = escape == 'u' ? 4 : 8;
                    int code = int.Parse(body.Substring(i + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    if (code < 0 || code > 0x10FFFF || code is >= 0xD800 and <= 0xDFFF)
                    {
                        throw new FormatException(BnfMessages.Get("InvalidTomlUnicodeEscape"));
                    }
                    result.Append(char.ConvertFromUtf32(code));
                    i += digits;
                }
                else if (escape is ' ' or '\t' or '\n')
                {
                    while (i + 1 < body.Length && body[i + 1] is ' ' or '\t' or '\n')
                    {
                        i++;
                    }
                }
                else
                {
                    result.Append(escape switch
                    {
                        'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t',
                        '"' => '"', '\\' => '\\',
                        _ => throw new FormatException(BnfMessages.Format("InvalidTomlEscape", escape))
                    });
                }
            }
            return result.ToString();
        }
    }
}
