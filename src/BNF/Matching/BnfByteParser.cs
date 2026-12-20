using System.Text;

namespace Bnf;

// このファイルでは規則の登録と公開 API を扱います。
// 照合処理は、1 回の Parse 呼び出しで使う MatchSession を責務ごとに分割しています。
// 各ファイルの部分クラスは、同じ入力、照合候補、評価待ちキューを共有します。
//   BnfByteParser.MatchSession.cs   — 基本式の照合、評価キュー、一致結果の管理
//   BnfByteParser.ExactMatching.cs   — 照合範囲を先に絞れる場合の高速化
//   BnfByteParser.Concatenation.cs   — 連結と再帰の差分照合
//   BnfByteParser.Repetition.cs      — 反復の探索と候補管理
/// <summary>解析済みの ABNF または EBNF 規則を使ってバイト列を解析します。</summary>
public abstract partial class BnfByteParser
{
    /// <summary>EBNF の規則名の比較と検索を使用するかどうかを示します。</summary>
    private readonly bool _isEbnf;

    /// <summary>通常定義と追加定義をまとめた規則を、文法ごとの規則名の比較方法に従って保持します。</summary>
    private readonly Dictionary<string, Rule> _rules;
    private readonly HashSet<string> _referencedNames;

    /// <summary>規則名の比較方法と組み込み規則の有無を文法ごとに指定します。</summary>
    private protected BnfByteParser(IEnumerable<BnfRule> rules, bool isEbnf, IReadOnlyList<BnfRule>? coreRules = null)
    {
        // rules が null の場合は、ArgumentNullException を送出します。
        if (rules is null) {
            throw new ArgumentNullException(nameof(rules));
        }

        _isEbnf = isEbnf;
        _rules = new Dictionary<string, Rule>(_isEbnf ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

        // 追加定義（=/）は、先に通常定義（=）が現れた規則にだけ選択肢を追加できます。
        foreach (var rule in rules) {
            if (rule.IsIncremental) {
                // 追加定義の場合は、同名の通常定義がすでに登録されていることを確認します。
                if (!_rules.TryGetValue(rule.Name, out var definition)) {
                    throw new ArgumentException(BnfMessages.Format("MissingBaseRule", rule.Name), nameof(rules));
                }
                definition.Alternatives.Add(rule.Expression);
            }
            else {
                // 通常定義の場合は、同名の通常定義がないことを確認します。
                if (_rules.ContainsKey(rule.Name)) {
                    throw new ArgumentException(BnfMessages.Format("DuplicateBaseRule", rule.Name), nameof(rules));
                }
                _rules.Add(rule.Name, new Rule(rule.Name, [rule.Expression]));
            }
        }

        // EBNF では文法に明示された規則だけを使用します。
        // 組み込み規則は最後に補うため、追加定義だけで組み込み規則を拡張することはできません。
        foreach (var rule in coreRules ?? Array.Empty<BnfRule>()) {
            if (!_rules.ContainsKey(rule.Name)) {
                _rules.Add(rule.Name, new Rule(rule.Name, [rule.Expression], IsCore: true));
            }
        }

        _referencedNames = new HashSet<string>(_rules.Comparer);
        CollectReferences();
        foreach (var rule in _rules.Values)
        {
            rule.CompileByteSet();
        }
    }

    // 他の式が参照しない開始規則では、入力途中の一致を外部から利用できない。
    private void CollectReferences()
    {
        var pending = new Stack<BnfExpression>(_rules.Values.SelectMany(rule => rule.Alternatives));
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case BnfReference reference:
                    _referencedNames.Add(reference.Name);
                    break;
                case BnfGroup group:
                    pending.Push(group.Expression);
                    break;
                case BnfOption option:
                    pending.Push(option.Expression);
                    break;
                case BnfRepetition repetition:
                    pending.Push(repetition.Element);
                    break;
                case Ebnf.EbnfExceptionExpression exception:
                    pending.Push(exception.Included);
                    pending.Push(exception.Excluded);
                    break;
                case BnfAlternation alternatives:
                    foreach (var part in alternatives.Alternatives)
                    {
                        pending.Push(part);
                    }
                    break;
                case BnfConcatenation sequence:
                    foreach (var part in sequence.Elements)
                    {
                        pending.Push(part);
                    }
                    break;
            }
        }
    }

    /// <summary>指定した規則で入力全体を解析します。</summary>
    /// <param name="ruleName">解析を開始する規則名。EBNF では大文字と小文字を区別し、ABNF では区別しません。</param>
    /// <param name="source">解析するバイト列。</param>
    /// <returns>開始規則を根とする一致結果。入力全体に一致する経路が複数ある場合はそのうちの 1 件、不一致の場合は <see langword="null"/>。</returns>
    /// <remarks>候補と再評価の状態は、この呼び出し専用のセッションに保持します。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">開始規則が定義されていない場合。</exception>
    /// <exception cref="InvalidOperationException">解析中に未定義の規則を参照した場合。</exception>
    /// <exception cref="NotSupportedException">解析中に自由記述など、バイト列との照合に対応していない式に到達した場合。</exception>
    public BnfByteMatch? Parse(string ruleName, ReadOnlyMemory<byte> source)
        => ParseCore(ruleName, source, false, out _);

    /// <summary>指定した規則で入力全体を解析し、先頭から何バイトまで一致したかを記録します。</summary>
    /// <param name="ruleName">解析を開始する規則名。EBNF では大文字と小文字を区別し、ABNF では区別しません。</param>
    /// <param name="source">解析するバイト列。</param>
    /// <param name="furthestOffset">
    /// 成功時は入力のバイト数。失敗時は、照合した候補のうち、入力の先頭から一致したバイト数の最大値。
    /// 文字列リテラルや数値列の途中までの一致も含みます。
    /// </param>
    /// <returns>入力全体に一致した結果のうち 1 件。一致しない場合は <see langword="null"/>。</returns>
    /// <remarks>入力末尾まで一致しても、規則が要求する後続の要素が不足していれば解析は失敗します。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">開始規則が定義されていない場合。</exception>
    /// <exception cref="InvalidOperationException">解析中に未定義の規則を参照した場合。</exception>
    /// <exception cref="NotSupportedException">解析中に自由記述など、バイト列との照合に対応していない式に到達した場合。</exception>
    public BnfByteMatch? Parse(string ruleName, ReadOnlyMemory<byte> source, out int furthestOffset)
        => ParseCore(ruleName, source, true, out furthestOffset);

    /// <summary>文字列を UTF-8 に変換して照合します。結果の位置と長さはバイト単位です。</summary>
    public BnfByteMatch? Parse(string ruleName, string source)
        => Parse(ruleName, Encoding.UTF8.GetBytes(source));

    /// <summary>文字列を UTF-8 に変換して照合し、先頭から一致した最大バイト数を返します。</summary>
    public BnfByteMatch? Parse(string ruleName, string source, out int furthestOffset)
        => Parse(ruleName, Encoding.UTF8.GetBytes(source), out furthestOffset);

    public BnfByteMatch ParseOrThrow(string ruleName, ReadOnlyMemory<byte> source)
        => BnfCommandParser.ParseOrThrow(() => this, ruleName, source);

    /// <summary>登録した文法と特殊列を使ってコマンドライン引数を照合します。</summary>
    public BnfByteMatch? ParseArguments(string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseCore(() => this, ruleName, args, false, out _);

    /// <summary>引数が一致しない場合は停止位置を含む例外を送出します。</summary>
    public BnfByteMatch ParseArgumentsOrThrow(string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseOrThrow(() => this, ruleName, args);

    /// <summary>呼び出しごとに照合セッションを作成し、入力全体を解析します。</summary>
    /// <param name="ruleName">解析を開始する規則名。</param>
    /// <param name="source">解析するバイト列。</param>
    /// <param name="track">解析失敗時に備えて、先頭から一致した最大バイト数を記録するかどうか。</param>
    /// <param name="furthestOffset">成功時は入力のバイト数。失敗時は記録した最大バイト数。記録しない場合の失敗時は 0。</param>
    /// <returns>入力全体に一致した結果のうち 1 件。一致しない場合は <see langword="null"/>。</returns>
    private BnfByteMatch? ParseCore(string ruleName, ReadOnlyMemory<byte> source, bool track, out int furthestOffset)
    {
        // ruleName が null の場合は、ArgumentNullException を送出します。
        if (ruleName is null) {
            throw new ArgumentNullException(nameof(ruleName));
        }
        // 開始規則を検索し、見つからない場合は ArgumentException を送出します。
        if (!_rules.TryGetValue(ruleName, out var rule)) {
            throw new ArgumentException(BnfMessages.Format("UndefinedStartRule", ruleName), nameof(ruleName));
        }

        // 照合セッションを作成し、指定した規則で入力を解析します。
        var session = new MatchSession(this, source);
        var match = session.Parse(rule, track);

        // 解析に成功した場合は入力のバイト数を、失敗した場合はセッションが記録した最大一致バイト数を設定します。
        furthestOffset = match is null ? session.FurthestOffset : source.Length;
        return match;
    }

    /// <summary>照合時に使う、通常定義と追加定義をまとめた規則です。</summary>
    /// <param name="Name">通常定義に記述された規則名。</param>
    /// <param name="Alternatives">定義順に並んだ式。</param>
    private sealed record Rule(string Name, List<BnfExpression> Alternatives, bool IsCore = false)
    {
        public bool[]? ByteSet { get; private set; }

        // 子規則を含まない 1 バイトの選択肢だけをまとめる。追加定義も登録後に反映する。
        public void CompileByteSet()
        {
            bool[]? set = null;
            foreach (var expression in Alternatives)
            {
                if (!AddBytes(expression, ref set))
                {
                    return;
                }
            }
            ByteSet = set;
        }

        private static bool AddBytes(BnfExpression expression, ref bool[]? set)
        {
            switch (expression)
            {
                case BnfGroup group:
                    return AddBytes(group.Expression, ref set);
                case BnfAlternation choice:
                    foreach (var part in choice.Alternatives)
                    {
                        if (!AddBytes(part, ref set))
                        {
                            return false;
                        }
                    }
                    return true;
                case BnfLiteral { Value.Length: 1 } literal when literal.Value[0] <= byte.MaxValue:
                    int c = literal.Value[0];
                    set ??= new bool[256];
                    set[c] = true;
                    if (!literal.IsCaseSensitive && (c | 32) is >= 'a' and <= 'z')
                    {
                        set[c ^ 32] = true;
                    }
                    return true;
                case BnfNumeric { Values: BnfNumeric.ParsedValues { Width: 1 } values } numeric:
                    // 公開 API から渡された変更可能な数値列は事前計算しない。
                    var upper = numeric.RangeEnd ?? values[0];
                    if (values[0] > byte.MaxValue || upper > byte.MaxValue || upper.Sign < 0)
                    {
                        return false;
                    }
                    int last = (int)upper;
                    set ??= new bool[256];
                    for (int i = (int)values[0]; i <= last; i++)
                    {
                        set[i] = true;
                    }
                    return true;
                default:
                    return false;
            }
        }
    }
}
