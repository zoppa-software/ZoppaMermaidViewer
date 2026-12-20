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
        if (!TomlParser.IsTomlRoot(match))
        {
            throw new ArgumentException(BnfMessages.Get("ExpectedTomlMatch"), nameof(match));
        }

        var document = new TomlDocument();
        TomlTable? current = null;
        var error = document.Append(match, ref current, 0);
        if (error != null) throw error.ToException();
        return document;
    }

    internal TomlParseError? Append(BnfByteMatch match, ref TomlTable? current, long offset)
    {
        current ??= _root;
        foreach (var expression in match.Children.Where(c => c.RuleName == "expression"))
        {
            foreach (var item in expression.Children)
            {
                if (item.RuleName == "keyval")
                {
                    var error = Assign(current, item, offset);
                    if (error != null) return error;
                }
                else if (item.RuleName == "table")
                {
                    current = OpenTable(_root, item.Children.Single(), offset, out var error);
                    if (current is null) return error;
                }
            }
        }
        return null;
    }
}
