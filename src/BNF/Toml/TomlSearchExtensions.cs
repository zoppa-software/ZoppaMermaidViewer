using System.Diagnostics.CodeAnalysis;

namespace Toml;

/// <summary>文書、ノード、検索結果から指定した型の値を 1 件取得します。</summary>
public static class TomlSearchExtensions
{
    /// <summary>一致が 1 件のときに値を取得します。</summary>
    /// <exception cref="InvalidOperationException">一致が 0 件または複数件です。</exception>
    /// <exception cref="InvalidCastException">値の型が一致しません。</exception>
    public static T Get<T>(this ITomlSearch source, string query)
        => Search(source, query).GetSingleValue<T>();

    /// <summary>一致が 1 件で型が合う場合に true を返します。検索式のエラーは呼び出し元に伝えます。</summary>
    public static bool TryGet<T>(this ITomlSearch source, string query, [NotNullWhen(true)] out T? value)
        => Search(source, query).TryGetSingleValue(out value);

    /// <summary>一致が 0 件の場合だけ既定値を返します。複数件一致や型不一致では例外を送出します。</summary>
    public static T GetOrDefault<T>(this ITomlSearch source, string query, T defaultValue)
    {
        var matches = Search(source, query);
        return matches.Count == 0 ? defaultValue : matches.GetSingleValue<T>();
    }

    private static ITomlNodeList Search(ITomlSearch source, string query)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        return source.FindByKey(query);
    }
}
