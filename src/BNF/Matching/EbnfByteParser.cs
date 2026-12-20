using System.Collections.Concurrent;
using Bnf;

namespace Ebnf;

/// <summary>EBNF 規則を使い、入力全体をバイト単位で照合します。</summary>
public sealed class EbnfByteParser : BnfByteParser
{
    private readonly ConcurrentDictionary<string, Func<ReadOnlyMemory<byte>, int>> _specials =
        new(StringComparer.Ordinal);

    /// <summary>解析済みの規則を登録します。ABNF の組み込み規則は追加しません。</summary>
    public EbnfByteParser(IEnumerable<BnfRule> rules)
        : base(rules, isEbnf: true)
    {
    }

    /// <summary>UTF-8 で表された 1 文字を判定する特殊列を登録します。同名の登録は置き換えます。</summary>
    /// <remarks>char 一つで表せない文字や不正な UTF-8 は不一致です。登録は照合前に完了してください。</remarks>
    public void RegisterSpecialSequence(string name, Func<char, bool> predicate)
    {
        if (predicate is null)
        {
            throw new ArgumentNullException(nameof(predicate));
        }
        RegisterSpecialSequenceMatcher(name, input => MatchCharacter(input.Span, predicate));
    }

    /// <summary>現在位置からのバイト列を照合する特殊列を登録します。</summary>
    /// <param name="name">疑問符を含まない特殊列名。前後の空白は無視します。</param>
    /// <param name="matcher">不一致なら -1、一致なら消費したバイト数を返す処理。空一致は 0 です。</param>
    public void RegisterSpecialSequenceMatcher(string name, Func<ReadOnlyMemory<byte>, int> matcher)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }
        name = name.Trim();
        if (name.Length == 0 || name.Contains("?"))
        {
            throw new ArgumentException(BnfMessages.Format("InvalidSpecialName"), nameof(name));
        }
        _specials[name] = matcher ?? throw new ArgumentNullException(nameof(matcher));
    }

    internal int MatchSpecial(string name, ReadOnlyMemory<byte> input)
    {
        if (!_specials.TryGetValue(name, out var matcher))
        {
            throw new InvalidOperationException(BnfMessages.Format("UnknownSpecial", name));
        }

        // コールバックの戻り値が入力範囲を超えた場合は、候補を登録する前に拒否します。
        var width = matcher(input);
        if (width < -1 || width > input.Length)
        {
            throw new InvalidOperationException(BnfMessages.Format("InvalidSpecialWidth", name, width));
        }
        return width;
    }

    /// <summary>先頭の UTF-8 文字が単一の char に収まる場合だけ判定します。</summary>
    private static int MatchCharacter(ReadOnlySpan<byte> bytes, Func<char, bool> predicate)
    {
        if (bytes.IsEmpty)
        {
            return -1;
        }
        if (bytes[0] < 0x80)
        {
            return predicate((char)bytes[0]) ? 1 : -1;
        }

        // 2 または 3 バイトの文字を復号し、過長形式とサロゲートを除外します。
        if (bytes[0] is < 0xC2 or > 0xEF)
        {
            return -1;
        }
        var width = bytes[0] < 0xE0 ? 2 : 3;
        if (bytes.Length < width)
        {
            return -1;
        }
        var value = bytes[0] & (width == 2 ? 0x1F : 0x0F);
        for (var i = 1; i < width; i++)
        {
            if ((bytes[i] & 0xC0) != 0x80)
            {
                return -1;
            }
            value = (value << 6) | (bytes[i] & 0x3F);
        }
        if ((width == 3 && value < 0x800) || char.IsSurrogate((char)value))
        {
            return -1;
        }
        return predicate((char)value) ? width : -1;
    }
}
