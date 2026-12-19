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
            ?? throw new DataException(ExceptionMessages.Format("CommandParseFailed", DescribePosition(arguments, offset)));
    }

    /// <summary>
    /// 指定した名前付き ABNF 規則に従って引数を解析します。
    /// </summary>
    /// <remarks>引数は NUL 区切り文字で連結されます。引数に NUL 文字が含まれる場合は、解析前に拒否されます。</remarks>
    /// <param name="ruleString">ABNF 文法テキスト。</param>
    /// <param name="ruleName">解析対象の規則名。</param>
    /// <param name="args">NUL 区切り文字で連結し、UTF-8 に変換する引数値。</param>
    /// <param name="track"><see langword="true"/> の場合、解析時に到達した最大バイトオフセットを返します。</param>
    /// <param name="furthestOffset">解析時に到達した最大バイトオフセット。</param>
    /// <returns>解析された規則に一致した場合は一致結果、引数に NUL が含まれるか解析に失敗した場合は <see langword="null"/>。</returns>
    private static AbnfByteMatch? ParseCore(string ruleString, string ruleName, IEnumerable<string> args, bool track, out int furthestOffset)
    {
        furthestOffset = 0;
        var arguments = args as string[] ?? args.ToArray();

        // 引数に NUL が含まれる場合は、解析前に拒否する。
        foreach (var arg in arguments) {
            int nul = arg.IndexOf('\0');
            if (nul >= 0) {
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

    /// <summary>
    /// 引数配列内の停止位置を、引数番号、文字位置、または入力末尾として表す文字列を取得します。
    /// </summary>
    /// <param name="args">検索対象の引数配列。</param>
    /// <param name="offset">入力全体の先頭からの停止位置を示すバイト数。</param>
    /// <returns>停止位置を表す文字列。</returns>
    private static string DescribePosition(string[] args, int offset)
    {
        for (int i = 0; i < args.Length; i++) {
            int column = 1;
            string arg = args[i];

            // 引数を UTF-8 バイト列として解釈し、停止位置までの文字数を数えます。
            for (int index = 0; index < arg.Length; column++) {
                int length = char.IsSurrogatePair(arg, index) ? 2 : 1;
                int bytes = length == 2 ? 4 : arg[index] <= 0x7F ? 1 : arg[index] <= 0x7FF ? 2 : 3;

                // 停止位置がこの文字のバイト範囲内にある場合は、停止位置を表す文字列を返します。
                if (offset < bytes) {
                    string value = char.IsControl(arg[index])
                        ? $"U+{(int)arg[index]:X4}"
                        : arg.Substring(index, length);
                    return ExceptionMessages.Format("CommandArgumentPosition", i + 1, column, value);
                }

                offset -= bytes;
                index += length;
            }

            // 停止位置がこの引数の末尾にある場合は、停止位置を表す文字列を返します。
            if (offset == 0) {
                return ExceptionMessages.Format("CommandArgumentEnd", i + 1, column - 1);
            }

            offset--; // 引数を区切る NUL
        }

        return ExceptionMessages.Get("CommandInputEnd");
    }
}
