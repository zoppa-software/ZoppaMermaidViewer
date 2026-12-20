using System.Collections;

namespace Toml;

public sealed class TomlArray : TomlNode, IReadOnlyList<TomlNode>
{
    internal readonly List<TomlNode> Elements = new();

    internal TomlArray(bool isTableArray)
    {
        IsTableArray = isTableArray;
        Items = Elements.AsReadOnly();
    }

    public bool IsTableArray { get; }
    public IReadOnlyList<TomlNode> Items { get; }
    public override object Value => Items;
    public int Count => Items.Count;
    public TomlNode this[int index] => Items[index];

    public IEnumerator<TomlNode> GetEnumerator() => Items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
