using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace Abnf;

public sealed class AbnfByteMatchList : IReadOnlyList<AbnfByteMatch>
{
    private readonly IReadOnlyList<AbnfByteMatch> _items;

    /// <summary>子規則の一致がない場合に共有する空の一覧です。</summary>
    public static AbnfByteMatchList Empty { get; } = new();

    /// <summary>
    /// 検索式の文法です。検索式は、この文法（ABNF）に一致する必要があります。
    /// 規則名は ASCII の文字だけで構成されるため、文法も ASCII の範囲で定義しています。
    /// </summary>
    /// <remarks>
    /// 段の末尾の空白を段が持つように書き、繰り返しの中に空になりうる要素を置かないことで、照合の計算量を抑えています。
    /// 規則名は RFC 5234 の rulename（英字で始まり、英字・数字・ハイフンで構成される）に限定し、
    /// 空白や記号を含む名前は受理しません。
    /// </remarks>
    private const string QueryGrammar = @"
query      = ws / ws [ direct ] seg *( direct seg )
direct     = "">"" ws
seg        = step / step range
step       = [ mode ] name ws
mode       = ""^"" / ""$"" / ""*""
name       = name-start *name-char
name-start = ALPHA
name-char  = ALPHA / DIGIT / ""-""
ALPHA      = %x41-5A / %x61-7A
DIGIT      = %x30-39
range      = "":"" bound "".."" bound
bound      = ws [ 1*DIGIT ws ]
ws         = *SP
SP         = %x20
";

    /// <summary>
    /// 検索式の文法を解析したパーサーです。初回の検索で一度だけ作成し、以後は共有します。
    /// 照合の状態は呼び出しごとのセッションに保持するため、共有しても検索結果は変わりません。
    /// </summary>
    private static readonly Lazy<AbnfByteParser> QueryParser =
        new(() => new AbnfByteParser(AbnfParser.Parse(QueryGrammar)));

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

    /// <summary>
    /// 規則名を大文字小文字の区別なく検索し、一致結果を返します。
    /// </summary>
    /// <param name="source">検索の起点となる子規則の一覧。</param>
    /// <param name="query">
    /// 検索式です。次の文法に一致する必要があります。
    /// <code>
    /// query      = ws / ws [ direct ] seg *( direct seg )
    /// direct     = ">" ws
    /// seg        = step / step range
    /// step       = [ mode ] name ws
    /// mode       = "^" / "$" / "*"
    /// range      = ":" bound ".." bound
    /// </code>
    /// 段（step）は、先頭の段は「直下（&gt;）」か「子孫すべて（指定なし）」を選び、2 段目以降は直前の段で選んだ要素の直下の子だけを対象にします。
    /// 段の範囲は、その段で絞り込んだ結果に対して適用します。範囲は 0 始まりで終了位置を含みません。開始位置と終了位置は省略できます。
    /// モードは ^ が前方一致、$ が後方一致、* が部分一致、指定なしは完全一致です。
    /// 検索式が空の場合は、すべての子孫に一致します。
    /// 例「&gt;^item:1..3」は直下で item から始まる規則のうち、2件目と3件目を返します。
    /// 例「item:0..1&gt;subitem」は子孫の item のうち最初の 1 件を選び、その直下の subitem を返します。
    /// </param>
    /// <exception cref="FormatException">検索式が文法に一致しない場合、範囲が不正な場合、または開始位置が終了位置を超えている場合。</exception>
    public static AbnfByteMatchList FindByRuleName(AbnfByteMatchList source, string query)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        if (query is null)
            throw new ArgumentNullException(nameof(query));

        var text = query.Trim();
        ValidateQuery(text);
        if (source.Count == 0)
            return Empty;

        // 空の検索式は、すべての子孫に一致する
        if (text.Length == 0)
            return ToResult(EnumerateMatches(source, directOnly: false));

        // 先頭の '>' は、最初の段が直下のみを対象とすることを表す。名前と範囲には '>' を含まないため、'>' で段に分けられる。
        var firstDirect = text[0] == '>';
        var parts = (firstDirect ? text.Substring(1) : text).Split('>');

        List<AbnfByteMatch>? selected = null;
        for (var i = 0; i < parts.Length; i++) {
            var step = ParseStep(parts[i]);
            var directOnly = i > 0 || firstDirect;

            // 最初の段は source から、2 段目以降は直前の段で選んだ要素の直下の子から候補を取る
            IEnumerable<AbnfByteMatch> candidates = i == 0
                ? EnumerateMatches(source, directOnly)
                : selected!.SelectMany(match => match.Children);

            selected = SelectStep(candidates, step);
            if (selected.Count == 0)
                return Empty;
        }

        return new AbnfByteMatchList(selected!);
    }

    /// <summary>検索式が文法に一致することを確認します。一致しない場合は FormatException を投げます。</summary>
    private static void ValidateQuery(string text)
    {
        if (QueryParser.Value.Parse("query", Encoding.UTF8.GetBytes(text)) is null)
            throw new FormatException("検索式が文法に一致しません。");
    }

    /// <summary>1 段分の検索条件です。</summary>
    private readonly record struct Step(char Mode, string Name, int Start, int End);

    /// <summary>段の文字列（モード、規則名、範囲）を解析します。文法で確認済みのため、形式の不正はここでは扱いません。</summary>
    private static Step ParseStep(string part)
    {
        var colon = part.IndexOf(':');
        var namePart = (colon < 0 ? part : part.Substring(0, colon)).Trim();
        var start = 0;
        var end = int.MaxValue;
        if (colon >= 0) {
            var range = part.Substring(colon + 1);
            var dots = range.IndexOf("..", StringComparison.Ordinal);
            start = ParseBound(range.Substring(0, dots), 0);
            end = ParseBound(range.Substring(dots + 2), int.MaxValue);
            if (start > end)
                throw new FormatException("開始位置が終了位置を超えています。");
        }

        var mode = namePart.Length > 0 && namePart[0] is '^' or '$' or '*' ? namePart[0] : '\0';
        var name = mode == '\0' ? namePart : namePart.Substring(1);
        return new Step(mode, name, start, end);
    }

    /// <summary>候補の中から段の条件に一致する規則を選び、範囲で絞り込みます。</summary>
    private static List<AbnfByteMatch> SelectStep(IEnumerable<AbnfByteMatch> candidates, Step step)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        var results = new List<AbnfByteMatch>();
        var index = 0;
        foreach (var match in candidates) {
            if (!Matches(match.RuleName, step, comparison))
                continue;
            if (index >= step.Start)
                results.Add(match);
            if (++index == step.End)
                break;
        }
        return results;
    }

    /// <summary>規則名がモードと名前の条件に一致するかを判定します。</summary>
    private static bool Matches(string ruleName, Step step, StringComparison comparison) =>
        step.Name.Length == 0 || (step.Mode switch {
            '^' => ruleName.StartsWith(step.Name, comparison),
            '$' => ruleName.EndsWith(step.Name, comparison),
            '*' => ruleName.IndexOf(step.Name, comparison) >= 0,
            _ => string.Equals(ruleName, step.Name, comparison)
        });

    private static AbnfByteMatchList ToResult(IEnumerable<AbnfByteMatch> matches)
    {
        var results = new List<AbnfByteMatch>(matches);
        return results.Count == 0 ? Empty : new AbnfByteMatchList(results);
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
