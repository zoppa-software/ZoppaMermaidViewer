using Bnf;

namespace Toml;

public sealed partial class TomlDocument
{
    private static FormatException Conflict(BnfByteMatch key, long offset)
        => new(BnfMessages.Format("TomlKeyConflict", key.Value, offset + key.Offset));

    private static (TomlTable Parent, string Name) Resolve(TomlTable parent, BnfByteMatch key, bool header, long offset)
    {
        // key = simple-key / dotted-key。引用符内のピリオドは分割しない。
        var first = key.Children[0];
        if (first.RuleName == "simple-key")
        {
            return (parent, Decode(first.Value));
        }

        var parts = first.Children;
        for (int i = 0; i < parts.Count - 1; i++)
        {
            if (parts[i].RuleName != "simple-key")
            {
                continue;
            }
            string name = Decode(parts[i].Value);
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
                throw Conflict(key, offset);
            }
            if (!header)
            {
                if (table.Origin == TomlTable.Definition.Header)
                {
                    throw Conflict(key, offset);
                }
                table.Origin = TomlTable.Definition.Dotted;
            }
            parent = table;
        }
        return (parent, Decode(parts[parts.Count - 1].Value));
    }

    private static TomlTable OpenTable(TomlTable root, BnfByteMatch header, long offset)
    {
        var key = header.Children.Single(c => c.RuleName == "key");
        var (parent, name) = Resolve(root, key, true, offset);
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
                throw Conflict(key, offset);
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
        throw Conflict(key, offset);
    }

    private static void Assign(TomlTable table, BnfByteMatch pair, long offset)
    {
        var key = pair.Children.Single(c => c.RuleName == "key");
        var (parent, name) = Resolve(table, key, false, offset);
        if (parent.Entries.ContainsKey(name))
        {
            throw Conflict(key, offset);
        }
        parent.Add(name, ReadValue(pair.Children.Single(c => c.RuleName == "val"), offset));
    }
}
