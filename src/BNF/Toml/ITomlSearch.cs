namespace Toml;

/// <summary>文書、ノード、検索結果を起点に子孫のキーを検索します。</summary>
public interface ITomlSearch
{
    /// <summary>FindByKey と同じ検索結果を返します。</summary>
    ITomlNodeList this[string query] { get; }

    /// <summary>一致した全件を検索順に返します。該当しない場合は空の一覧です。</summary>
    /// <exception cref="ArgumentNullException">検索式が null です。</exception>
    /// <exception cref="FormatException">検索式または評価した範囲が不正です。</exception>
    ITomlNodeList FindByKey(string query);
}
