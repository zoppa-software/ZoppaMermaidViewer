using System.Numerics;
using Bnf;

namespace Abnf;

/// <summary>ABNF の規則名を大文字・小文字の区別なく照合します。</summary>
public sealed class AbnfByteParser : BnfByteParser
{
    /// <summary>文法で定義されていない基本規則を補うための組み込み規則です。</summary>
    private static readonly IReadOnlyList<BnfRule> CoreRules =
    [
        Rule("ALPHA", Alternation(Range(0x41, 0x5A), Range(0x61, 0x7A))),
        Rule("BIT", Alternation(Literal("0"), Literal("1"))),
        Rule("CHAR", Range(0x01, 0x7F)),
        Rule("CR", Byte(0x0D)),
        Rule("CRLF", Sequence(Reference("CR"), Reference("LF"))),
        Rule("CTL", Alternation(Range(0x00, 0x1F), Byte(0x7F))),
        Rule("DIGIT", Range(0x30, 0x39)),
        Rule("DQUOTE", Byte(0x22)),
        Rule("HEXDIG", Alternation(Reference("DIGIT"), Literal("A"), Literal("B"), Literal("C"), Literal("D"), Literal("E"), Literal("F"))),
        Rule("HTAB", Byte(0x09)),
        Rule("LF", Byte(0x0A)),
        Rule("LWSP", Repetition(Alternation(Reference("WSP"), Sequence(Reference("CRLF"), Reference("WSP"))))),
        Rule("OCTET", Range(0x00, 0xFF)),
        Rule("SP", Byte(0x20)),
        Rule("VCHAR", Range(0x21, 0x7E)),
        Rule("WSP", Alternation(Reference("SP"), Reference("HTAB")))
    ];

    private static BnfRule Rule(string name, BnfExpression expression) => new(name, false, expression);

    private static BnfNumeric Byte(int value) => new(16, [new BigInteger(value)], null);

    private static BnfNumeric Range(int start, int end) => new(16, [new BigInteger(start)], end);

    private static BnfLiteral Literal(string value) => new(value, false);

    private static BnfReference Reference(string name) => new(name);

    private static BnfAlternation Alternation(params BnfExpression[] alternatives) => new(alternatives);

    private static BnfConcatenation Sequence(params BnfExpression[] elements) => new(elements);

    private static BnfRepetition Repetition(BnfExpression element) => new(BigInteger.Zero, null, element);

    /// <summary>規則リストからバイト列パーサーを初期化します。</summary>
    /// <param name="rules">定義順に並んだ ABNF 規則。定義されていない基本規則は組み込みの定義で補います。</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">通常定義が重複するか、追加定義に先行する通常定義がない場合。</exception>
    public AbnfByteParser(IEnumerable<BnfRule> rules)
        : base(rules, isEbnf: false, coreRules: CoreRules)
    {
    }
}
