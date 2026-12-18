using System.Collections.ObjectModel;
using System.Numerics;

namespace Abnf;

/// <summary>単一の数値、数値の列、または両端を含む数値範囲を表します。</summary>
/// <param name="Radix">数値の基数。%b は 2、%d は 10、%x は 16。</param>
/// <param name="Values">単一の値または値の列。範囲の場合は始点だけを格納します。</param>
/// <param name="RangeEnd">範囲の終点。単一の値または値の列の場合は null。</param>
public sealed record AbnfNumeric(int Radix, IReadOnlyList<BigInteger> Values, BigInteger? RangeEnd) : AbnfExpression
{
    /// <summary>数値 1 つが扱えるバイト数の上限（64 ビット）。</summary>
    internal const int MaxWidth = 8;

    /// <summary>
    /// 数値の大きさから、ビッグエンディアンで表すために必要な最小バイト数（1～8）を取得します。
    /// </summary>
    /// <param name="value">判定する数値。</param>
    /// <returns>バイト数。負の値、または 8 バイトを超える値の場合は 0。</returns>
    internal static int GetWidth(BigInteger value)
    {
        if (value.Sign < 0)
            return 0;

        var width = 1;
        var limit = BigInteger.One << 8;
        while (value >= limit) {
            if (width == MaxWidth)
                return 0;

            width++;
            limit <<= 8;
        }

        return width;
    }

    /// <summary>
    /// 数値の列の各値について、必要なバイト数の合計を取得します。
    /// </summary>
    /// <param name="values">数値の列。</param>
    /// <returns>バイト数の合計。いずれかが 8 バイトを超える場合は 0 を含みます。</returns>
    internal static int SumWidths(IReadOnlyList<BigInteger> values)
    {
        var total = 0;
        foreach (var value in values)
            total += GetWidth(value);

        return total;
    }

    /// <summary>
    /// 照合に必要なバイト数を取得します。範囲は終点の幅、単一値と連結は各値の幅の合計です。
    /// </summary>
    internal int Width => Values is ParsedValues parsed
        ? parsed.Width
        : RangeEnd is { } end ? GetWidth(end) : SumWidths(Values);

    /// <summary>
    /// 文法パーサーが作った読み取り専用の値の列に、照合用のバイト列と幅を保持する。
    /// </summary>
    internal sealed class ParsedValues : ReadOnlyCollection<BigInteger>
    {
        /// <summary>
        /// パースされた数値の列から、照合用の情報を作成します。
        /// </summary>
        /// <param name="values">パースされた数値の列。</param>
        /// <param name="rangeEnd">範囲の終点。範囲でなければ null。</param>
        internal ParsedValues(List<BigInteger> values, BigInteger? rangeEnd) : base(values)
        {
            if (rangeEnd is { } end) {
                Width = GetWidth(end);
                if (Width == 0 || values.Count != 1 || GetWidth(values[0]) == 0)
                    throw new ArgumentOutOfRangeException(nameof(rangeEnd));
                Bytes = null;
                return;
            }

            Width = SumWidths(values);
            if (Width == 0)
                throw new ArgumentOutOfRangeException(nameof(values));
            Bytes = ToBytes(values);
        }

        /// <summary>照合に必要なバイト数。範囲は終点の幅、単一値と連結は各値の幅の合計。</summary>
        internal int Width { get; }

        /// <summary>単一値または連結の場合の、ビッグエンディアンのバイト列。範囲の場合は null。</summary>
        internal byte[]? Bytes { get; }

        /// <summary>
        /// 各値を、その値に必要な幅のビッグエンディアンのバイト列に変換して連結します。
        /// </summary>
        /// <param name="values">パースされた数値の列。</param>
        /// <returns>連結したバイト列。</returns>
        private static byte[] ToBytes(List<BigInteger> values)
        {
            var bytes = new List<byte>();
            foreach (var value in values) {
                var width = GetWidth(value);
                for (var i = width - 1; i >= 0; i--)
                    bytes.Add((byte)((value >> (8 * i)) & 0xFF));
            }

            return bytes.ToArray();
        }
    }
}
