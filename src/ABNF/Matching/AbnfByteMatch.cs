using System.Runtime.InteropServices;
using System.Text;

namespace Abnf;

/// <summary>バイト列に一致した規則と、その入力範囲を表します。</summary>
public sealed class AbnfByteMatch
{
    /// <summary>照合の対象となった入力全体のバイト列を取得します。</summary>
    public ReadOnlyMemory<byte> Source { get; }

    /// <summary>文法で規則を定義したときの名前を取得します。</summary>
    public string RuleName { get; }

    /// <summary>入力先頭を 0 とした、一致開始位置のバイト単位のオフセットを取得します。</summary>
    public int Offset { get; }

    /// <summary>一致したバイト数を取得します。</summary>
    public int Length { get; }

    /// <summary>この規則から直接参照した規則の一致結果を、照合した順に取得します。</summary>
    /// <remarks>入力を進めずに反復の最小回数を満たすために使った一致結果は省略されます。</remarks>
    public AbnfByteMatchList Children { get; }

    /// <summary>一致したバイト範囲を UTF-8 としてデコードした文字列を取得します。</summary>
    public string Value {
        get {
            // 一致範囲が配列を参照している場合は、バイト列をコピーせずにデコードします。
            var bytes = Source.Slice(Offset, Length);
            return MemoryMarshal.TryGetArray(bytes, out var segment) && segment.Array is { } array
                ? Encoding.UTF8.GetString(array, segment.Offset, segment.Count)
                : Encoding.UTF8.GetString(bytes.ToArray());
        }
    }

    /// <summary>一致した範囲のバイト列をコピーして取得します。</summary>
    public ReadOnlyMemory<byte> Raw => Source.Slice(Offset, Length).ToArray();

    /// <summary>子孫の一致結果から、規則名の検索式に一致するものを取得します。</summary>
    /// <param name="ruleName">規則名または <see cref="AbnfByteMatchList.FindByRuleName"/> の検索式。</param>
    public AbnfByteMatchList this[string ruleName] => AbnfByteMatchList.FindByRuleName(Children, ruleName);

    /// <summary>指定した入力と一致範囲から、規則の一致結果を初期化します。</summary>
    /// <param name="source">照合の対象となった入力全体のバイト列。</param>
    /// <param name="ruleName">一致した規則の名前。</param>
    /// <param name="offset">入力先頭から一致開始位置までのバイト数。</param>
    /// <param name="length">一致したバイト数。</param>
    /// <param name="children">直接参照した規則の一致結果を照合した順に並べた一覧。</param>
    public AbnfByteMatch(ReadOnlyMemory<byte> source, string ruleName, int offset, int length, AbnfByteMatchList children)
    {
        Source = source;
        RuleName = ruleName;
        Offset = offset;
        Length = length;
        Children = children;
    }

    /// <summary>一致結果をツリー形式の文字列で返します。</summary>
    /// <returns>先頭のインデントを付けずに整形したツリー。</returns>
    public override string ToString() => ToTreeString();

    /// <summary>規則名、一致したバイト範囲、一致内容をツリー形式に整形します。</summary>
    /// <param name="indent">この一致結果の行頭に付けるインデント。子の階層ごとに空白 2 つが追加されます。</param>
    /// <returns>開始位置を含み終了位置を含まないバイト範囲と、UTF-8 としてデコードした一致内容を含むツリー。</returns>
    public string ToTreeString(string indent = "") => FormatTree(indent, asHex: false);

    /// <summary>規則名、一致したバイト範囲、一致内容をツリー形式に整形します。</summary>
    /// <param name="indent">各行の先頭に付けるインデント。子の階層ごとに空白 2 つが追加されます。</param>
    /// <returns>一致した各バイトを空白区切りの大文字 2 桁の 16 進数で表したツリー。</returns>
    public string ToHexTreeString(string indent = "") => FormatTree(indent, asHex: true);

    /// <summary>
    /// 一致ツリーをインデント付きのテキストとして整形します。
    /// </summary>
    /// <param name="indent">各行の先頭に付けるインデント文字列。</param>
    /// <param name="asHex"><see langword="true" /> の場合は一致したバイト範囲を 16 進数で整形し、それ以外の場合はデコードしたテキストで整形します。</param>
    /// <returns>整形された一致ツリー。</returns>
    private string FormatTree(string indent, bool asHex)
    {
        var sb = new StringBuilder();

        // ツリー形式での出力のためのスタックを初期化します。
        var pending = new Stack<(AbnfByteMatch Match, int Indentation)>();
        pending.Push((this, 0));

        while (pending.Count > 0) {
            // スタックから一致結果を取り出し、ツリー形式で出力します。
            var (match, indentation) = pending.Pop();

            // インデントに続けて規則名と一致範囲を追加します。
            sb.Append(indent).Append(' ', indentation).Append(match.RuleName)
                .Append(" [").Append(match.Offset).Append(", ").Append(match.Offset + match.Length)
                .Append(") ");

            if (asHex) {
                // 一致範囲のバイト列をコピーせずに 16 進数で出力します。
                AppendHexBytes(sb, match.Source.Span.Slice(match.Offset, match.Length));
            }
            else {
                // 一致結果のバイト範囲を取得し、UTF-8 としてデコードします。
                sb.Append(match.Value);
            }
            sb.AppendLine();

            // 逆順で積み、元の照合順で子規則を出力します。
            for (var index = match.Children.Count - 1; index >= 0; index--) {
                pending.Push((match.Children[index], indentation + 2));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// バイトスパンの 16 進数表現を文字列ビルダーに追加します。
    /// </summary>
    /// <remarks>各バイトは 2 桁の大文字 16 進数で表され、連続するバイトはスペースで区切られます。</remarks>
    /// <param name="sb">16 進数バイトを受け取る文字列ビルダー。</param>
    /// <param name="bytes">変換して追加するバイト。</param>
    private static void AppendHexBytes(StringBuilder sb, ReadOnlySpan<byte> bytes)
    {
        const string hexDigits = "0123456789ABCDEF";
        for (var index = 0; index < bytes.Length; index++) {
            if (index > 0) {
                sb.Append(' ');
            }

            // 上位と下位の 4 ビットをそれぞれ 1 文字に変換します。
            var value = bytes[index];
            sb.Append(hexDigits[value >> 4]).Append(hexDigits[value & 0x0F]);
        }
    }
}
