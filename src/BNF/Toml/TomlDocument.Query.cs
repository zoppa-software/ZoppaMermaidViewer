using Bnf;

namespace Toml;

public sealed partial class TomlDocument
{
    // TOML の裸キーに加え、日本語などの非 ASCII 文字も直接指定できる。
    private static readonly TreeQuery KeyQuery = new(StringComparison.Ordinal, """
        name-start =/ DIGIT / "-" / "_" / %x80-FF
        name =/ %x27 *( %x09 / %x20-26 / %x28-7E / %x80-FF ) %x27
        name =/ %x22 *( %x09 / %x20-21 / %x23-5B / %x5D-7E / %x80-FF / escaped ) %x22
        escaped = %x5C ( %x22 / %x5C / %x62 / %x66 / %x6E / %x72 / %x74 / %x75 4hex / %x55 8hex )
        hex = DIGIT / %x41-46 / %x61-66
        """, Decode, preserveUnicodeSpaces: true);

    /// <summary>文書全体で一致したノードを検索順に返します。</summary>
    public ITomlNodeList this[string query] => FindByKey(query);

    /// <summary>大文字と小文字を区別し、キーが一致するノードを深さ優先で返します。</summary>
    /// <remarks>
    /// 先頭の &gt; はルート直下、途中の &gt; は直下のキーを指定します。配列は要素順に透過します。
    /// ^ は前方、$ は後方、* は部分一致です。記号を含むキーは引用符で囲みます。
    /// 各段の :開始..終了 は一致した全件に対する 0 始まりの範囲で、終了位置を含みません。
    /// 空の式はキーを持つ全ノードを返します。例「&gt;products&gt;name:0..2」。
    /// </remarks>
    /// <exception cref="FormatException">検索式または範囲が不正です。</exception>
    public ITomlNodeList FindByKey(string query)
        => _root.FindByKey(query);

    /// <summary>検索式の全段の構文、キー、範囲を検証します。空文字列は有効です。</summary>
    public static bool IsValidQuery(string? query)
    {
        if (query is null) return false;
        try
        {
            ValidateEncoding(query);
            KeyQuery.Validate(query);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void ValidateEncoding(string query)
    {
        if (query is null) throw new ArgumentNullException(nameof(query));
        try
        {
            TomlParser.StrictUtf8.GetByteCount(query);
        }
        catch (System.Text.EncoderFallbackException ex)
        {
            throw new FormatException(BnfMessages.Get("InvalidQuerySyntax"), ex);
        }
    }

    internal static TomlNodeList Search(IReadOnlyList<TomlNode> roots, string query)
    {
        ValidateEncoding(query);
        var matches = KeyQuery.Find<TomlNode>(query, roots.Count == 0,
            direct => EnumerateRoots(roots, direct),
            node => Enumerate(node, true), node => node.Key!);
        return new TomlNodeList(matches);
    }

    private static IEnumerable<TomlNode> EnumerateRoots(IReadOnlyList<TomlNode> roots, bool direct)
    {
        if (roots.Count == 1) return Enumerate(roots[0], direct);

        // 親と子の両方が起点の場合、範囲指定の前に同じノードの重複を除く。
        return roots.SelectMany(root => Enumerate(root, direct)).Distinct();
    }

    private static IEnumerable<TomlNode> Enumerate(TomlNode root, bool direct)
    {
        var pending = new Stack<TomlNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node != root && node.Key != null)
            {
                yield return node;
                if (direct)
                {
                    continue;
                }
            }
            if (node is TomlTable table)
            {
                foreach (var child in table.Values.Values.Reverse())
                {
                    pending.Push(child);
                }
            }
            else if (node is TomlArray array)
            {
                for (int i = array.Items.Count - 1; i >= 0; i--)
                {
                    pending.Push(array[i]);
                }
            }
        }
    }
}
