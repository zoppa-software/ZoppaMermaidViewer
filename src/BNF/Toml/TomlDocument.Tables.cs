using Bnf;

namespace Toml;

public sealed partial class TomlDocument
{
    private static TomlParseError Conflict(BnfByteMatch key, long offset)
        => new(TomlErrorKind.DuplicateKey, BnfMessages.Format("TomlKeyConflict", key.Value, offset + key.Offset),
            key.Source, key.Offset, offset);

    private static TomlParseError? Resolve(ref TomlTable parent, BnfByteMatch key, bool header,
        long offset, out string? resolvedName)
    {
        resolvedName = null;
        TomlParseError? error;
        // key = simple-key / dotted-key。引用符内のピリオドは分割しない。
        var first = key.Children[0];
        if (first.RuleName == "simple-key")
        {
            resolvedName = DecodeToken(first, offset, out error);
            return error;
        }

        var parts = first.Children;
        for (int i = 0; i < parts.Count - 1; i++)
        {
            if (parts[i].RuleName != "simple-key")
            {
                continue;
            }
            var name = DecodeToken(parts[i], offset, out error);
            if (name is null) return error;
            if (!parent.Entries.TryGetValue(name, out var node))
            {
                node = new TomlTable(TomlTable.Definition.Implicit);
                parent.Add(name, node);
            }
            // 配列テーブルの子ヘッダーは直近の要素に属する。
            if (header && node is TomlArray { IsTableArray: true } array)
            {
                node = array[array.Items.Count - 1];
            }
            if (node is not TomlTable table || table.IsInline)
            {
                return Conflict(key, offset);
            }
            if (!header)
            {
                if (table.Origin == TomlTable.Definition.Header)
                {
                    return Conflict(key, offset);
                }
                table.Origin = TomlTable.Definition.Dotted;
            }
            parent = table;
        }
        resolvedName = DecodeToken(parts[parts.Count - 1], offset, out error);
        return error;
    }

    private static TomlTable? OpenTable(TomlTable parent, BnfByteMatch header, long offset, out TomlParseError? error)
    {
        var key = header.Children.Single(c => c.RuleName == "key");
        error = Resolve(ref parent, key, true, offset, out var name);
        if (name is null) return null;
        parent.Entries.TryGetValue(name, out var previous);
        if (header.RuleName == "array-table")
        {
            if (previous is null)
            {
                previous = new TomlArray(true);
                parent.Add(name, previous);
            }
            if (previous is not TomlArray { IsTableArray: true } array)
            {
                error = Conflict(key, offset);
                return null;
            }
            var element = new TomlTable(TomlTable.Definition.Header);
            array.Elements.Add(element);
            return element;
        }

        if (previous is null)
        {
            var table = new TomlTable(TomlTable.Definition.Header);
            parent.Add(name, table);
            return table;
        }
        if (previous is TomlTable { Origin: TomlTable.Definition.Implicit } implicitTable)
        {
            implicitTable.Origin = TomlTable.Definition.Header;
            return implicitTable;
        }
        error = Conflict(key, offset);
        return null;
    }

    private static TomlParseError? Assign(TomlTable parent, BnfByteMatch pair, long offset)
    {
        var key = pair.Children.Single(c => c.RuleName == "key");
        var error = Resolve(ref parent, key, false, offset, out var name);
        if (name is null) return error;
        if (parent.Entries.ContainsKey(name)) return Conflict(key, offset);

        var value = ReadValue(pair.Children.Single(c => c.RuleName == "val"), offset, out error);
        if (value is null) return error;
        parent.Add(name, value);
        return null;
    }
}
