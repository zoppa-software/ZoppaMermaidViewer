using System.Collections;

namespace Toml;

/// <summary>検索順にノードを保持し、各ノードの子孫を検索できる読み取り専用の一覧です。</summary>
public sealed class TomlNodeList : ITomlNodeList
{
    private readonly IReadOnlyList<TomlNode> _items;

    internal TomlNodeList(List<TomlNode> matches) => _items = matches;

    public int Count => _items.Count;

    public TomlNode this[int index] => _items[index];

    /// <summary>一覧のキーは件数にかかわらず常に null です。</summary>
    public string? Key => null;

    /// <inheritdoc cref="ITomlNodeList.Value"/>
    public object[] Value => this.GetValues<object>();

    object ITomlNode.Value => Value;

    public ITomlNodeList this[string query] => FindByKey(query);

    /// <summary>各ノードの子孫を順に検索し、範囲指定を全体に適用します。</summary>
    public ITomlNodeList FindByKey(string query) => TomlDocument.Search(_items, query);

    public IEnumerator<TomlNode> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
