using Bnf;
using System.Globalization;

namespace Toml;

public sealed partial class TomlDocument
{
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
        _ => ParseFiniteFloat(text)
    };

    private static double ParseFiniteFloat(string text)
    {
        double value = double.Parse(text, CultureInfo.InvariantCulture);
        return double.IsInfinity(value) ? throw new OverflowException() : value;
    }
}
