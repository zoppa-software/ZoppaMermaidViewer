namespace Toml;

/// <summary>検索結果をノードとして参照し、一致した全件を検索順に列挙できます。</summary>
public interface ITomlNodeList : ITomlNode, IReadOnlyList<TomlNode>
{
    /// <summary>各ノードの値を検索順に並べた配列です。一致しなければ空配列を返します。</summary>
    new object[] Value { get; }
}
