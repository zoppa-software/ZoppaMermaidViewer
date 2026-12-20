namespace Bnf;

/// <summary>丸括弧で囲まれたグループを表します。</summary>
/// <param name="Expression">グループ内の式。</param>
public sealed record BnfGroup(BnfExpression Expression) : BnfExpression;
