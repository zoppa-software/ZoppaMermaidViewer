using System.Data;
using System.Diagnostics;
using System.Text;

namespace Bnf;

/// <summary>引数の検証、UTF-8 への変換と停止位置の計算を共通化します。</summary>
internal static class BnfCommandParser
{
    /// <summary>文法ごとのパーサーを使い、不一致の場合は引数内の停止位置を通知します。</summary>
    internal static BnfByteMatch ParseOrThrow(Func<BnfByteParser> createParser, string ruleName, IEnumerable<string> args)
    {
        var arguments = args as string[] ?? args.ToArray();
        return ParseCore(createParser, ruleName, arguments, true, out int offset)
            ?? throw new DataException(BnfMessages.Format("CommandParseFailed", DescribePosition(arguments, offset)));
    }

    internal static BnfByteMatch ParseOrThrow(Func<BnfByteParser> createParser, string ruleName, ReadOnlyMemory<byte> source)
    {
        int furthestOffset = source.Length + 1;

        // 呼び出し元が指定した文法で規則を解析し、照合器を初期化します。
        var parser = createParser();

        // 停止位置が必要な場合だけ最遠一致位置を追跡します。
        return parser.Parse(ruleName, source, out furthestOffset) 
            ?? throw new DataException(BnfMessages.Format("CommandParseFailed", furthestOffset));
    }

    /// <summary>
    /// 指定した文法の開始規則に従って引数を解析します。
    /// </summary>
    /// <remarks>引数は NUL 区切り文字で連結されます。引数に NUL 文字が含まれる場合は、解析前に拒否されます。</remarks>
    /// <param name="createParser">引数を検証した後に文法を解析して照合器を作成する処理。</param>
    /// <param name="ruleName">解析対象の規則名。</param>
    /// <param name="args">NUL 区切り文字で連結し、UTF-8 に変換する引数値。</param>
    /// <param name="track"><see langword="true"/> の場合、解析時に到達した最大バイトオフセットを返します。</param>
    /// <param name="furthestOffset">解析時に到達した最大バイトオフセット。</param>
    /// <returns>解析された規則に一致した場合は一致結果、引数に NUL が含まれるか解析に失敗した場合は <see langword="null"/>。</returns>
    internal static BnfByteMatch? ParseCore(Func<BnfByteParser> createParser, string ruleName, IEnumerable<string> args, bool track, out int furthestOffset)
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

        // 呼び出し元が指定した文法で規則を解析し、照合器を初期化します。
        var parser = createParser();

        // 引数を NUL 文字で連結し、UTF-8 のバイト列に変換します。
        var input = Encoding.UTF8.GetBytes(string.Join("\0", arguments));

        // 停止位置が必要な場合だけ最遠一致位置を追跡します。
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
                    return BnfMessages.Format("CommandArgumentPosition", i + 1, column, value);
                }

                offset -= bytes;
                index += length;
            }

            // 停止位置がこの引数の末尾にある場合は、停止位置を表す文字列を返します。
            if (offset == 0) {
                return BnfMessages.Format("CommandArgumentEnd", i + 1, column - 1);
            }

            offset--; // 引数を区切る NUL
        }

        return BnfMessages.Get("CommandInputEnd");
    }
}
