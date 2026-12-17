using System.Data;
using System.Text;

namespace Abnf;

/// <summary>
/// ABNF 形式で定義された規則に従ってコマンドライン引数を解析します。
/// </summary>
public sealed class AbnfCommandParser
{
    /// <summary>
    /// 指定した ABNF 文法の開始規則に従ってコマンドライン引数を解析します。
    /// </summary>
    /// <param name="ruleString">ABNF 形式で記述した文法。</param>
    /// <param name="ruleName">開始規則の名前。</param>
    /// <param name="args">解析するコマンドライン引数。</param>
    /// <returns>入力全体が一致した場合は <see cref="AbnfByteMatch"/>、一致しない場合は <see langword="null"/>。</returns>
    public static AbnfByteMatch? Parse(string ruleString, string ruleName, IEnumerable<string> args)
        => ParseCore(ruleString, ruleName, args, false, out _);

    /// <summary>引数が規則に一致しない場合は停止位置を含む DataException を送出します。</summary>
    public static AbnfByteMatch ParseOrThrow(string ruleString, string ruleName, IEnumerable<string> args)
    {
        var arguments = args as string[] ?? args.ToArray();
        return ParseCore(ruleString, ruleName, arguments, true, out int offset)
            ?? throw new DataException($"引数を解析できませんでした。{DescribePosition(arguments, offset)}");
    }
    private static AbnfByteMatch? ParseCore(string ruleString, string ruleName, IEnumerable<string> args, bool track, out int furthestOffset)
    {
        // 引数内の NUL は、連結後には引数の区切りと区別できない。
        furthestOffset = 0;
        var arguments = args as string[] ?? args.ToArray();
        foreach (var arg in arguments)
        {
            int nul = arg.IndexOf('\0');
            if (nul >= 0)
            {
                furthestOffset += Encoding.UTF8.GetByteCount(arg.Substring(0, nul));
                return null;
            }

            furthestOffset += Encoding.UTF8.GetByteCount(arg) + 1;
        }
        // ABNF 文法を解析して規則の一覧を取得します。
        var rules = AbnfParser.Parse(ruleString);

        // 引数を NUL 文字で連結し、UTF-8 のバイト列に変換します。
        var input = Encoding.UTF8.GetBytes(string.Join("\0", arguments));

        // 解析した規則でバイト列パーサーを初期化します。
        var parser = new AbnfByteParser(rules);
        return track
            ? parser.Parse(ruleName, input, out furthestOffset)
            : parser.Parse(ruleName, input);
    }

    private static string DescribePosition(string[] args, int offset)
    {
        for (int i = 0; i < args.Length; i++) {
            int column = 1;
            string arg = args[i];
            for (int index = 0; index < arg.Length; column++)
            {
                int length = char.IsSurrogatePair(arg, index) ? 2 : 1;
                int bytes = length == 2 ? 4 : arg[index] <= 0x7F ? 1 : arg[index] <= 0x7FF ? 2 : 3;
                if (offset < bytes)
                {
                    string value = char.IsControl(arg[index])
                        ? $"U+{(int)arg[index]:X4}"
                        : arg.Substring(index, length);
                    return $"第{i + 1}引数の{column}文字目「{value}」で停止しました。";
                }

                offset -= bytes;
                index += length;
            }
            if (offset == 0) {
                return $"第{i + 1}引数の末尾で停止しました（{column - 1}文字一致）。";
            }

            offset--; // 引数を区切る NUL
        }

        return "入力の末尾で停止しました。";
    }
}
