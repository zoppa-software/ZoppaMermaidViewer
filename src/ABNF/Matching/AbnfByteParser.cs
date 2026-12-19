namespace Abnf;

// このファイルでは規則の登録と公開 API を扱います。
// 照合処理は、1 回の Parse 呼び出しで使う MatchSession を責務ごとに分割しています。
// 各ファイルの部分クラスは、同じ入力、照合候補、評価待ちキューを共有します。
//   AbnfByteParser.MatchSession.cs   — 基本式の照合、評価キュー、一致結果の管理
//   AbnfByteParser.ExactMatching.cs   — 照合範囲を先に絞れる場合の高速化
//   AbnfByteParser.Concatenation.cs   — 連結と再帰の差分照合
//   AbnfByteParser.Repetition.cs      — 反復の探索と候補管理
/// <summary>解析済みの ABNF 規則を使ってバイト列を解析します。</summary>
public sealed partial class AbnfByteParser
{
    /// <summary>文法で定義されていない基本規則を補うための組み込み規則です。</summary>
    private static readonly IReadOnlyList<AbnfRule> CoreRules = AbnfParser.Parse("""
        ALPHA = %x41-5A / %x61-7A
        BIT = "0" / "1"
        CHAR = %x01-7F
        CR = %x0D
        CRLF = CR LF
        CTL = %x00-1F / %x7F
        DIGIT = %x30-39
        DQUOTE = %x22
        HEXDIG = DIGIT / "A" / "B" / "C" / "D" / "E" / "F"
        HTAB = %x09
        LF = %x0A
        LWSP = *(WSP / CRLF WSP)
        OCTET = %x00-FF
        SP = %x20
        VCHAR = %x21-7E
        WSP = SP / HTAB
        """);

    /// <summary>通常定義と追加定義をまとめた規則を、名前の大文字と小文字を区別せずに保持します。</summary>
    private readonly Dictionary<string, Rule> _rules = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>規則リストからバイト列パーサーを初期化します。</summary>
    /// <param name="rules">定義順に並んだ ABNF 規則。定義されていない基本規則は組み込みの定義で補います。</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">通常定義が重複するか、追加定義に先行する通常定義がない場合。</exception>
    public AbnfByteParser(IEnumerable<AbnfRule> rules)
    {
        // rules が null の場合は、ArgumentNullException を送出します。
        if (rules is null) { 
            throw new ArgumentNullException(nameof(rules));
        }

        // 追加定義（=/）は、先に通常定義（=）が現れた規則にだけ選択肢を追加できます。
        foreach (var rule in rules) {
            if (rule.IsIncremental) {
                // 追加定義の場合は、同名の通常定義がすでに登録されていることを確認します。
                if (!_rules.TryGetValue(rule.Name, out var definition)) {
                    throw new ArgumentException(ExceptionMessages.Format("MissingBaseRule", rule.Name), nameof(rules));
                }
                definition.Alternatives.Add(rule.Expression);
            }
            else {
                // 通常定義の場合は、同名の通常定義がないことを確認します。
                if (_rules.ContainsKey(rule.Name)) { 
                    throw new ArgumentException(ExceptionMessages.Format("DuplicateBaseRule", rule.Name), nameof(rules));
                }
                _rules.Add(rule.Name, new Rule(rule.Name, [rule.Expression]));
            }
        }

        // 組み込み規則は最後に補うため、追加定義だけで組み込み規則を拡張することはできません。
        foreach (var rule in CoreRules) {
            if (!_rules.ContainsKey(rule.Name)) { 
                _rules.Add(rule.Name, new Rule(rule.Name, [rule.Expression]));
            }
        }
    }

    /// <summary>指定した規則で入力全体を解析します。</summary>
    /// <param name="ruleName">解析を開始する規則名。大文字と小文字を区別しません。</param>
    /// <param name="source">解析するバイト列。</param>
    /// <returns>開始規則を根とする一致結果。入力全体に一致する経路が複数ある場合はそのうちの 1 件、不一致の場合は <see langword="null"/>。</returns>
    /// <remarks>候補と再評価の状態は、この呼び出し専用のセッションに保持します。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">開始規則が定義されていない場合。</exception>
    /// <exception cref="InvalidOperationException">解析中に未定義の規則を参照した場合。</exception>
    /// <exception cref="NotSupportedException">解析中に自由記述など、バイト列との照合に対応していない式に到達した場合。</exception>
    public AbnfByteMatch? Parse(string ruleName, ReadOnlyMemory<byte> source)
        => ParseCore(ruleName, source, false, out _);

    /// <summary>指定した規則で入力全体を解析し、先頭から何バイトまで一致したかを記録します。</summary>
    /// <param name="ruleName">解析を開始する規則名。大文字と小文字を区別しません。</param>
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
    public AbnfByteMatch? Parse(string ruleName, ReadOnlyMemory<byte> source, out int furthestOffset)
        => ParseCore(ruleName, source, true, out furthestOffset);

    /// <summary>呼び出しごとに照合セッションを作成し、入力全体を解析します。</summary>
    /// <param name="ruleName">解析を開始する規則名。</param>
    /// <param name="source">解析するバイト列。</param>
    /// <param name="track">解析失敗時に備えて、先頭から一致した最大バイト数を記録するかどうか。</param>
    /// <param name="furthestOffset">成功時は入力のバイト数。失敗時は記録した最大バイト数。記録しない場合の失敗時は 0。</param>
    /// <returns>入力全体に一致した結果のうち 1 件。一致しない場合は <see langword="null"/>。</returns>
    private AbnfByteMatch? ParseCore(string ruleName, ReadOnlyMemory<byte> source, bool track, out int furthestOffset)
    {
        // ruleName が null の場合は、ArgumentNullException を送出します。
        if (ruleName is null) { 
            throw new ArgumentNullException(nameof(ruleName));
        }
        // 開始規則を検索し、見つからない場合は ArgumentException を送出します。
        if (!_rules.TryGetValue(ruleName, out var rule)) {
            throw new ArgumentException(ExceptionMessages.Format("UndefinedStartRule", ruleName), nameof(ruleName));
        }

        // 照合セッションを作成し、指定した規則で入力を解析します。
        var session = new MatchSession(_rules, source);
        var match = session.Parse(rule, track);

        // 解析に成功した場合は入力のバイト数を、失敗した場合はセッションが記録した最大一致バイト数を設定します。
        furthestOffset = match is null ? session.FurthestOffset : source.Length;
        return match;
    }

    /// <summary>照合時に使う、通常定義と追加定義をまとめた規則です。</summary>
    /// <param name="Name">通常定義に記述された規則名。</param>
    /// <param name="Alternatives">定義順に並んだ式。</param>
    private sealed record Rule(string Name, List<AbnfExpression> Alternatives);
}
