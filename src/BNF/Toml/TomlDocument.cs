using Bnf;

namespace Toml;

public sealed partial class TomlDocument : ITomlSearch
{
    internal TomlDocument() { }

    private readonly TomlTable _root = new(TomlTable.Definition.Header);

    /// <summary>文書直下のキーとノードを取得します。</summary>
    public IReadOnlyDictionary<string, TomlNode> Values => _root.Values;

    /// <summary>解析済みの toml 規則の一致結果から文書を構築します。</summary>
    public static TomlDocument FromMatch(BnfByteMatch match)
    {
        if (match is null) throw new ArgumentNullException(nameof(match));
        if (match.RuleName != "toml" || match.Children is null
            || (match.Length > 0 && match.Children.Count == 0)
            || match.Children.Any(child => child.RuleName is not ("expression" or "newline")))
        {
            throw new ArgumentException(BnfMessages.Get("ExpectedTomlMatch"), nameof(match));
        }

        var document = new TomlDocument();
        document.Append(match, document._root, 0);
        return document;
    }

    internal TomlTable Append(BnfByteMatch match, TomlTable? current, long offset)
    {
        current ??= _root;
        foreach (var expression in match.Children.Where(c => c.RuleName == "expression"))
        {
            foreach (var item in expression.Children)
            {
                if (item.RuleName == "keyval")
                {
                    Assign(current, item, offset);
                }
                else if (item.RuleName == "table")
                {
                    current = OpenTable(_root, item.Children.Single(), offset);
                }
            }
        }
        return current;
    }
}
