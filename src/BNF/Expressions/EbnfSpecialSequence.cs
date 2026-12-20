using Bnf;

namespace Ebnf;

/// <summary>疑問符で囲まれ、登録された照合処理を名前で参照する特殊列です。</summary>
public sealed record EbnfSpecialSequence : BnfExpression
{
    /// <summary>両端の空白を除いた特殊列の名前です。</summary>
    public string Name { get; }

    internal EbnfSpecialSequence(string name)
    {
        Name = name;
    }
}
