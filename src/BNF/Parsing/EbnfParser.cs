using System.Numerics;
using System.Text;
using Bnf;

namespace Ebnf;

/// <summary>EBNF の規則を読み取り、共通のバイト列照合エンジンが扱う式に変換します。</summary>
public sealed class EbnfParser
{
    private const int MaximumNesting = 256;
    private readonly string _source;
    private readonly List<(string Name, int Position)> _references = [];
    private readonly bool _extended;
    private readonly List<(int Start, int End)> _exceptions = [];
    private readonly Dictionary<string, (int Start, int End)> _dependencies = new(StringComparer.Ordinal);
    private int _position;

    private EbnfParser(string source, EbnfSyntaxMode mode)
    {
        _source = source;
        _extended = mode == EbnfSyntaxMode.Extended;
    }

    private bool AtEnd => _position == _source.Length;
    private char Current => AtEnd ? '\0' : _source[_position];

    /// <summary>EBNF 文法を定義順に解析します。規則名と文字列の大文字・小文字を区別します。</summary>
    /// <param name="source">セミコロンまたはピリオドで区切った規則定義。</param>
    /// <returns>ABNF と共有する式モデルで表した読み取り専用の規則一覧。</returns>
    /// <exception cref="EbnfParseException">構文エラー、規則の重複、未定義の参照がある場合。</exception>
    public static IReadOnlyList<BnfRule> Parse(string source) => Parse(source, EbnfSyntaxMode.Extended);

    /// <summary>指定した記法で文法を読み取り、除外側の規則参照を検証します。</summary>
    public static IReadOnlyList<BnfRule> Parse(string source, EbnfSyntaxMode mode)
    {
        if (mode is not (EbnfSyntaxMode.Extended or EbnfSyntaxMode.Iso)) {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }
        if (source is null) {
            throw new ArgumentNullException(nameof(source));
        }

        return new EbnfParser(source, mode).ReadRules();
    }

    private IReadOnlyList<BnfRule> ReadRules()
    {
        var rules = new List<BnfRule>();
        SkipTrivia();
        if (AtEnd) {
            throw Error("EmptyGrammar");
        }

        while (!AtEnd) {
            var start = _position;
            var name = ReadName();
            if (_dependencies.ContainsKey(name)) {
                throw ErrorAt(start, "DuplicateRule", name);
            }

            // 定義記号の後から規則の終端までを一つの選択式として読み取ります。
            if (!Take("=") && !(_extended && Take("::="))) {
                throw Error(_extended ? "ExpectedDefinition" : "ExpectedIsoDefinition");
            }
            // 規則の右辺で読み取った参照の範囲を、除外側の循環検査に使います。
            var firstReference = _references.Count;
            var expression = ReadAlternation(0);
            _dependencies.Add(name, (firstReference, _references.Count));
            if (!Take(";") && !Take(".")) {
                throw Error("ExpectedTerminator");
            }
            rules.Add(new BnfRule(name, false, expression));
        }

        // 後方に定義された規則も参照できるよう、名前の解決は全定義を読み終えてから行います。
        foreach (var reference in _references) {
            if (!_dependencies.ContainsKey(reference.Name)) {
                throw ErrorAt(reference.Position, "UndefinedRule", reference.Name);
            }
        }
        ValidateExceptions();
        return rules.AsReadOnly();
    }

    /// <summary>選択よりも連結を優先し、各選択肢を記述順に保持します。</summary>
    private BnfExpression ReadAlternation(int depth)
    {
        var choices = new List<BnfExpression> { ReadSequence(depth) };
        while (Take("|") || (!_extended && (Take("/") || Take("!")))) {
            choices.Add(ReadSequence(depth));
        }
        return choices.Count == 1 ? choices[0] : new BnfAlternation(choices.AsReadOnly());
    }

    /// <summary>コンマで区切った要素と、隣接して書かれた要素を連結します。</summary>
    private BnfExpression ReadSequence(int depth)
    {
        var elements = new List<BnfExpression> { ReadTerm(depth) };
        while (Take(",") || (_extended && StartsPrimary())) {
            elements.Add(ReadTerm(depth));
        }
        return elements.Count == 1 ? elements[0] : new BnfConcatenation(elements.AsReadOnly());
    }

    private bool StartsPrimary() => IsNameStart(Current) || IsDigit(Current)
        || Current is '(' or '[' or '{' or '"' or '\'' or '?';

    /// <summary>例外演算子は連結より先に評価し、左右にそれぞれ一つの因子を取ります。</summary>
    private BnfExpression ReadTerm(int depth)
    {
        var included = ReadFactor(depth);
        if (!Take("-")) {
            return included;
        }

        // 除外側で参照した規則は、前方参照が解決してから検査します。
        var start = _references.Count;
        var excluded = ReadFactor(depth);
        _exceptions.Add((start, _references.Count));
        return new EbnfExceptionExpression(included, excluded);
    }

    /// <summary>前置の回数指定と、後置の反復・省略記号を解釈します。</summary>
    private BnfExpression ReadFactor(int depth)
    {
        if (IsDigit(Current)) {
            // n * 要素 は、下限と上限がどちらも n の反復です。
            var count = BigInteger.Zero;
            while (IsDigit(Current)) {
                count = count * 10 + (Current - '0');
                _position++;
            }
            SkipTrivia();
            Expect("*");
            return new BnfRepetition(count, count, ReadPrimary(depth));
        }

        // ISO 記法では空の因子を許し、例えば {a} - は空文字列を除外します。
        if (!_extended && Current is ',' or ';' or '.' or '|' or '/' or '!' or ')' or ']' or '}' or '-') {
            return new BnfLiteral(string.Empty, true);
        }

        var element = ReadPrimary(depth);
        if (!_extended) {
            return element;
        }
        if (Take("*")) {
            return new BnfRepetition(0, null, element);
        }
        if (Take("+")) {
            return new BnfRepetition(1, null, element);
        }
        // 拡張記法では要素直後の ? を従来どおり省略と解釈します。特殊列を続けるときはコンマで区切ります。
        return Take("?") ? new BnfOption(element) : element;
    }

    /// <summary>一対の疑問符で囲まれた名前を、文法記号やコメントとして解釈せずに読み取ります。</summary>
    private EbnfSpecialSequence ReadSpecialSequence()
    {
        var start = _position++;
        var end = _source.IndexOf('?', _position);
        if (end < 0) {
            throw ErrorAt(start, "UnclosedSpecial");
        }
        var name = _source.Substring(_position, end - _position).Trim();
        if (name.Length == 0) {
            throw ErrorAt(start, "EmptySpecial");
        }
        _position = end + 1;
        SkipTrivia();
        return new EbnfSpecialSequence(name);
    }

    /// <summary>終端文字列、特殊列、規則参照、括弧で囲まれた式を読み取ります。</summary>
    private BnfExpression ReadPrimary(int depth)
    {
        if (Current == '?') {
            return ReadSpecialSequence();
        }
        if (Current is '"' or '\'') {
            return ReadLiteral();
        }
        if (IsNameStart(Current)) {
            var start = _position;
            var name = ReadName();
            _references.Add((name, start));
            return new BnfReference(name);
        }

        var opening = Current;
        if (opening is not ('(' or '[' or '{')) {
            throw Error("ExpectedElement");
        }
        if (depth >= MaximumNesting) {
            throw Error("TooDeep");
        }

        // 括弧の内側でも選択と連結の優先順位を同じにします。
        _position++;
        SkipTrivia();
        var inner = ReadAlternation(depth + 1);
        Expect(opening switch { '(' => ")", '[' => "]", _ => "}" });
        return opening switch {
            '(' => new BnfGroup(inner),
            '[' => new BnfOption(inner),
            _ => new BnfRepetition(0, null, inner)
        };
    }

    /// <summary>引用符の内側では空白やコメント記号も入力に一致させます。</summary>
    private BnfExpression ReadLiteral()
    {
        var start = _position;
        var quote = _source[_position++];
        var value = new StringBuilder();
        while (!AtEnd) {
            var ch = _source[_position++];
            if (ch != quote) {
                value.Append(ch);
                continue;
            }

            // 同じ引用符を二つ重ねた場合は、引用符一文字として取り込みます。
            if (Current == quote) {
                value.Append(quote);
                _position++;
                continue;
            }

            SkipTrivia();
            var text = value.ToString();
            if (text.All(c => c <= 0x7F)) {
                return new BnfLiteral(text, true);
            }

            // 照合エンジンの位置と幅はバイト単位なので、非 ASCII 文字を UTF-8 の数値列に変換します。
            var bytes = Encoding.UTF8.GetBytes(text).Select(b => (BigInteger)b).ToList();
            return new BnfNumeric(16, new BnfNumeric.ParsedValues(bytes, null), null);
        }
        throw ErrorAt(start, "UnclosedLiteral");
    }

    private bool IsNameStart(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' || (_extended && c == '_');
    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private string ReadName()
    {
        if (!IsNameStart(Current)) {
            throw Error("ExpectedName");
        }
        var start = _position++;
        while (IsNameStart(Current) || IsDigit(Current) || (_extended && Current == '-')) {
            _position++;
        }
        var name = _source.Substring(start, _position - start);
        SkipTrivia();
        return name;
    }

    /// <summary>除外側では、参照先を再帰なしで展開できる規則に限定します。</summary>
    private void ValidateExceptions()
    {
        var validated = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (start, end) in _exceptions) {
            for (var index = start; index < end; index++) {
                Visit(_references[index]);
            }
        }

        void Visit((string Name, int Position) reference)
        {
            if (validated.Contains(reference.Name)) {
                return;
            }
            if (!active.Add(reference.Name)) {
                throw ErrorAt(reference.Position, "RecursiveException", reference.Name);
            }
            if (active.Count > MaximumNesting) {
                throw ErrorAt(reference.Position, "TooDeep");
            }

            // 同じ規則が別の選択肢にも現れた場合は、検査済みの結果を再利用します。
            var (start, end) = _dependencies[reference.Name];
            for (var index = start; index < end; index++) {
                Visit(_references[index]);
            }
            active.Remove(reference.Name);
            validated.Add(reference.Name);
        }
    }

    private bool StartsWith(string token) =>
        _source.Length - _position >= token.Length &&
        string.CompareOrdinal(_source, _position, token, 0, token.Length) == 0;

    private bool Take(string token)
    {
        if (!StartsWith(token)) {
            return false;
        }
        _position += token.Length;
        SkipTrivia();
        return true;
    }

    private void Expect(string token)
    {
        if (!Take(token)) {
            throw ErrorAt(_position, "ExpectedToken", token);
        }
    }

    /// <summary>空白と入れ子のコメントを読み飛ばし、次の記号の先頭に進みます。</summary>
    private void SkipTrivia()
    {
        while (!AtEnd) {
            if (char.IsWhiteSpace(Current)) {
                _position++;
                continue;
            }
            if (!StartsWith("(*")) {
                return;
            }

            // コメントは再帰呼び出しを使わず、対応する閉じ記号まで深さを数えます。
            var start = _position;
            _position += 2;
            var depth = 1;
            while (depth > 0) {
                if (AtEnd) {
                    throw ErrorAt(start, "UnclosedComment");
                }
                if (StartsWith("(*")) {
                    depth++;
                    _position += 2;
                }
                else if (StartsWith("*)")) {
                    depth--;
                    _position += 2;
                }
                else {
                    _position++;
                }
            }
        }
    }

    private EbnfParseException Error(string key) => ErrorAt(_position, key);

    private EbnfParseException ErrorAt(int position, string key, params object[] arguments)
    {
        // 正常時の走査では行番号を管理せず、エラーが発生したときだけ位置を計算します。
        var line = 1;
        var column = 1;
        for (var index = 0; index < position; index++) {
            if (_source[index] is '\r' or '\n') {
                if (_source[index] == '\r' && index + 1 < position && _source[index + 1] == '\n') {
                    index++;
                }
                line++;
                column = 1;
            }
            else {
                column++;
            }
        }
        return new EbnfParseException(key, line, column, arguments);
    }
}
