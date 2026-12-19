namespace Abnf;

public sealed partial class AbnfByteParser
{
    /// <summary>1 回の解析に使う規則の照合状態と評価待ちキューを保持します。</summary>
    private sealed partial class MatchSession
    {
        /// <summary>照合に使用する規則を規則名で引くための辞書です。</summary>
        private readonly Dictionary<string, Rule> _rules;

        /// <summary>このセッションで照合する入力全体です。</summary>
        private readonly ReadOnlyMemory<byte> _source;

        /// <summary>規則名と入力の開始位置ごとに照合状態を保持します。</summary>
        private readonly Dictionary<(string Name, int Offset), RuleState> _states = [];

        /// <summary>初回評価または再評価を待つ照合状態を保持します。</summary>
        private readonly Queue<RuleState> _pending = [];

        /// <summary>終端の照合中に、入力の先頭から一致した最大バイト数を記録するかどうかを示します。</summary>
        private bool _track;

        /// <summary>追跡中に記録した最大一致バイト数を取得します。文字列や数値列の途中までの一致も含みます。</summary>
        public int FurthestOffset { get; private set; }

        /// <summary>1 回の解析で使用する規則と入力を設定します。</summary>
        /// <param name="rules">組み込み規則を含む登録済みの規則。</param>
        /// <param name="source">照合するバイト列。</param>
        public MatchSession(Dictionary<string, Rule> rules, ReadOnlyMemory<byte> source)
        {
            _rules = rules;
            _source = source;
        }

        /// <summary>開始規則を入力の先頭から評価し、末尾まで到達する候補を探します。</summary>
        /// <param name="rule">開始規則。</param>
        /// <param name="track">解析失敗時に備え、先頭から一致した最大バイト数を記録するかどうか。</param>
        /// <returns>入力全体に一致した結果。一致しない場合は <see langword="null"/>。</returns>
        public AbnfByteMatch? Parse(Rule rule, bool track = false)
        {
            // まず照合範囲を絞って全体一致を試みます。末尾からの逆方向照合は、先頭からの一致には数えません。
            // 追跡が必要な場合は、不一致と判定できても通常の照合に進み、先頭から一致したバイト数を求めます。
            if (TryMatchExactRoot(rule, out var exactMatch) && (!track || exactMatch != null)) {
                return exactMatch;
            }

            // 入力の先頭から開始規則を照合するため、初回の評価をキューに登録します。
            _track = track;
            var root = GetState(rule, 0);
            while (_pending.Count > 0) {
                // 評価中に同じ状態を再び予約できるよう、キューから取り出した時点で登録済みの印を外します。
                var state = _pending.Dequeue();
                state.IsQueued = false;
                Evaluate(state);

                // 開始規則の部分一致では終了せず、入力末尾に届く候補が見つかるか、キューが空になるまで評価します。
                if (root.Matches.TryGetValue(_source.Length, out var match)) {
                    return match;
                }
            }

            return null;
        }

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

        /// <summary>規則の選択肢を評価し、新しい一致候補が見つかれば参照元を再評価の対象にします。</summary>
        private void Evaluate(RuleState state)
        {
            foreach (var expression in state.Rule.Alternatives) {
                foreach (var path in MatchRuleAlternative(expression, state)) {
                    RegisterMatch(state, path);
                }
            }
        }

        /// <summary>新しい終了位置を登録し、参照元が既知の一致を延ばせるように再評価を予約します。</summary>
        private void RegisterMatch(RuleState state, Path path)
        {
            // 同じ規則と開始位置に対して、終了位置ごとに最初の一致結果だけを保持します。
            var (end, children) = path;
            if (state.Matches.ContainsKey(end)) {
                return;
            }

            // 一致結果を終了位置で引けるようにし、差分照合のために追加順も記録します。
            var childMatches = children is null
                ? AbnfByteMatchList.Empty
                : AbnfByteMatchList.FromOwnedArray(children.ToArray());
            state.Matches.Add(end, new AbnfByteMatch(_source, state.Rule.Name, state.Offset, end - state.Offset, childMatches));
            state.MatchEnds.Add(end);

            // 参照元を再評価する前に、差分照合を再開する位置を記録します。
            if (state.MatchObservers is { } observers) {
                foreach (var markChanged in observers.Values) {
                    markChanged();
                }
            }

            // 新しい終了位置を参照元に知らせることで、左再帰でも既知の一致を延ばせます。
            foreach (var dependent in state.Dependents) {
                Schedule(dependent);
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
            target.Dependents.Add(caller);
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
            AbnfExpression expression, int offset, RuleState caller, Action<RuleState>? observeReference = null)
        {
            switch (expression) {
                case AbnfAlternation alternation:
                    return alternation.Alternatives.SelectMany(part => Match(part, offset, caller, observeReference));
                case AbnfConcatenation concatenation:
                    return MatchConcatenation(concatenation.Elements, offset, caller, observeReference);
                case AbnfRepetition repetition:
                    return MatchRepetition(repetition, offset, caller);
                case AbnfGroup group:
                    return Match(group.Expression, offset, caller, observeReference);
                case AbnfOption option:
                    // 省略した場合の候補を先頭に置き、その後に内側の式の一致候補を続けます。
                    return Match(option.Expression, offset, caller, observeReference).Prepend(new Path(offset, null));
                case AbnfReference reference:
                    if (!_rules.TryGetValue(reference.Name, out var rule))
                        throw new InvalidOperationException(ExceptionMessages.Format("UndefinedReferencedRule", reference.Name));

                    // 参照先に依存関係を登録し、候補が増えたときに現在の規則を再評価できるようにします。
                    var target = GetState(rule, offset);
                    target.Dependents.Add(caller);
                    observeReference?.Invoke(target);
                    // 自己参照ではここで候補数を固定し、列挙中に追加された候補は次の評価で読み取ります。
                    return ReferenceEquals(target, caller)
                        ? ReadMatches(target, target.MatchEnds.Count)
                        : target.Matches.Select(match => new Path(match.Key, new ChildSequence(match.Value)));
                case AbnfLiteral literal:
                    return MatchLiteral(literal, offset);
                case AbnfNumeric numeric:
                    return MatchNumeric(numeric, offset);
                case AbnfProse:
                    throw new NotSupportedException(ExceptionMessages.Get("UnsupportedProse"));
                default:
                    throw new NotSupportedException(ExceptionMessages.Format("UnsupportedExpression", expression.GetType().Name));
            }
        }

        /// <summary>指定した範囲の一致候補を追加順に返します。</summary>
        /// <param name="state">候補を読み取る照合状態。</param>
        /// <param name="count">読み取りを終える位置。この位置の候補は含みません。</param>
        /// <param name="start">読み取りを始める位置。先頭を 0 とします。</param>
        private static IEnumerable<Path> ReadMatches(RuleState state, int count, int start = 0)
        {
            for (var index = start; index < count; index++) {
                var end = state.MatchEnds[index];
                yield return new Path(end, new ChildSequence(state.Matches[end]));
            }
        }

        /// <summary>リテラル全体が一致した場合に、子規則を持たない一致候補を 1 件返します。</summary>
        private Path[] MatchLiteral(AbnfLiteral literal, int offset) =>
            MatchesLiteral(literal, offset) ? [new Path(offset + literal.Value.Length, null)] : [];

        /// <summary>指定位置からリテラルを比較し、設定に応じて ASCII の大小文字を区別します。</summary>
        private bool MatchesLiteral(AbnfLiteral literal, int offset)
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

        /// <summary>数値式の範囲または値の列を入力バイトと比較します。</summary>
        private Path[] MatchNumeric(AbnfNumeric numeric, int offset)
        {
            if (numeric.RangeEnd is { } end) {
                return MatchNumericRange(numeric, offset, end);
            }

            var bytes = _source.Span.Slice(offset);
            // 追跡が不要で変換済みのバイト列がある場合は、照合開始位置からまとめて比較します。
            if (!_track && numeric.Values is AbnfNumeric.ParsedValues parsed) {
                var expected = parsed.Bytes!;
                return bytes.StartsWith(expected.AsSpan())
                    ? [new Path(offset + expected.Length, null)]
                    : [];
            }

            // 単一値と数値列は、値ごとに必要なバイト数を求め、上位バイトから順に比較します。
            // 呼び出し元が渡した数値列は、照合時点の値を読み取ります。
            var position = 0;
            foreach (var value in numeric.Values) {
                var valueWidth = AbnfNumeric.GetWidth(value);
                for (var i = valueWidth - 1; i >= 0; i--, position++) {
                    if (position == bytes.Length || bytes[position] != (byte)((value >> (8 * i)) & 0xFF))
                        return [];
                    // 数値の途中で不一致になった場合に備え、1 バイト一致するたびに最遠位置を更新します。
                    TrackMatchEnd(offset + position + 1);
                }
            }

            return [new Path(offset + position, null)];
        }

        /// <summary>指定位置から読み取った整数が、上下限を含む指定範囲に入るかを調べます。</summary>
        /// <param name="numeric">範囲の下限と読み取るバイト数を決める数値式。</param>
        /// <param name="offset">入力の先頭から照合開始位置までのバイト数。</param>
        /// <param name="end">数値範囲の上限値。</param>
        /// <returns>範囲内なら一致候補 1 件。入力が短い場合や範囲外の場合は空の配列。</returns>
        private Path[] MatchNumericRange(AbnfNumeric numeric, int offset, System.Numerics.BigInteger end)
        {
            // 照合開始位置から、範囲の上限値を表すのに必要なバイト数を読み取れるか確認します。
            var bytes = _source.Span.Slice(offset);
            var width = numeric.Width;
            if (bytes.Length < width) {
                return [];
            }

            // 上位バイトから順に取り込み、ビッグエンディアンの整数を組み立てます。
            ulong actual = 0;
            for (var i = 0; i < width; i++) {
                actual = (actual << 8) | bytes[i];
            }

            // 下限と上限はどちらも一致とし、その範囲を外れた場合だけ不一致とします。
            if (actual < numeric.Values[0] || actual > end) {
                return [];
            }

            // 範囲指定では、値全体が範囲内にある場合だけ追跡位置を更新します。
            TrackMatchEnd(offset + width);
            return [new Path(offset + width, null)];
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
        private static AbnfExpression UnwrapGroup(AbnfExpression expression)
        {
            while (expression is AbnfGroup group) {
                expression = group.Expression;
            }
            return expression;
        }

        /// <summary>規則参照や反復を含まず、終端とその組み合わせだけで照合できる式か調べます。</summary>
        private static bool IsTerminalExpression(AbnfExpression expression) => expression switch {
            AbnfLiteral or AbnfNumeric => true,
            AbnfGroup group => IsTerminalExpression(group.Expression),
            AbnfOption option => IsTerminalExpression(option.Expression),
            AbnfAlternation alternation => alternation.Alternatives.All(IsTerminalExpression),
            AbnfConcatenation concatenation => concatenation.Elements.All(IsTerminalExpression),
            _ => false
        };

        /// <summary>1 つの規則を指定したバイト位置から照合するときの候補と依存関係を保持します。</summary>
        private sealed class RuleState(Rule rule, int offset)
        {
            /// <summary>この状態で評価する規則です。</summary>
            public Rule Rule { get; } = rule;
            /// <summary>入力の先頭を 0 とした照合開始位置です。</summary>
            public int Offset { get; } = offset;
            /// <summary>一致範囲の直後のバイト位置をキーに、最初に見つかった一致結果を保持します。</summary>
            public Dictionary<int, AbnfByteMatch> Matches { get; } = [];
            /// <summary>自己参照や差分照合で候補を追加順に読み取るため、終了位置を記録します。</summary>
            public List<int> MatchEnds { get; } = [];
            /// <summary>左再帰する選択肢ごとに、延長を試みた候補の件数を記録します。</summary>
            public Dictionary<AbnfConcatenation, int>? LeftRecursionCursors { get; set; }
            /// <summary>規則を参照する式ごとに、参照先から読み取った候補の件数を記録します。</summary>
            public Dictionary<AbnfExpression, int>? ReferenceCursors { get; set; }
            /// <summary>右再帰する選択肢ごとに、参照先と処理済みの候補数を記録します。</summary>
            public Dictionary<AbnfConcatenation, (RuleState Target, int MatchCount)>? RightRecursionCursors { get; set; }
            /// <summary>後続規則ごとに、各先頭候補と結合済みの後続候補の件数を保持します。</summary>
            public Dictionary<Rule, LeftRecursiveSuffixes>? LeftRecursiveSuffixes { get; set; }
            /// <summary>反復する式、開始位置、選択肢の組み合わせごとに探索結果を保持します。</summary>
            public Dictionary<(RepeatedExpression Repeated, int Offset, AbnfExpression? Alternative), ReferencedRepetition>? ReferencedRepetitions { get; set; }
            /// <summary>この状態の一致候補が増えたときに再評価する参照元の集合です。</summary>
            public HashSet<RuleState> Dependents { get; } = [];
            /// <summary>差分照合の再開位置を記録する処理を通知先ごとに保持します。</summary>
            public Dictionary<object, Action>? MatchObservers { get; set; }
            /// <summary>この状態が評価待ちキューに登録済みかどうかを示します。</summary>
            public bool IsQueued { get; set; }
        }

        /// <summary>子規則の一致結果 1 件、または 2 つの列の連結を表します。反復では既存の列を共有します。</summary>
        private sealed class ChildSequence
        {
            /// <summary>単一の子規則の一致結果を保持します。</summary>
            private readonly AbnfByteMatch? _match;

            /// <summary>左側の列を保持します。右側の列は <see cref="_right"/> に保持します。</summary>
            private readonly ChildSequence? _left;

            /// <summary>右側の列を保持します。左側の列は <see cref="_left"/> に保持します。</summary>
            private readonly ChildSequence? _right;

            /// <summary>連結した列全体に含まれる一致結果の件数を取得します。</summary>
            public int Count { get; }

            /// <summary>単一の子規則の結果を持つ列を作ります。</summary>
            public ChildSequence(AbnfByteMatch match)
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
            public AbnfByteMatch[] ToArray()
            {
                var result = new AbnfByteMatch[Count];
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
