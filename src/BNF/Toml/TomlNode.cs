namespace Toml;

public abstract class TomlNode : ITomlNode
{
    internal TomlNode() { }

    /// <summary>スカラーの値、配列の <see cref="TomlArray.Items"/>、またはテーブルの <see cref="TomlTable.Values"/> を取得します。</summary>
    public abstract object Value { get; }

    /// <summary>親テーブル内のキー。ルートと配列要素にはキーがありません。</summary>
    public string? Key { get; internal set; }

    /// <summary>このノード自身を除く子孫を検索します。</summary>
    public ITomlNodeList this[string query] => FindByKey(query);

    /// <summary>このノードを起点に <see cref="TomlDocument.FindByKey"/> と同じ式で子孫を検索します。</summary>
    public ITomlNodeList FindByKey(string query)
        => TomlDocument.Search(new[] { this }, query);
}
