using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Toml;

public sealed class TomlTable : TomlNode, IReadOnlyDictionary<string, TomlNode>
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

    public int Count => Entries.Count;
    public IEnumerable<string> Keys => Entries.Keys;
    public bool ContainsKey(string key) => Entries.ContainsKey(key);

    public bool TryGetValue(string key, [NotNullWhen(true)] out TomlNode? value)
        => Entries.TryGetValue(key, out value);

    bool IReadOnlyDictionary<string, TomlNode>.TryGetValue(string key, out TomlNode value)
        => Entries.TryGetValue(key, out value);

    TomlNode IReadOnlyDictionary<string, TomlNode>.this[string key] => Values[key];
    IEnumerable<TomlNode> IReadOnlyDictionary<string, TomlNode>.Values => Entries.Values;

    public IEnumerator<KeyValuePair<string, TomlNode>> GetEnumerator() => Entries.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal void Add(string key, TomlNode node)
    {
        Entries.Add(key, node);
        node.Key = key;
    }
}
