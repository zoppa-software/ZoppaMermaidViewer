using System.Diagnostics.CodeAnalysis;

namespace Toml;

/// <summary>TOML の値を型変換せずに取得します。</summary>
public static class TomlValueExtensions
{
    /// <summary>単一ノードの値を指定した型で取得します。</summary>
    public static T GetValue<T>(this TomlNode node) => ((ITomlNode)node).GetValue<T>();

    /// <summary>単一ノードの値が指定した型の場合に true を返します。</summary>
    public static bool TryGetValue<T>(this TomlNode node, [NotNullWhen(true)] out T? value)
        => ((ITomlNode)node).TryGetValue(out value);

    /// <summary>ノードの Value を指定した型で取得します。</summary>
    /// <exception cref="InvalidCastException">値を指定した型にキャストできません。</exception>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static T GetValue<T>(this ITomlNode node)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
        return (T)node.Value;
    }

    /// <summary>Value を指定した型で取得できなければ false を返し、value に既定値を設定します。</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static bool TryGetValue<T>(this ITomlNode node, [NotNullWhen(true)] out T? value)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
        if (node.Value is T typed)
        {
            value = typed;
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>検索結果が 1 件の場合に、その値を取得します。</summary>
    /// <exception cref="InvalidOperationException">検索結果が 0 件または複数件です。</exception>
    /// <exception cref="InvalidCastException">値を指定した型にキャストできません。</exception>
    public static T GetSingleValue<T>(this ITomlNodeList nodes)
    {
        if (nodes is null) throw new ArgumentNullException(nameof(nodes));
        return nodes.Single().GetValue<T>();
    }

    /// <summary>検索結果が 1 件で、その値を指定した型で取得できたときに true を返します。</summary>
    public static bool TryGetSingleValue<T>(this ITomlNodeList nodes, [NotNullWhen(true)] out T? value)
    {
        if (nodes is null) throw new ArgumentNullException(nameof(nodes));
        value = default;
        return nodes.Count == 1 && nodes[0].TryGetValue(out value);
    }

    /// <summary>値の配列を作らず、列挙時に各値を検索順に取得します。</summary>
    public static IEnumerable<T> EnumerateValues<T>(this ITomlNodeList nodes)
    {
        if (nodes is null) throw new ArgumentNullException(nameof(nodes));
        return nodes.Select(node => node.GetValue<T>());
    }

    /// <summary>検索結果の全要素の値を検索順に取得します。</summary>
    /// <exception cref="InvalidCastException">指定した型にキャストできない値が含まれます。</exception>
    public static T[] GetValues<T>(this ITomlNodeList nodes)
        => nodes.EnumerateValues<T>().ToArray();
}
