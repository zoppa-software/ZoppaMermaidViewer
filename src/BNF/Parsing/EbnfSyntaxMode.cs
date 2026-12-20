namespace Ebnf;

/// <summary>EBNF の記号を解釈する方法です。</summary>
public enum EbnfSyntaxMode
{
    /// <summary>従来の拡張記法。隣接する要素の連結、後置記号、::= を許可します。</summary>
    Extended,

    /// <summary>ISO 形式の記号を使うモード。連結にコンマを要求し、後置記号を無効にします。</summary>
    Iso
}
