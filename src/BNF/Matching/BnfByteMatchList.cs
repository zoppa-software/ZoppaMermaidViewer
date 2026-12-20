using System;
using System.Collections;
using System.Collections.Generic;

namespace Bnf;

/// <summary>
/// ABNF と EBNF の一致結果を保持し、規則名で検索できる読み取り専用リストです。
/// </summary>
/// <remarks>ABNF では規則名の大文字と小文字を区別せず、EBNF では区別します。検索式による階層検索、前方一致、後方一致、部分一致、範囲指定を利用できます。</remarks>
public sealed class BnfByteMatchList : IReadOnlyList<BnfByteMatch>
{
    private static readonly TreeQuery Query = new(StringComparison.OrdinalIgnoreCase);
    private static readonly TreeQuery EbnfQuery = new(StringComparison.Ordinal, "name-start =/ %x5F");

    private static readonly BnfByteMatchList EbnfEmpty = new(Array.Empty<BnfByteMatch>(), true);
    private readonly bool _isEbnf;

    /// <summary>この一覧に含まれるバイト一致結果です。</summary></summary>
    private readonly IReadOnlyList<BnfByteMatch> _items;

    /// <summary>一致結果がない場合に共有する空の一覧を取得します。</summary>
    public static BnfByteMatchList Empty { get; } = new();

    /// <summary>この一覧の要素数を取得します。各要素の子孫は数えません。</summary>
    public int Count => _items.Count;

    /// <summary>指定した位置の一致結果を取得します。</summary>
    /// <param name="index">0 から始まる要素の位置。</param>
    public BnfByteMatch this[int index] => _items[index];

    /// <summary>この一覧を起点に規則名で検索します。</summary>
    /// <param name="ruleName"><see cref="FindByRuleName"/> に渡す検索式。</param>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="FormatException">検索式の構文または評価した範囲が不正な場合。</exception>
    public BnfByteMatchList this[string ruleName] => FindByRuleName(this, ruleName);

    /// <summary>空の一覧を作成します。</summary>
    public BnfByteMatchList()
    {
        _items = Array.Empty<BnfByteMatch>();
    }

    /// <summary>指定された要素を列挙順にコピーして一覧を作成します。</summary>
    /// <param name="children">一覧に格納する一致結果。</param>
    /// <exception cref="ArgumentNullException"><paramref name="children"/> が <see langword="null"/> の場合。</exception>
    public BnfByteMatchList(IEnumerable<BnfByteMatch> children)
    {
        _items = new List<BnfByteMatch>(children);
    }

    /// <summary>指定された一覧をコピーせずに保持します。</summary>
    /// <param name="items">以後、呼び出し元で変更しない一覧。</param>
    /// <param name="isEbnf">EBNF の規則名として検索するかどうか。</param>
    private BnfByteMatchList(IReadOnlyList<BnfByteMatch> items, bool isEbnf)
    {
        _items = items;
        _isEbnf = isEbnf;
    }

    /// <summary>この一覧に含まれるバイト一致結果を列挙します。</summary>
    public IEnumerator<BnfByteMatch> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    /// <summary>この一覧に含まれるバイト一致結果を列挙します。</summary>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>文法の規則名の比較方法に従って一致結果を検索します。</summary>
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
    public static BnfByteMatchList FindByRuleName(BnfByteMatchList source, string query)
    {
        // 検索の起点と検索式が null でないことを確認します。
        if (source is null) {
            throw new ArgumentNullException(nameof(source));
        }
        var engine = source._isEbnf ? EbnfQuery : Query;
        var result = engine.Find<BnfByteMatch>(query, source.Count == 0,
            direct => EnumerateMatches(source, direct), match => match.Children, match => match.RuleName);
        return result.Count == 0 ? EmptyFor(source._isEbnf) : new BnfByteMatchList(result, source._isEbnf);
    }

    /// <summary>空の一覧に対する検索でも文法に応じて検索式を検証します。</summary>
    internal static BnfByteMatchList EmptyFor(bool isEbnf) => isEbnf ? EbnfEmpty : Empty;

    /// <summary>配列をコピーせずに引き取ります。呼び出し元は以後、配列を変更しないでください。</summary>
    internal static BnfByteMatchList FromOwnedArray(BnfByteMatch[] items, bool isEbnf)
        => items.Length == 0 ? EmptyFor(isEbnf) : new BnfByteMatchList(items, isEbnf);

    /// <summary>指定した一覧を起点に、一致結果を深さ優先で列挙します。</summary>
    /// <param name="items">列挙を開始する一覧。</param>
    /// <param name="directOnly"><see langword="true"/> の場合は一覧の要素だけを、<see langword="false"/> の場合はその子孫も列挙します。</param>
    /// <returns>親を子より先に、兄弟を一覧の格納順に並べた一致結果の列。</returns>
    private static IEnumerable<BnfByteMatch> EnumerateMatches(BnfByteMatchList items, bool directOnly)
    {
        // 深い再帰規則でも呼び出しスタックを消費せず、未処理の兄弟の位置だけを保持します。
        Stack<(BnfByteMatchList Items, int Index)>? pending = null;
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
}
