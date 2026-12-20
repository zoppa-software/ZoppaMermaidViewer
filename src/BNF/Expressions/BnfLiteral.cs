namespace Bnf;

/// <summary>引用符で囲まれた文字列リテラルを表します。</summary>
/// <param name="Value">引用符で囲まれた部分の内容。</param>
/// <param name="IsCaseSensitive">EBNF と ABNF の %s では true、ABNF の %i または接頭辞なしでは false。</param>
public sealed record BnfLiteral(string Value, bool IsCaseSensitive) : BnfExpression;
