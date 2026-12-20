using Abnf;
using Ebnf;

namespace Bnf;

public abstract partial class BnfByteParser
{
    /// <summary>1 回の解析に使う規則の照合状態と評価待ちキューを保持します。</summary>
    private sealed partial class MatchSession
    {
        /// <summary>照合に使用する規則を規則名で引くための辞書です。</summary>
        private readonly Dictionary<string, Rule> _rules;

        private readonly BnfByteParser _parser;

        /// <summary>このセッションで照合する入力全体です。</summary>
        private readonly ReadOnlyMemory<byte> _source;

        /// <summary>規則名と入力の開始位置ごとに照合状態を保持します。</summary>
        private readonly Dictionary<(string Name, int Offset), RuleState> _states = [];

        /// <summary>初回評価または再評価を待つ照合状態を保持します。</summary>
        private readonly Queue<RuleState> _pending = [];

        /// <summary>終端の照合中に、入力の先頭から一致した最大バイト数を記録するかどうかを示します。</summary>
        private bool _track;
        private RuleState? _fullMatchOnly;

        private BnfByteMatchList EmptyChildren => BnfByteMatchList.EmptyFor(_parser._isEbnf);

        /// <summary>追跡中に記録した最大一致バイト数を取得します。文字列や数値列の途中までの一致も含みます。</summary>
        public int FurthestOffset { get; private set; }

        /// <summary>1 回の解析で使用する規則と入力を設定します。</summary>
        /// <param name="parser">文法の規則と特殊列の照合処理を保持するパーサー。</param>
        /// <param name="source">照合するバイト列。</param>
        public MatchSession(BnfByteParser parser, ReadOnlyMemory<byte> source)
        {
            _parser = parser;
            _rules = parser._rules;
            _source = source;
        }

        /// <summary>開始規則を入力の先頭から評価し、末尾まで到達する候補を探します。</summary>
        /// <param name="rule">開始規則。</param>
        /// <param name="track">解析失敗時に備え、先頭から一致した最大バイト数を記録するかどうか。</param>
        /// <returns>入力全体に一致した結果。一致しない場合は <see langword="null"/>。</returns>
        public BnfByteMatch? Parse(Rule rule, bool track = false)
        {
            // 追跡を要求しない ABNF 基本規則は、規則状態や式評価を作らずに直接照合します。
            if (!track && rule.IsCore && MatchCoreRuleExpression(rule, 0) is { } corePaths) {
                foreach (var path in corePaths) {
                    if (path.End == _source.Length) {
                        return new BnfByteMatch(
                            _source, rule.Name, 0, path.End,
                            path.Children is null ? EmptyChildren : CreateChildren(path.Children.ToArray()));
                    }
                }

                return null;
            }

            // まず照合範囲を絞って全体一致を試みます。末尾からの逆方向照合は、先頭からの一致には数えません。
            // 追跡が必要な場合は、不一致と判定できても通常の照合に進み、先頭から一致したバイト数を求めます。
            if (TryMatchExactRoot(rule, out var exactMatch) && (!track || exactMatch != null)) {
                return exactMatch;
            }

            // 入力の先頭から開始規則を照合するため、初回の評価をキューに登録します。
            _track = track;
            var root = GetState(rule, 0);
            if (!_parser._referencedNames.Contains(rule.Name))
            {
                _fullMatchOnly = root;
            }
            while (_pending.Count > 0) {
                // 評価中に同じ状態を再び予約できるよう、キューから取り出した時点で登録済みの印を外します。
                var state = _pending.Dequeue();
                state.IsQueued = false;
                Evaluate(state);

                // 開始規則の部分一致では終了せず、入力末尾に届く候補が見つかるか、キューが空になるまで評価します。
                if (root.FindMatch(_source.Length) is { } match) {
                    return match;
                }
            }

            return null;
        }

        /// <summary>子規則の一覧に、照合時と同じ規則名の検索方法を引き継ぎます。</summary>
        private BnfByteMatchList CreateChildren(BnfByteMatch[] children)
            => BnfByteMatchList.FromOwnedArray(children, _parser._isEbnf);

        /// <summary>規則と開始位置に対応する状態を取得し、新規の場合は初回評価を予約します。</summary>
        private RuleState GetState(Rule rule, int offset)
        {
            // 同じ規則を同じ位置から照合するときは、既知の候補と評価待ちの状態を共有します。
            var key = (rule.Name, offset);
            if (_states.TryGetValue(key, out var state)) {
                return state;
            }

            // 初回は評価を予約する前に状態を登録し、再帰参照からも取得できるようにします。
            state = new RuleState(rule, offset);
            _states.Add(key, state);
            Schedule(state);
            return state;
        }

        // 1 バイトの終端規則の不一致は、後から候補が増えないので状態の登録が不要。
        private bool RejectsByte(Rule rule, int offset)
            => rule.ByteSet is { } set && (offset >= _source.Length || !set[_source.Span[offset]]);

        /// <summary>規則の選択肢を評価し、新しい一致候補が見つかれば参照元を再評価の対象にします。</summary>
        private void Evaluate(RuleState state)
        {
            if (state.Rule.ByteSet is { } set)
            {
                int offset = state.Offset;
                if (offset < _source.Length && set[_source.Span[offset]])
                {
                    int end = offset + 1;
                    TrackMatchEnd(end);
                    if (!ReferenceEquals(state, _fullMatchOnly) || end == _source.Length)
                    {
                        RegisterMatch(state, new Path(end, null));
                    }
                }
                return;
            }
            foreach (var expression in state.Rule.Alternatives) {
                foreach (var path in MatchRuleAlternative(expression, state)) {
                    if (ReferenceEquals(state, _fullMatchOnly) && path.End != _source.Length)
                    {
                        continue;
                    }
                    RegisterMatch(state, path);
                }
            }
        }

        /// <summary>新しい終了位置を登録し、参照元が既知の一致を延ばせるように再評価を予約します。</summary>
        private void RegisterMatch(RuleState state, Path path)
        {
            // 同じ規則と開始位置に対して、終了位置ごとに最初の一致結果だけを保持します。
            var (end, children) = path;
            if (state.FindMatch(end) != null) {
                return;
            }

            // 一致結果を終了位置で引けるようにし、差分照合のために追加順も記録します。
            var childMatches = children is null
                ? EmptyChildren
                : CreateChildren(children.ToArray());
            state.AddMatch(end, new BnfByteMatch(_source, state.Rule.Name, state.Offset, end - state.Offset, childMatches));

            // 参照元を再評価する前に、差分照合を再開する位置を記録します。
            if (state.MatchObservers is { } observers) {
                foreach (var markChanged in observers.Values) {
                    markChanged();
                }
            }

            // 新しい終了位置を参照元に知らせることで、左再帰でも既知の一致を延ばせます。
            if (state.FirstDependent != null)
            {
                Schedule(state.FirstDependent);
            }
            if (state.OtherDependents != null)
            {
                foreach (var dependent in state.OtherDependents)
                {
                    Schedule(dependent);
                }
            }
        }

        /// <summary>評価待ちの状態が重複しないようにキューへ追加します。</summary>
        private void Schedule(RuleState state)
        {
            if (state.IsQueued) {
                return;
            }

            state.IsQueued = true;
            _pending.Enqueue(state);
        }

        /// <summary>参照先の一致候補が増えたときの通知と、再評価する参照元を登録します。</summary>
        /// <param name="target">一致候補の追加を監視する参照先。</param>
        /// <param name="caller">候補が追加されたときに再評価する参照元。</param>
        /// <param name="observer">通知先を識別するキー。同じキーで再登録すると通知処理を更新します。</param>
        /// <param name="markChanged">差分照合を再開する位置を記録する処理。</param>
        private static void ObserveMatches(RuleState target, RuleState caller, object observer, Action markChanged)
        {
            target.AddDependent(caller);
            (target.MatchObservers ??= [])[observer] = markChanged;
        }

        /// <summary>式の種類に応じて照合し、指定位置から到達できる候補を返します。</summary>
        /// <param name="expression">照合する式。</param>
        /// <param name="offset">照合を始めるバイト位置。</param>
        /// <param name="caller">参照先の候補が増えたときに再評価する、現在の規則の状態。</param>
        /// <param name="observeReference">規則参照に到達したときに参照先の状態を受け取る処理。通知が不要なら <see langword="null"/>。</param>
        /// <returns>各候補の終了位置と、照合順に並んだ子規則の一致結果。</returns>
        /// <exception cref="InvalidOperationException">未定義の規則を参照した場合。</exception>
        /// <exception cref="NotSupportedException">自由記述など、照合に対応していない式に到達した場合。</exception>
        private IEnumerable<Path> Match(
            BnfExpression expression, int offset, RuleState caller, Action<RuleState>? observeReference = null)
        {
            switch (expression) {
                case BnfAlternation alternation:
                    return alternation.Alternatives.SelectMany(part => Match(part, offset, caller, observeReference));
                case BnfConcatenation concatenation:
                    return MatchConcatenation(concatenation.Elements, offset, caller, observeReference);
                case BnfRepetition repetition:
                    return MatchRepetition(repetition, offset, caller);
                case BnfGroup group:
                    return Match(group.Expression, offset, caller, observeReference);
                case BnfOption option:
                    // 省略した場合の候補を先頭に置き、その後に内側の式の一致候補を続けます。
                    return Match(option.Expression, offset, caller, observeReference).Prepend(new Path(offset, null));
                case BnfReference reference:
                    if (!_rules.TryGetValue(reference.Name, out var rule))
                        throw new InvalidOperationException(BnfMessages.Format("UndefinedReferencedRule", reference.Name));

                    if (RejectsByte(rule, offset))
                    {
                        return Array.Empty<Path>();
                    }

                    // 追跡を要求しない ABNF 基本規則は、文法木と照合状態を作らずに判定します。
                    if (!_track && rule.IsCore && MatchCoreRuleExpression(rule, offset) is { } corePaths) {
                        return corePaths.Select(path => new Path(path.End,
                            new ChildSequence(new BnfByteMatch(
                                _source, rule.Name, offset, path.End - offset,
                                path.Children is null ? EmptyChildren : CreateChildren(path.Children.ToArray())))));
                    }

                    // 参照先に依存関係を登録し、候補が増えたときに現在の規則を再評価できるようにします。
                    var target = GetState(rule, offset);
                    target.AddDependent(caller);
                    observeReference?.Invoke(target);
                    // 未確定の参照には列挙子を作らない。自己参照で増えた候補は次回読み取る。
                    int count = target.MatchCount;
                    return count == 0 ? Array.Empty<Path>() : ReadMatches(target, count);
                case BnfLiteral literal:
                    return MatchLiteral(literal, offset);
                case BnfNumeric numeric:
                    return MatchNumeric(numeric, offset);
                case EbnfExceptionExpression exception:
                    return MatchException(exception, offset, caller, observeReference);
                case EbnfSpecialSequence special when _parser is EbnfByteParser ebnf:
                    var width = ebnf.MatchSpecial(special.Name, _source.Slice(offset));
                    if (width < 0)
                    {
                        return [];
                    }
                    TrackMatchEnd(offset + width);
                    return [new Path(offset + width, null)];
                case AbnfProse:
                    throw new NotSupportedException(BnfMessages.Get("UnsupportedProse"));
                default:
                    throw new NotSupportedException(BnfMessages.Format("UnsupportedExpression", expression.GetType().Name));
            }
        }

        /// <summary>指定した範囲の一致候補を追加順に返します。</summary>
        /// <param name="state">候補を読み取る照合状態。</param>
        /// <param name="count">読み取りを終える位置。この位置の候補は含みません。</param>
        /// <param name="start">読み取りを始める位置。先頭を 0 とします。</param>
        private static IEnumerable<Path> ReadMatches(RuleState state, int count, int start = 0)
        {
            for (var index = start; index < count; index++) {
                var end = state.EndAt(index);
                yield return new Path(end, new ChildSequence(state.FindMatch(end)!));
            }
        }

        /// <summary>リテラル全体が一致した場合に、子規則を持たない一致候補を 1 件返します。</summary>
        private Path[] MatchLiteral(BnfLiteral literal, int offset) =>
            MatchesLiteral(literal, offset) ? [new Path(offset + literal.Value.Length, null)] : [];

        /// <summary>指定位置からリテラルを比較し、設定に応じて ASCII の大小文字を区別します。</summary>
        private bool MatchesLiteral(BnfLiteral literal, int offset)
        {
            var bytes = _source.Span.Slice(offset);

            // 追跡しない場合は、残りの入力が短ければ比較せずに不一致と判定できます。
            if (!_track && literal.Value.Length > bytes.Length) {
                return false;
            }

            for (var i = 0; i < literal.Value.Length; i++) {
                // リテラルの途中で入力が尽きた場合は、それまでの一致位置を保ったまま不一致とします。
                if (i == bytes.Length) {
                    return false;
                }

                // 大文字と小文字を区別しない場合は、入力とリテラルの両方で ASCII 大文字を小文字にそろえます。
                var actual = (char)bytes[i];
                var expected = literal.Value[i];
                if (!literal.IsCaseSensitive) {
                    actual = FoldAscii(actual);
                    expected = FoldAscii(expected);
                }

                // 文字が異なる場合は、その文字を一致バイト数に含めずに照合を終了します。
                if (actual != expected) {
                    return false;
                }

                // 追跡中は、後続の文字が一致しなくても、ここまでの一致を記録に残します。
                TrackMatchEnd(offset + i + 1);
            }

            return true;
        }

        /// <summary>大文字と小文字を区別しない照合のために、ASCII の大文字を小文字に変換します。</summary>
        private static char FoldAscii(char value) => value is >= 'A' and <= 'Z' ? (char)(value + 'a' - 'A') : value;

        /// <summary>式を追跡せずに照合できる ABNF 基本規則の候補を返します。</summary>
        /// <remarks>LWSP は入れ子の規則一致ツリーを維持するため、通常の式評価に委ねます。</remarks>
        private Path[]? MatchCoreRuleExpression(Rule rule, int offset)
        {
            if (rule.Name is not ("ALPHA" or "BIT" or "CHAR" or "CR" or "CRLF" or "CTL" or "DIGIT"
                or "DQUOTE" or "HEXDIG" or "HTAB" or "LF" or "LWSP" or "OCTET" or "SP" or "VCHAR" or "WSP")) {
                return null;
            }

            // 依存する基本規則が文法側で再定義されている場合は、その定義を迂回しません。
            if (rule.Name == "CRLF" && (!_rules["CR"].IsCore || !_rules["LF"].IsCore)
                || rule.Name == "HEXDIG" && !_rules["DIGIT"].IsCore
                || rule.Name == "WSP" && (!_rules["SP"].IsCore || !_rules["HTAB"].IsCore)) {
                return null;
            }

            var input = _source.Span.Slice(offset);
            var first = input.IsEmpty ? (byte)0 : input[0];
            var length = rule.Name switch {
                "ALPHA" when IsAlpha(first) => 1,
                "BIT" when first is (byte)'0' or (byte)'1' => 1,
                "CHAR" when first is >= 0x01 and <= 0x7F => 1,
                "CR" when first == 0x0D => 1,
                "CRLF" when input.Length >= 2 && input[0] == 0x0D && input[1] == 0x0A => 2,
                "CTL" when !input.IsEmpty && (first <= 0x1F || first == 0x7F) => 1,
                "DIGIT" when IsDigit(first) => 1,
                "DQUOTE" when first == 0x22 => 1,
                "HEXDIG" when IsHexDigit(first) => 1,
                "HTAB" when first == 0x09 => 1,
                "LF" when first == 0x0A => 1,
                "OCTET" when !input.IsEmpty => 1,
                "SP" when first == 0x20 => 1,
                "VCHAR" when first is >= 0x21 and <= 0x7E => 1,
                "WSP" when first is 0x09 or 0x20 => 1,
                "LWSP" => -1,
                _ => 0
            };

            if (length < 0)
                return null;
            if (length == 0)
                return [];

            BnfByteMatch[] children = rule.Name switch {
                "CRLF" => [CoreLeaf("CR", offset, 1), CoreLeaf("LF", offset + 1, 1)],
                "HEXDIG" when IsDigit(first) => [CoreLeaf("DIGIT", offset, 1)],
                "WSP" => [CoreLeaf(first == 0x20 ? "SP" : "HTAB", offset, 1)],
                _ => []
            };

            ChildSequence? childSequence = null;
            foreach (var child in children) {
                childSequence = ChildSequence.Concat(childSequence, new ChildSequence(child));
            }
            return [new Path(offset + length, childSequence)];
        }

        /// <summary>ABNF 基本規則の子として返す、葉の一致結果を作成します。</summary>
        private BnfByteMatch CoreLeaf(string name, int offset, int length)
            => new(_source, name, offset, length, EmptyChildren);

        private static bool IsAlpha(byte value) => value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';

        private static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';

        private static bool IsHexDigit(byte value) => IsDigit(value)
            || value is >= (byte)'A' and <= (byte)'F' or >= (byte)'a' and <= (byte)'f';

        /// <summary>数値式の範囲または値の列を入力バイトと比較します。</summary>
        private Path[] MatchNumeric(BnfNumeric numeric, int offset)
        {
            int end = MatchNumericEnd(numeric, offset);
            return end < 0 ? [] : [new Path(end, null)];
        }

        // 成否だけが必要な固定幅照合では、候補の配列を生成しない。
        private int MatchNumericEnd(BnfNumeric numeric, int offset)
        {
            if (numeric.RangeEnd is { } end) {
                return MatchNumericRange(numeric, offset, end);
            }

            var bytes = _source.Span.Slice(offset);
            if (numeric.Values is BnfNumeric.ParsedValues { Bytes: { } expected })
            {
                if (!_track)
                {
                    return bytes.StartsWith(expected.AsSpan()) ? offset + expected.Length : -1;
                }
                int matched = 0;
                int limit = Math.Min(bytes.Length, expected.Length);
                while (matched < limit && bytes[matched] == expected[matched])
                {
                    matched++;
                }
                if (matched > 0)
                {
                    TrackMatchEnd(offset + matched);
                }
                return matched == expected.Length ? offset + matched : -1;
            }

            // 単一値と数値列は、値ごとに必要なバイト数を求め、上位バイトから順に比較します。
            // 呼び出し元が渡した数値列は、照合時点の値を読み取ります。
            var position = 0;
            foreach (var value in numeric.Values) {
                var valueWidth = BnfNumeric.GetWidth(value);
                for (var i = valueWidth - 1; i >= 0; i--, position++) {
                    if (position == bytes.Length || bytes[position] != (byte)((value >> (8 * i)) & 0xFF))
                        return -1;
                    // 数値の途中で不一致になった場合に備え、1 バイト一致するたびに最遠位置を更新します。
                    TrackMatchEnd(offset + position + 1);
                }
            }

            return offset + position;
        }

        /// <summary>指定位置から読み取った整数が、上下限を含む指定範囲に入るかを調べます。</summary>
        /// <param name="numeric">範囲の下限と読み取るバイト数を決める数値式。</param>
        /// <param name="offset">入力の先頭から照合開始位置までのバイト数。</param>
        /// <param name="end">数値範囲の上限値。</param>
        /// <returns>一致した直後のバイト位置。不一致の場合は -1。</returns>
        private int MatchNumericRange(BnfNumeric numeric, int offset, System.Numerics.BigInteger end)
        {
            // 照合開始位置から、範囲の上限値を表すのに必要なバイト数を読み取れるか確認します。
            var bytes = _source.Span.Slice(offset);
            var width = numeric.Width;
            if (bytes.Length < width) {
                return -1;
            }

            // 上位バイトから順に取り込み、ビッグエンディアンの整数を組み立てます。
            ulong actual = 0;
            for (var i = 0; i < width; i++) {
                actual = (actual << 8) | bytes[i];
            }

            // 下限と上限はどちらも一致とし、その範囲を外れた場合だけ不一致とします。
            if (actual < numeric.Values[0] || actual > end) {
                return -1;
            }

            // 範囲指定では、値全体が範囲内にある場合だけ追跡位置を更新します。
            TrackMatchEnd(offset + width);
            return offset + width;
        }

        /// <summary>追跡中に限り、既知の一致位置より先まで一致した場合に記録を更新します。</summary>
        /// <param name="end">入力の先頭を 0 とした、一致範囲の直後のバイト位置。</param>
        private void TrackMatchEnd(int end)
        {
            if (_track && end > FurthestOffset) {
                FurthestOffset = end;
            }
        }

        /// <summary>外側の丸括弧を順に外し、内側の式を取得します。</summary>
        private static BnfExpression UnwrapGroup(BnfExpression expression)
        {
            while (expression is BnfGroup group) {
                expression = group.Expression;
            }
            return expression;
        }

        /// <summary>規則参照や反復を含まず、終端とその組み合わせだけで照合できる式か調べます。</summary>
        private static bool IsTerminalExpression(BnfExpression expression) => expression switch {
            BnfLiteral or BnfNumeric => true,
            BnfGroup group => IsTerminalExpression(group.Expression),
            BnfOption option => IsTerminalExpression(option.Expression),
            BnfAlternation alternation => alternation.Alternatives.All(IsTerminalExpression),
            BnfConcatenation concatenation => concatenation.Elements.All(IsTerminalExpression),
            _ => false
        };

        /// <summary>1 つの規則を指定したバイト位置から照合するときの候補と依存関係を保持します。</summary>
        private sealed class RuleState(Rule rule, int offset)
        {
            /// <summary>この状態で評価する規則です。</summary>
            public Rule Rule { get; } = rule;
            /// <summary>入力の先頭を 0 とした照合開始位置です。</summary>
            public int Offset { get; } = offset;
            // 一致が 0～1 件の規則では、辞書と順序を保持するリストを割り当てない。
            private BnfByteMatch? _first;
            private Dictionary<int, BnfByteMatch>? _others;
            private List<int>? _otherEnds;

            public int MatchCount => _first == null ? 0 : 1 + (_otherEnds?.Count ?? 0);

            public int EndAt(int index) => index == 0 ? Offset + _first!.Length : _otherEnds![index - 1];

            public BnfByteMatch? FindMatch(int end)
            {
                if (_first == null || end == Offset + _first.Length)
                {
                    return _first;
                }
                return _others != null && _others.TryGetValue(end, out var match) ? match : null;
            }

            public void AddMatch(int end, BnfByteMatch match)
            {
                if (_first == null)
                {
                    _first = match;
                    return;
                }
                (_others ??= []).Add(end, match);
                (_otherEnds ??= []).Add(end);
            }
            /// <summary>左再帰する選択肢ごとに、延長を試みた候補の件数を記録します。</summary>
            public Dictionary<BnfConcatenation, int>? LeftRecursionCursors { get; set; }
            /// <summary>規則を参照する式ごとに、参照先から読み取った候補の件数を記録します。</summary>
            public Dictionary<BnfExpression, int>? ReferenceCursors { get; set; }
            /// <summary>右再帰する選択肢ごとに、参照先と処理済みの候補数を記録します。</summary>
            public Dictionary<BnfConcatenation, (RuleState Target, int MatchCount)>? RightRecursionCursors { get; set; }
            /// <summary>後続規則ごとに、各先頭候補と結合済みの後続候補の件数を保持します。</summary>
            public Dictionary<Rule, LeftRecursiveSuffixes>? LeftRecursiveSuffixes { get; set; }
            /// <summary>反復する式、開始位置、選択肢の組み合わせごとに探索結果を保持します。</summary>
            public Dictionary<(RepeatedExpression Repeated, int Offset, BnfExpression? Alternative), ReferencedRepetition>? ReferencedRepetitions { get; set; }
            // 参照元も 1 件だけの場合は集合を作らない。通知は登録順に行う。
            public RuleState? FirstDependent { get; private set; }
            public HashSet<RuleState>? OtherDependents { get; private set; }

            public void AddDependent(RuleState caller)
            {
                FirstDependent ??= caller;
                if (!ReferenceEquals(caller, FirstDependent))
                {
                    (OtherDependents ??= []).Add(caller);
                }
            }
            /// <summary>差分照合の再開位置を記録する処理を通知先ごとに保持します。</summary>
            public Dictionary<object, Action>? MatchObservers { get; set; }
            /// <summary>この状態が評価待ちキューに登録済みかどうかを示します。</summary>
            public bool IsQueued { get; set; }
        }

        /// <summary>子規則の一致結果 1 件、または 2 つの列の連結を表します。反復では既存の列を共有します。</summary>
        private sealed class ChildSequence
        {
            /// <summary>単一の子規則の一致結果を保持します。</summary>
            private readonly BnfByteMatch? _match;

            /// <summary>左側の列を保持します。右側の列は <see cref="_right"/> に保持します。</summary>
            private readonly ChildSequence? _left;

            /// <summary>右側の列を保持します。左側の列は <see cref="_left"/> に保持します。</summary>
            private readonly ChildSequence? _right;

            /// <summary>連結した列全体に含まれる一致結果の件数を取得します。</summary>
            public int Count { get; }

            /// <summary>単一の子規則の結果を持つ列を作ります。</summary>
            public ChildSequence(BnfByteMatch match)
            {
                _match = match;
                Count = 1;
            }

            /// <summary>二つの列を、要素をコピーせずに一つの列として保持します。</summary>
            private ChildSequence(ChildSequence left, ChildSequence right)
            {
                _left = left;
                _right = right;
                Count = left.Count + right.Count;
            }

            /// <summary>空の列を省き、既存の子の列を共有したまま照合順に連結します。</summary>
            public static ChildSequence? Concat(ChildSequence? left, ChildSequence? right) =>
                left is null ? right : right is null ? left : new ChildSequence(left, right);

            /// <summary>共有している子の列を、照合順に並んだ配列に展開します。</summary>
            public BnfByteMatch[] ToArray()
            {
                if (_match is not null)
                {
                    return [_match];
                }
                if (_left!._match is { } first && _right!._match is { } second)
                {
                    return [first, second];
                }
                var result = new BnfByteMatch[Count];
                var index = result.Length;

                // 再帰呼び出しを使わずに列を展開するため、列全体をスタックに積みます。
                var pending = new Stack<ChildSequence>();
                pending.Push(this);

                // 反復では、既存の列の後ろに新しい一致結果を連結します。
                // 右側の列から処理して配列を末尾から埋めると、照合順を保ちながらスタックに残る列を減らせます。
                while (pending.Count > 0) {
                    var sequence = pending.Pop();
                    if (sequence._match is { } match) {
                        result[--index] = match;
                    }
                    else {
                        pending.Push(sequence._left!);
                        pending.Push(sequence._right!);
                    }
                }

                return result;
            }
        }

        /// <summary>式の照合で見つかった一致候補を表します。</summary>
        /// <param name="End">一致範囲の直後のバイト位置。</param>
        /// <param name="Children">照合順に並んだ子規則の一致結果。子がない場合は <see langword="null"/>。</param>
        private readonly record struct Path(int End, ChildSequence? Children);
    }
}
