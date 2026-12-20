using System.Collections.ObjectModel;

namespace Toml;

public sealed class TomlTable : TomlNode
{
    internal enum Definition { Implicit, Dotted, Header, Inline }
    internal Definition Origin;
    internal readonly Dictionary<string, TomlNode> Entries = new(StringComparer.Ordinal);

    internal TomlTable(Definition origin)
    {
        Origin = origin;
        Values = new ReadOnlyDictionary<string, TomlNode>(Entries);
    }

    public IReadOnlyDictionary<string, TomlNode> Values { get; }
    public override object Value => Values;

    public bool IsInline => Origin == Definition.Inline;

    internal void Add(string key, TomlNode node)
    {
        Entries.Add(key, node);
        node.Key = key;
    }
}
