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

    private static TomlNode? ReadValue(BnfByteMatch value, long offset, out TomlParseError? error)
    {
        error = null;
        var node = value.Children.Single();
        switch (node.RuleName)
        {
            case "array":
                var array = new TomlArray(false);
                foreach (var item in Members(node, "array-values", "val"))
                {
                    var element = ReadValue(item, offset, out error);
                    if (element is null) return null;
                    array.Elements.Add(element);
                }
                return array;
            case "inline-table":
                var table = new TomlTable(TomlTable.Definition.Inline);
                foreach (var pair in Members(node, "inline-table-keyvals", "keyval"))
                {
                    error = Assign(table, pair, offset);
                    if (error != null) return null;
                }
                return table;
            case "string":
                var decoded = DecodeToken(node, offset, out error);
                return decoded is null ? null : new TomlScalar(TomlKind.String, node.Value, decoded);
            case "boolean":
                return new TomlScalar(TomlKind.Boolean, node.Value, bool.Parse(node.Value));
            case "integer":
            case "float":
                try
                {
                    string number = node.Value.Replace("_", "");
                    return node.RuleName == "integer"
                        ? new TomlScalar(TomlKind.Integer, node.Value, Integer(number))
                        : new TomlScalar(TomlKind.Float, node.Value, Float(number));
                }
                catch (OverflowException ex)
                {
                    error = new TomlParseError(TomlErrorKind.NumericOverflow, ex.Message, node.Source, node.Offset, offset);
                    return null;
                }
            case "date-time":
                var kind = node.Children.Single().RuleName switch
                {
                    "offset-date-time" => TomlKind.OffsetDateTime,
                    "local-date-time" => TomlKind.LocalDateTime,
                    "local-date" => TomlKind.LocalDate,
                    "local-time" => TomlKind.LocalTime,
                    _ => throw new FormatException(BnfMessages.Format("InvalidTomlDateTime", node.Value))
                };
                if (!IsValidDateTime(node.Value, kind))
                {
                    error = new TomlParseError(TomlErrorKind.InvalidDateTime,
                        BnfMessages.Format("InvalidTomlDateTime", node.Value), node.Source, node.Offset, offset);
                    return null;
                }
                return new TomlScalar(kind, node.Value, node.Value);
            default:
                throw new FormatException(BnfMessages.Format("UnexpectedTomlValueRule", node.RuleName));
        }
    }

    // ABNF が桁数と区切りを検証済み。小数秒と時差は原文のまま保持する。
    private static bool IsValidDateTime(string text, TomlKind kind)
    {
        int Pair(int index) => (text[index] - '0') * 10 + text[index + 1] - '0';

        if (kind != TomlKind.LocalTime)
        {
            int year = Pair(0) * 100 + Pair(2);
            int month = Pair(5);
            int day = Pair(8);
            // 0000 年はグレゴリオ暦の 400 年周期で判定する。
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year == 0 ? 400 : year, month))
                return false;
            if (kind == TomlKind.LocalDate) return true;
        }

        int time = kind == TomlKind.LocalTime ? 0 : 11;
        int hour = Pair(time);
        int minute = Pair(time + 3);
        int second = Pair(time + 6);
        if (hour > 23 || minute > 59 || second > 60) return false;

        if (kind != TomlKind.OffsetDateTime) return true;
        int utcMinutes = hour * 60 + minute;
        int sign = text.Length - 6;
        if (text[sign] is '+' or '-')
        {
            int offsetHour = Pair(sign + 1);
            int offsetMinute = Pair(sign + 4);
            if (offsetHour > 23 || offsetMinute > 59) return false;
            int delta = offsetHour * 60 + offsetMinute;
            utcMinutes += text[sign] == '+' ? -delta : delta;
        }
        return second != 60 || (utcMinutes + 1440) % 1440 == 1439;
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
