namespace Toml;

/// <summary>単一ノードと検索結果に共通する値の取得と子孫の検索を提供します。</summary>
public interface ITomlNode : ITomlSearch
{
    /// <summary>親テーブル内のキー。キーを持たないノードと検索結果の一覧では null です。</summary>
    string? Key { get; }

    /// <summary>単一ノードの値、または検索結果の全ノードの値を並べた配列を取得します。</summary>
    object Value { get; }
}
