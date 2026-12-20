namespace Bnf;

/// <summary>指定した順序で照合する要素の連結を表します。</summary>
/// <param name="Elements">連結する要素の式。</param>
public sealed record BnfConcatenation(IReadOnlyList<BnfExpression> Elements) : BnfExpression;
