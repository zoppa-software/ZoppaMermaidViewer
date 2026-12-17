using System;
using System.Collections;
using System.Collections.Generic;

namespace Abnf;

public sealed class AbnfByteMatchList : IReadOnlyList<AbnfByteMatch>
{
    private readonly IReadOnlyList<AbnfByteMatch> _items;

    /// <summary>子規則の一致がない場合に共有する空の一覧です。</summary>
    public static AbnfByteMatchList Empty { get; } = new();

    private AbnfByteMatchList(IReadOnlyList<AbnfByteMatch> items)
    {
        _items = items;
    }

    /// <summary>配列をコピーせずに引き取ります。呼び出し元は以後、配列を変更しないでください。</summary>
    internal static AbnfByteMatchList FromOwnedArray(AbnfByteMatch[] items)
        => items.Length == 0 ? Empty : new AbnfByteMatchList(items);

    public AbnfByteMatchList()
    {
        _items = Array.Empty<AbnfByteMatch>();
    }

    public AbnfByteMatchList(IEnumerable<AbnfByteMatch> children)
    {
        _items = new List<AbnfByteMatch>(children);
    }

    public AbnfByteMatch this[int index] => _items[index];

    public AbnfByteMatchList this[string ruleName] => FindByRuleName(this, ruleName);

    /// <summary>規則名を大文字小文字の区別なく検索し、親から子の順に一致結果を返します。</summary>
    /// <param name="source">検索の起点となる子規則の一覧。</param>
    /// <param name="query">
    /// 先頭の &gt; は直下のみを対象とします。^ は前方一致、$ は後方一致、* は部分一致、
    /// 指定なしは完全一致です。空の規則名はすべてに一致します。
    /// 例「&gt;^item:1..3」は直下で item から始まる規則のうち、2件目と3件目を返します。
    /// 範囲は 0 始まりで終了位置を含みません。開始位置と終了位置は省略できます。
    /// </param>
    /// <exception cref="FormatException">範囲が不正、または開始位置が終了位置を超えています。</exception>
    public static AbnfByteMatchList FindByRuleName(AbnfByteMatchList source, string query)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        if (query is null)
            throw new ArgumentNullException(nameof(query));

        query = query.Trim();
        var directOnly = query.StartsWith(">", StringComparison.Ordinal);
        if (directOnly)
            query = query.Substring(1).TrimStart();

        var colon = query.IndexOf(':');
        var start = 0;
        var end = int.MaxValue;
        if (colon >= 0) {
            var range = query.Substring(colon + 1);
            var dots = range.IndexOf("..", StringComparison.Ordinal);
            if (dots < 0)
                throw new FormatException("検索範囲は開始位置..終了位置の形式で指定してください。");

            start = ParseBound(range.Substring(0, dots), 0);
            end = ParseBound(range.Substring(dots + 2), int.MaxValue);
            if (start > end)
                throw new FormatException("開始位置が終了位置を超えています。");
            query = query.Substring(0, colon).TrimEnd();
        }

        if (start == end || source.Count == 0)
            return Empty;

        var mode = query.Length == 0 ? '\0' : query[0];
        var name = mode is '^' or '$' or '*' ? query.Substring(1) : query;
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        bool Matches(string ruleName) => name.Length == 0 || (mode switch {
            '^' => ruleName.StartsWith(name, comparison),
            '$' => ruleName.EndsWith(name, comparison),
            '*' => ruleName.IndexOf(name, comparison) >= 0,
            _ => string.Equals(ruleName, name, comparison)
        });

        List<AbnfByteMatch>? results = null;
        var index = 0;
        foreach (var match in EnumerateMatches(source, directOnly)) {
            if (!Matches(match.RuleName))
                continue;
            if (index >= start)
                (results ??= []).Add(match);
            if (++index == end)
                break;
        }
        return results is null ? Empty : new AbnfByteMatchList(results);
    }

    private static int ParseBound(string text, int fallback)
    {
        text = text.Trim();
        if (text.Length == 0)
            return fallback;
        if (int.TryParse(text, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var value))
            return value;
        throw new FormatException("検索範囲の位置には 0 以上の整数を指定してください。");
    }

    private static IEnumerable<AbnfByteMatch> EnumerateMatches(AbnfByteMatchList items, bool directOnly)
    {
        // 深い再帰規則でも呼び出しスタックを消費せず、未処理の兄弟の位置だけを保持します。
        Stack<(AbnfByteMatchList Items, int Index)>? pending = null;
        var index = 0;
        while (true) {
            while (index < items.Count) {
                var match = items[index++];
                yield return match;
                if (directOnly || match.Children.Count == 0)
                    continue;
                if (index < items.Count)
                    (pending ??= new()).Push((items, index));
                items = match.Children;
                index = 0;
            }
            if (pending is null || pending.Count == 0)
                yield break;
            (items, index) = pending.Pop();
        }
    }

    public int Count => _items.Count;

    public IEnumerator<AbnfByteMatch> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
