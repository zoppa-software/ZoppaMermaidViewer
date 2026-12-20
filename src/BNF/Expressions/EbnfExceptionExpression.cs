using Bnf;

namespace Ebnf;

/// <summary>左辺の一致候補から、右辺も同じ区間に一致する候補を除きます。</summary>
public sealed record EbnfExceptionExpression : BnfExpression
{
    /// <summary>一致候補と子規則の結果を取得する式です。</summary>
    public BnfExpression Included { get; }

    /// <summary>除外する区間を決める式です。</summary>
    public BnfExpression Excluded { get; }

    internal EbnfExceptionExpression(BnfExpression included, BnfExpression excluded)
    {
        Included = included;
        Excluded = excluded;
    }
}
