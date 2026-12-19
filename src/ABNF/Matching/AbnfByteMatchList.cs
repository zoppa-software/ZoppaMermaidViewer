using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace Abnf;

/// <summary>
/// ABNF 規則の一致結果を保持し、規則名で検索できる読み取り専用リストです。
/// </summary>
/// <remarks>規則名では大文字と小文字を区別せず、検索式による階層検索、前方一致、後方一致、部分一致、範囲指定を利用できます。</remarks>
public sealed class AbnfByteMatchList : IReadOnlyList<AbnfByteMatch>
{
    /// <summary>
    /// 検索式の構文を検証するための ABNF 文法です。
    /// </summary>
    /// <remarks>
    /// 規則名は ASCII 英字で始まり、以降は ASCII 英数字とハイフンを使用できます。
    /// 各段の末尾で空白を消費し、繰り返し部分では必ず区切り記号と次の段を読み取ります。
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

    /// <summary>この一覧に含まれるバイト一致結果です。</summary>
    private readonly IReadOnlyList<AbnfByteMatch> _items;

    /// <summary>一致結果がない場合に共有する空の一覧を取得します。</summary>
    public static AbnfByteMatchList Empty { get; } = new();

    /// <summary>この一覧の要素数を取得します。各要素の子孫は数えません。</summary>
    public int Count => _items.Count;

    /// <summary>指定した位置の一致結果を取得します。</summary>
    /// <param name="index">0 から始まる要素の位置。</param>
    public AbnfByteMatch this[int index] => _items[index];

    /// <summary>この一覧を起点に規則名で検索します。</summary>
    /// <param name="ruleName"><see cref="FindByRuleName"/> に渡す検索式。</param>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="FormatException">検索式の構文または評価した範囲が不正な場合。</exception>
    public AbnfByteMatchList this[string ruleName] => FindByRuleName(this, ruleName);

    /// <summary>空の一覧を作成します。</summary>
    public AbnfByteMatchList()
    {
        _items = Array.Empty<AbnfByteMatch>();
    }

    /// <summary>指定された要素を列挙順にコピーして一覧を作成します。</summary>
    /// <param name="children">一覧に格納する一致結果。</param>
    /// <exception cref="ArgumentNullException"><paramref name="children"/> が <see langword="null"/> の場合。</exception>
    public AbnfByteMatchList(IEnumerable<AbnfByteMatch> children)
    {
        _items = new List<AbnfByteMatch>(children);
    }

    /// <summary>指定された一覧をコピーせずに保持します。</summary>
    /// <param name="items">以後、呼び出し元で変更しない一覧。</param>
    private AbnfByteMatchList(IReadOnlyList<AbnfByteMatch> items)
    {
        _items = items;
    }

    /// <summary>この一覧に含まれるバイト一致結果を列挙します。</summary>
    public IEnumerator<AbnfByteMatch> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    /// <summary>この一覧に含まれるバイト一致結果を列挙します。</summary>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>規則名の大文字と小文字を区別せずに、一致結果を検索します。</summary>
    /// <param name="source">検索の起点となる一覧。</param>
    /// <param name="query">規則名や範囲を指定する検索式。前後の空白は無視します。</param>
    /// <returns>条件に一致した要素を探索順に並べた一覧。該当する要素がない場合は空の一覧。</returns>
    /// <remarks>
    /// <para>空の検索式では、一覧の各要素とその子孫を、親から子の順に深さ優先で返します。</para>
    /// <para>検索式を <c>&gt;</c> で段に分けます。先頭に <c>&gt;</c> を付けると、最初の段は一覧の要素だけを対象にします。
    /// 省略すると各要素の子孫も対象にします。次の段では、前の段で選んだ各要素の直下の子を検索します。</para>
    /// <para>規則名だけなら完全一致です。先頭に <c>^</c> を付けると前方一致、<c>$</c> で後方一致、<c>*</c> で部分一致になります。</para>
    /// <para>各段の末尾の <c>:開始位置..終了位置</c> は、その段で規則名が一致した要素全体に適用します。
    /// 位置は 0 から数え、終了位置は含みません。開始位置を省略すると先頭から、終了位置を省略すると末尾まで選びます。</para>
    /// </remarks>
    /// <example>
    /// <para><c>&gt;^item:1..3</c> は、一覧の要素のうち規則名が item で始まるものを 2 件目から 3 件目まで選びます。</para>
    /// <para><c>item:0..1&gt;subitem</c> は、最初に見つかった item の直下にある subitem をすべて選びます。</para>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> または <paramref name="query"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="FormatException">検索式が文法に一致しない場合、評価した段の位置が <see cref="int.MaxValue"/> を超える場合、または開始位置が終了位置を超える場合。</exception>
    public static AbnfByteMatchList FindByRuleName(AbnfByteMatchList source, string query)
    {
        // 検索の起点と検索式が null でないことを確認します。
        if (source is null) {
            throw new ArgumentNullException(nameof(source));
        }
        if (query is null) {
            throw new ArgumentNullException(nameof(query));
        }

        // 前後の空白を取り除き、検索対象が空でも検索式全体の構文を検証します。
        var text = query.Trim();
        ValidateQuery(text);

        // 検索の起点が空なら、各段を評価せずに空の一覧を返します。
        if (source.Count == 0) {
            return Empty;
        }

        // 検索式が空なら、一覧の各要素とその子孫をすべて返します。
        if (text.Length == 0) { 
            return ToResult(EnumerateMatches(source, directOnly: false));
        }

        // 先頭の '>' を検索対象の指定として取り出し、残りの '>' で段を分けます。
        var firstDirect = text[0] == '>';
        var parts = (firstDirect ? text.Substring(1) : text).Split('>');

        List<AbnfByteMatch>? selected = null;
        for (var i = 0; i < parts.Length; i++) {
            // 現在の段から一致方法、規則名、範囲を読み取ります。
            var step = ParseStep(parts[i]);

            // 終了位置は範囲に含まれないため、開始位置と同じなら候補を列挙せずに検索を終了します。
            if (step.Start == step.End)
            {
                return Empty;
            }

            // 子孫まで探索するのは、先頭に '>' がない最初の段だけです。
            var directOnly = i > 0 || firstDirect;

            // 最初の段は source を起点とし、以降は前の段で選んだ各要素の直下の子を順に集めます。
            IEnumerable<AbnfByteMatch> candidates = i == 0
                ? EnumerateMatches(source, directOnly)
                : selected!.SelectMany(match => match.Children);

            // 規則名と範囲で絞り込み、候補がなくなった時点で検索を終了します。
            selected = SelectStep(candidates, step);
            if (selected.Count == 0) {
                return Empty;
            }
        }

        // 最後の段で選んだ要素を探索順に返します。
        return new AbnfByteMatchList(selected!);
    }

    /// <summary>配列をコピーせずに引き取ります。呼び出し元は以後、配列を変更しないでください。</summary>
    internal static AbnfByteMatchList FromOwnedArray(AbnfByteMatch[] items)
        => items.Length == 0 ? Empty : new AbnfByteMatchList(items);
    
    /// <summary>検索式全体を検索文法に照合します。</summary>
    /// <exception cref="FormatException">検索式が文法に一致しない場合。</exception>
    private static void ValidateQuery(string text)
    {
        if (QueryParser.Value.Parse("query", Encoding.UTF8.GetBytes(text)) is null) {
            throw new FormatException(ExceptionMessages.Get("InvalidQuerySyntax"));
        }
    }

    /// <summary>構文を検証済みの 1 段から、一致方法、規則名、範囲を読み取ります。</summary>
    private static Step ParseStep(string part)
    {
        // 範囲を区切る ':' を探し、一致方法の記号と規則名を取り出します。
        var colon = part.IndexOf(':');
        var namePart = (colon < 0 ? part : part.Substring(0, colon)).Trim();

        // 範囲指定がなければ、先頭から末尾までを対象にします。
        var start = 0;
        var end = int.MaxValue;
        if (colon >= 0) {
            // ':' に続く範囲指定から、開始位置と終了位置を区切る '..' を探します。
            var range = part.Substring(colon + 1);
            var dots = range.IndexOf("..", StringComparison.Ordinal);

            // 省略された位置を既定値で補い、開始位置が終了位置を超えていないか確認します。
            start = ParseBound(range.Substring(0, dots), 0);
            end = ParseBound(range.Substring(dots + 2), int.MaxValue);
            if (start > end) {
                throw new FormatException(ExceptionMessages.Get("QueryStartExceedsEnd"));
            }
        }

        // モードと規則名を解析します。モードは ^ が前方一致、$ が後方一致、* が部分一致、指定なしは完全一致です。
        var mode = namePart.Length > 0 && namePart[0] is '^' or '$' or '*' ? namePart[0] : '\0';
        var name = mode == '\0' ? namePart : namePart.Substring(1);
        return new Step(mode, name, start, end);
    }

    /// <summary>範囲の開始位置または終了位置を整数に変換します。</summary>
    /// <param name="text">位置を表す文字列。</param>
    /// <param name="fallback">位置が省略された場合の既定値。</param>
    /// <returns>変換した位置。空白を除いて空の場合は <paramref name="fallback"/>。</returns>
    /// <exception cref="FormatException">指定された位置を 0 以上の <see cref="int"/> に変換できない場合。</exception>
    private static int ParseBound(string text, int fallback)
    {
        // 前後の空白を除き、位置が省略されていれば既定値を返します。
        text = text.Trim();
        if (text.Length == 0) {
            return fallback;
        }

        // 範囲の開始位置と終了位置は 0 以上の整数である必要があります。
        if (int.TryParse(text, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var value)) {
            return value;
        }
        throw new FormatException(ExceptionMessages.Get("InvalidQueryBound"));
    }

    /// <summary>指定した一覧を起点に、一致結果を深さ優先で列挙します。</summary>
    /// <param name="items">列挙を開始する一覧。</param>
    /// <param name="directOnly"><see langword="true"/> の場合は一覧の要素だけを、<see langword="false"/> の場合はその子孫も列挙します。</param>
    /// <returns>親を子より先に、兄弟を一覧の格納順に並べた一致結果の列。</returns>
    private static IEnumerable<AbnfByteMatch> EnumerateMatches(AbnfByteMatchList items, bool directOnly)
    {
        // 深い再帰規則でも呼び出しスタックを消費せず、未処理の兄弟の位置だけを保持します。
        Stack<(AbnfByteMatchList Items, int Index)>? pending = null;
        var index = 0;
        while (true) {
            while (index < items.Count) {
                // 現在の要素を返し、次の兄弟の位置に進めます。
                var match = items[index++];
                yield return match;

                // 一覧の要素だけを対象とする場合や、子がいない場合は次の兄弟に進みます。
                if (directOnly || match.Children.Count == 0) {
                    continue;
                }
                if (index < items.Count) { 
                    (pending ??= new()).Push((items, index));
                }

                // 子の一覧に切り替え、先頭から列挙します。
                items = match.Children;
                index = 0;
            }

            // 未処理の兄弟があれば直近の一覧に戻り、なければ列挙を終了します。
            if (pending is null || pending.Count == 0) {
                yield break;
            }
            (items, index) = pending.Pop();
        }
    }

    /// <summary>候補の中から段の条件に一致する規則を選び、範囲で絞り込みます。</summary>
    private static List<AbnfByteMatch> SelectStep(IEnumerable<AbnfByteMatch> candidates, Step step)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        var results = new List<AbnfByteMatch>();
        var index = 0;

        // 範囲の位置は、規則名が一致した候補だけを 0 から数えます。
        foreach (var match in candidates) {
            // 規則名が一致しない候補は、位置を進めずに読み飛ばします。
            if (!Matches(match.RuleName, step, comparison)) {
                continue;
            }
            // 開始位置に達したら、一致した候補を結果に追加します。
            if (index >= step.Start) {
                results.Add(match);
            }
            // 次の位置が終了位置と一致したら、残りの候補の列挙を打ち切ります。
            if (++index == step.End) {
                break;
            }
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

    /// <summary>一致結果を列挙順に一覧にまとめ、要素がなければ共有の空一覧を返します。</summary>
    private static AbnfByteMatchList ToResult(IEnumerable<AbnfByteMatch> matches)
    {
        var results = new List<AbnfByteMatch>(matches);
        return results.Count == 0 ? Empty : new AbnfByteMatchList(results);
    }

    /// <summary>1 段分の検索条件です。</summary>
    private readonly record struct Step(char Mode, string Name, int Start, int End);
}
