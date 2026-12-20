namespace Bnf;

/// <summary>文法に記述された順序で評価する選択肢を表します。</summary>
/// <param name="Alternatives">入力順に並んだ選択肢の式。</param>
public sealed record BnfAlternation(IReadOnlyList<BnfExpression> Alternatives) : BnfExpression;
