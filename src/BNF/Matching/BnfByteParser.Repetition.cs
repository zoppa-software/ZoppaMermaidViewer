using Ebnf;

namespace Bnf;

public abstract partial class BnfByteParser
{
    private sealed partial class MatchSession
    {
        /// <summary>指定された反復回数の範囲を満たす一致候補を返します。</summary>
        /// <param name="repetition">反復する要素と反復回数の下限・上限。</param>
        /// <param name="offset">反復を開始するバイト位置。</param>
        /// <param name="caller">参照先の候補が増えたときに再評価する規則の状態。</param>
        /// <returns>反復回数の条件を満たす終了位置と子規則の一致結果。</returns>
        private IEnumerable<Path> MatchRepetition(BnfRepetition repetition, int offset, RuleState caller)
        {
            // 参照先の更新を追跡できる場合は、前回の探索結果を再利用します。
            if (GetIncrementalRepetition(repetition, caller) is { } rule)
                return MatchUnboundedReferenceRepetition(rule, offset, caller, alternative: null);

            // 評価中に候補が変わらず、0 回以上で上限がなければ、到達した位置だけで重複を判定できます。
            var stable = HasStableMatchesDuringEvaluation(repetition.Element, caller.Rule);
            if (stable && repetition.Minimum.IsZero && repetition.Maximum is null)
                return MatchUnboundedRepetition(repetition.Element, offset, caller);

            // 回数の制約がある場合や候補が変化する場合は、入力を進めた回数ごとに経路を調べます。
            return MatchBoundedOrDependentRepetition(repetition, offset, caller, stable);
        }

        /// <summary>無制限の反復について、参照先の更新を追跡して既存の経路を再利用できる形か調べます。</summary>
        private RepeatedExpression? GetIncrementalRepetition(BnfRepetition repetition, RuleState caller)
        {
            // 上限があると、同じ位置に到達しても残りの反復回数が異なるため、差分照合の対象から外します。
            if (repetition.Maximum is not null)
                return null;

            var element = UnwrapGroup(repetition.Element);
            if (element is BnfReference reference && GetRepeatedRule(reference, caller) is { } rule) {
                // 下限が 0 回なら、入力を消費しない開始位置も最初の候補として返せます。
                if (repetition.Minimum.IsZero)
                    return new RepeatedExpression(rule, []);

                // 固定幅で必ず進む規則は、候補の順序と反復回数が一致します。
                if (repetition.Minimum.Sign > 0 && repetition.Minimum <= int.MaxValue
                    && rule.Alternatives.Count == 1 && GetFixedTerminal(rule.Alternatives[0]) is { Width: > 0 })
                    return new RepeatedExpression(rule, [], FirstResultIndex: (int)repetition.Minimum);

                // 幅が異なっても空一致がなければ、1 回以上の反復では開始位置の候補だけを除外できます。
                if (repetition.Minimum.IsOne && rule.Alternatives.All(ConsumesInputOnEveryTerminalAlternative))
                    return new RepeatedExpression(rule, [], FirstResultIndex: 1);

                return null;
            }

            // ここから先の複合式では、0 回から始められる反復だけを扱います。
            if (!repetition.Minimum.IsZero)
                return null;

            // 先頭だけが規則参照なら、その規則の候補を後続の終端式で延ばします。
            if (element is BnfConcatenation { Elements.Count: > 0 } concatenation
                && UnwrapGroup(concatenation.Elements[0]) is BnfReference leadingReference
                && GetRepeatedRule(leadingReference, caller) is { } leadingRule
                && concatenation.Elements.Skip(1).All(IsTerminalExpression)) {
                return new RepeatedExpression(leadingRule, concatenation.Elements);
            }

            // その他の式は、追跡可能な参照を含み、追跡できない部分がない場合に限って採用します。
            return CountTrackableReferences(element, caller) > 0 ? new RepeatedExpression(null, [], element) : null;
        }

        /// <summary>すべての終端の選択肢が、成功時に少なくとも 1 バイト消費するか確認します。</summary>
        private static bool ConsumesInputOnEveryTerminalAlternative(BnfExpression expression) =>
            UnwrapGroup(expression) is BnfAlternation alternation
                ? alternation.Alternatives.All(ConsumesInputOnEveryTerminalAlternative)
                : GetFixedTerminal(expression) is { Width: > 0 };

        /// <summary>反復式の中で、更新通知を登録できる規則参照を数えます。</summary>
        /// <returns>追跡できる参照の数です。評価中の規則への参照など、差分照合に対応しない式を含む場合は -1 です。</returns>
        private int CountTrackableReferences(BnfExpression expression, RuleState caller)
        {
            expression = UnwrapGroup(expression);
            if (expression is BnfReference reference)
                return GetRepeatedRule(reference, caller) is null ? -1 : 1;
            if (expression is BnfLiteral or BnfNumeric)
                return 0;
            if (expression is BnfOption option)
                return CountTrackableReferences(option.Expression, caller);

            // 選択と連結では、各部分に含まれる規則参照の数を合計します。
            var elements = expression switch
            {
                BnfAlternation alternation => alternation.Alternatives,
                BnfConcatenation concatenation => concatenation.Elements,
                _ => null
            };
            if (elements is null)
                return -1;

            var count = 0;
            foreach (var part in elements) {
                var references = CountTrackableReferences(part, caller);
                // 一つでも追跡できない部分があれば、式全体を差分照合の対象から外します。
                if (references < 0)
                    return -1;
                count += references;
            }
            return count;
        }

        /// <summary>反復中に参照でき、現在評価中の規則とは異なる規則を取得します。</summary>
        private Rule? GetRepeatedRule(BnfReference reference, RuleState caller) =>
            _rules.TryGetValue(reference.Name, out var rule) && !ReferenceEquals(rule, caller.Rule) ? rule : null;

        /// <summary>追跡済みの反復経路を更新し、呼び出し側に必要な一致候補を返します。</summary>
        private IEnumerable<Path> MatchUnboundedReferenceRepetition(
            RepeatedExpression repeated, int offset, RuleState caller, BnfExpression? alternative) =>
            ExpandReferencedRepetition(repeated, caller, GetReferencedRepetition(repeated, offset, caller, alternative),
                includeKnown: alternative is null);

        /// <summary>反復式、開始位置、選択肢ごとに探索状態を取得し、初回は作成します。</summary>
        private static ReferencedRepetition GetReferencedRepetition(
            RepeatedExpression repeated, int offset, RuleState caller, BnfExpression? alternative)
        {
            var repetitions = caller.ReferencedRepetitions ??= [];
            var key = (repeated, offset, alternative);
            // 初回だけ探索状態を作り、再評価では同じキーの経路と変更位置を引き継ぎます。
            if (!repetitions.TryGetValue(key, out var repetition)) {
                repetition = new ReferencedRepetition(offset);
                repetitions.Add(key, repetition);
            }

            return repetition;
        }

        /// <summary>参照先が変化した最初の位置から幅優先探索をやり直します。</summary>
        /// <param name="repeated">差分照合の対象となる反復要素。</param>
        /// <param name="caller">反復を含む規則の照合状態。</param>
        /// <param name="repetition">前回の探索で見つかった経路と再開位置。</param>
        /// <param name="includeKnown">変更位置より前に確定した候補も返すかどうか。</param>
        private IEnumerable<Path> ExpandReferencedRepetition(
            RepeatedExpression repeated, RuleState caller, ReferencedRepetition repetition, bool includeKnown)
        {
            var steps = repetition.Steps;
            var firstChanged = repetition.FirstChanged;
            // 連結の後続式が新たに一致する場合は、確定済みの反復経路も必要です。
            if (includeKnown) {
                for (var index = repeated.FirstResultIndex; index < firstChanged; index++)
                    yield return steps[index].Path;
            }

            // 変更の影響を受ける経路を取り除き、展開中に末尾へ追加された候補も順に処理します。
            RewindReferencedRepetition(repetition);
            for (var index = firstChanged; index < steps.Count; index++) {
                ExpandRepetitionStep(repeated, caller, repetition, index);
                if (index >= repeated.FirstResultIndex)
                    yield return steps[index].Path;
            }
            // すべての候補を展開したので、次の更新通知までは再開位置を末尾に置きます。
            repetition.FirstChanged = steps.Count;
        }

        /// <summary>既存の反復を変更位置から展開し直し、候補列をその場で更新します。</summary>
        private void AdvanceReferencedRepetition(
            RepeatedExpression repeated, RuleState caller, ReferencedRepetition repetition)
        {
            RewindReferencedRepetition(repetition);
            for (var index = repetition.FirstChanged; index < repetition.Steps.Count; index++)
                ExpandRepetitionStep(repeated, caller, repetition, index);
            repetition.FirstChanged = repetition.Steps.Count;
        }

        /// <summary>変更前の展開で確定していた候補を残し、それより後に発見した経路を取り除きます。</summary>
        private static void RewindReferencedRepetition(ReferencedRepetition repetition)
        {
            var steps = repetition.Steps;
            var firstChanged = repetition.FirstChanged;
            // 未処理の変更がなければ、保存した経路をそのまま使います。
            if (firstChanged == steps.Count)
                return;

            // 変更位置より前の展開から発見された候補には、まだ展開していないものも含まれます。
            var discoveredCount = firstChanged == 0 ? 1 : steps[firstChanged - 1].DiscoveredCount;
            // 最初の変化より後に発見した経路を捨て、候補の優先順を保ちます。
            for (var index = discoveredCount; index < steps.Count; index++)
                repetition.Seen.Remove(steps[index].Path.End);
            steps.RemoveRange(discoveredCount, steps.Count - discoveredCount);
        }

        /// <summary>到達済みの一つの位置から反復を一回進め、新しい終了候補と参照先の通知を記録します。</summary>
        private void ExpandRepetitionStep(RepeatedExpression repeated, RuleState caller, ReferencedRepetition repetition, int index)
        {
            var steps = repetition.Steps;
            var step = steps[index];
            var path = step.Path;
            var target = step.Target;
            IEnumerable<Path> candidates;
            if (repeated.Rule is { } rule) {
                // この位置で初めて参照先を取得したときに、候補の追加を通知する処理も登録します。
                if (target is null) {
                    target = GetState(rule, path.End);
                    var offset = path.End;
                    ObserveMatches(target, caller, repetition, () => MarkRepetitionStepChanged(repetition, index, offset));
                }

                // 現在の候補数を上限にして参照先を読み、連結の場合は 2 番目の要素から照合を続けます。
                candidates = ReadMatches(target, target.MatchCount);
                if (repeated.Elements is { Count: > 1 } elements)
                    candidates = MatchConcatenation(elements, candidates, caller, firstElement: 1);
            }
            else {
                var offset = path.End;
                // 同じ規則の状態を複数の反復位置から参照できるため、開始位置ごとに通知を登録します。
                object observer = (repetition, offset);
                Action markChanged = () => MarkRepetitionStepChanged(repetition, index, offset);
                Action<RuleState> observe = state => (state.MatchObservers ??= [])[observer] = markChanged;
                candidates = Match(repeated.Expression!, offset, caller, observe);
            }

            // 初めて到達した終了位置だけを追加し、同じ位置に戻る空一致で探索が続くのを防ぎます。
            foreach (var next in candidates) {
                if (repetition.Seen.Add(next.End)) {
                    var children = ChildSequence.Concat(path.Children, next.Children);
                    steps.Add(new RepetitionStep(new Path(next.End, children)));
                }
            }

            // 巻き戻すときに残す経路を判別できるよう、この位置の展開直後の候補数を記録します。
            steps[index] = new RepetitionStep(path, target, steps.Count);
        }

        /// <summary>現在も有効な探索位置の通知を受け、再開が必要な最初の位置を更新します。</summary>
        private static void MarkRepetitionStepChanged(ReferencedRepetition repetition, int index, int offset)
        {
            var steps = repetition.Steps;
            // 探索をやり直した結果、この位置に到達できなくなった場合は無視します。
            if (index < steps.Count && steps[index].Path.End == offset)
                repetition.FirstChanged = Math.Min(repetition.FirstChanged, index);
        }

        /// <summary>現在の規則を評価している間に、式の一致候補が変わる可能性がないかを判定します。</summary>
        private bool HasStableMatchesDuringEvaluation(BnfExpression expression, Rule caller) => expression switch
        {
            BnfLiteral or BnfNumeric or EbnfSpecialSequence => true,
            EbnfExceptionExpression exception => HasStableMatchesDuringEvaluation(exception.Included, caller),
            BnfReference reference => !_rules.TryGetValue(reference.Name, out var rule) || !ReferenceEquals(rule, caller),
            BnfGroup group => HasStableMatchesDuringEvaluation(group.Expression, caller),
            BnfOption option => HasStableMatchesDuringEvaluation(option.Expression, caller),
            BnfAlternation alternation => alternation.Alternatives.All(part => HasStableMatchesDuringEvaluation(part, caller)),
            BnfConcatenation concatenation => concatenation.Elements.All(part => HasStableMatchesDuringEvaluation(part, caller)),
            _ => false
        };

        /// <summary>反復回数に制約がない式を、同じ入力位置から再評価せずに照合します。</summary>
        private IEnumerable<Path> MatchUnboundedRepetition(
            BnfExpression element, int offset, RuleState caller)
        {
            // 少ない反復回数の候補から順に調べ、終了位置ごとに最初の経路を保持します。
            var seen = new HashSet<int> { offset };
            var pending = new Queue<Path>();
            pending.Enqueue(new Path(offset, null));
            while (pending.Count > 0) {
                var path = pending.Dequeue();
                // 現在の終了位置からもう 1 回照合し、未訪問の終了位置をキューの末尾に追加します。
                foreach (var next in Match(element, path.End, caller)) {
                    if (seen.Add(next.End))
                        pending.Enqueue(new Path(next.End, ChildSequence.Concat(path.Children, next.Children)));
                }

                yield return path;
            }
        }

        /// <summary>入力位置と空一致の可否を、入力を進めた反復回数ごとに追跡します。</summary>
        /// <param name="repetition">照合する反復式。</param>
        /// <param name="offset">反復を開始するバイト位置。</param>
        /// <param name="caller">反復を含む規則の照合状態。</param>
        /// <param name="stable">評価中に同じ入力位置で得た候補を再利用できるかどうか。</param>
        /// <param name="maximumElementWidth">1 回で消費できる最大バイト数。0 の場合は幅による絞り込みを行いません。</param>
        /// <param name="requiredEnd">到達を要求する終了位置。指定時はこの位置を超える経路を除外します。</param>
        private IEnumerable<Path> MatchBoundedOrDependentRepetition(
            BnfRepetition repetition, int offset, RuleState caller, bool stable, int maximumElementWidth = 0, int? requiredEnd = null)
        {
            // 開始位置に 0 回の経路を置き、空一致で下限を補えるかどうかを経路ごとに保持します。
            List<(Path Path, bool CanPad)> paths = [(new Path(offset, null), false)];
            List<(Path Path, bool CanPad)> nextPaths = [];
            var seen = new HashSet<(int End, bool CanPad)>();
            // 下限を満たした経路は、上限に達する可能性がなければ反復回数を区別する必要がありません。
            var satisfiedEnds = stable && (repetition.Maximum is null || repetition.Maximum >= _source.Length - offset)
                ? new HashSet<int>() : null;
            // 反復回数によって到達可否は変わりますが、安定した要素の一致候補は入力位置で決まります。
            var cachedMatches = stable && satisfiedEnds is null
                ? new Dictionary<int, (Path[] Paths, bool CanPad)>() : null;
            // count は入力位置が進んだ反復だけを数える。空一致で下限を補えるかは経路ごとに記録する。
            for (var count = 0; paths.Count > 0; count++) {
                // 次の回数に進む候補と重複判定用の集合を空にし、さらに 1 回照合できるか確認します。
                nextPaths.Clear();
                seen.Clear();
                var canConsume = repetition.Maximum is null || count < repetition.Maximum;
                // 残り回数をすべて最大幅で進めても、要求された終了位置に届かない経路を省きます。
                var earliestPossibleEnd = maximumElementWidth > 0
                    ? (requiredEnd ?? _source.Length) - (repetition.Maximum!.Value - count) * maximumElementWidth : 0;
                foreach (var (path, canPad) in paths) {
                    if (path.End < earliestPossibleEnd || satisfiedEnds?.Contains(path.End) == true)
                        continue;

                    Path[] matches = [];
                    var allowsPadding = canPad;
                    if (canConsume) {
                        // この位置の照合結果を再利用できなければ、反復要素の候補を列挙して保存します。
                        if (cachedMatches is null || !cachedMatches.TryGetValue(path.End, out var cached)) {
                            var candidates = Match(repetition.Element, path.End, caller);
                            matches = candidates as Path[] ?? candidates.ToArray();
                            var hasEmptyMatch = false;
                            // 入力を消費しない候補が一つでもあれば、この位置で不足分の回数を補えます。
                            foreach (var next in matches) {
                                if (next.End == path.End) {
                                    hasEmptyMatch = true;
                                    break;
                                }
                            }
                            cached = (matches, hasEmptyMatch);
                            cachedMatches?.Add(path.End, cached);
                        }

                        // 経路の途中に空一致があれば、反復の下限に足りない回数を補える。
                        matches = cached.Paths;
                        allowsPadding |= cached.CanPad;
                    }
                    // 下限を満たすか、空一致で補える場合は、空一致の子を追加せずに現在の経路を返します。
                    if (count >= repetition.Minimum || allowsPadding) {
                        satisfiedEnds?.Add(path.End);
                        yield return path;
                    }

                    // 入力が進む経路を次の反復へ渡し、上限なしの反復でも同じ位置で回り続けるのを防ぐ。
                    foreach (var next in matches) {
                        // 終了位置が同じでも、空一致で下限を補える経路は区別する。
                        var key = (next.End, allowsPadding);
                        if (next.End > path.End && (requiredEnd is null || next.End <= requiredEnd) && seen.Add(key)) {
                            nextPaths.Add((
                                new Path(next.End, ChildSequence.Concat(path.Children, next.Children)), allowsPadding));
                        }
                    }
                }
// 次の回数の経路を処理対象に切り替え、使い終えたリストは次の周回で再利用します。

                (paths, nextPaths) = (nextPaths, paths);
            }
        }

        /// <summary>差分照合に使う反復要素と、結果として返す候補の開始位置を表します。</summary>
        /// <param name="Rule">直接参照する規則または連結の先頭規則。式全体を照合する場合は null。</param>
        /// <param name="Elements">先頭の規則参照を含む連結要素。連結でない場合は空の一覧。</param>
        /// <param name="Expression">参照先を個別に追跡しながら照合する複合式。</param>
        /// <param name="FirstResultIndex">反復の下限を満たす最初の候補のインデックス。</param>
        private readonly record struct RepeatedExpression(
            Rule? Rule, IReadOnlyList<BnfExpression> Elements, BnfExpression? Expression = null, int FirstResultIndex = 0);

        /// <summary>反復の候補と、その位置を最後に展開した時点の探索範囲を保持します。</summary>
        /// <param name="Path">この位置に到達した経路。</param>
        /// <param name="Target">この位置から直接参照する規則の状態。</param>
        /// <param name="DiscoveredCount">この位置を展開し終えた時点で発見済みの経路数。</param>
        private readonly record struct RepetitionStep(
            Path Path, RuleState? Target = null, int DiscoveredCount = 0);

        /// <summary>規則を参照する式を同じ開始位置から反復したときの探索順と到達済みの位置です。</summary>
        private sealed class ReferencedRepetition(int offset)
        {
            /// <summary>0 回の経路を先頭に、発見順に並べた探索経路です。</summary>
            public List<RepetitionStep> Steps { get; } = [new RepetitionStep(new Path(offset, null))];
            /// <summary>同じ終了位置の経路を重複して追加しないための集合です。</summary>
            public HashSet<int> Seen { get; } = [offset];
            /// <summary>再展開が必要な最初の経路のインデックスです。変更がない場合は経路数と同じです。</summary>
            public int FirstChanged { get; set; }
            /// <summary>反復に続く後続式の照合状態を保持します。</summary>
            public RepetitionSuffixes? Suffixes { get; set; }
            /// <summary>反復後の連結を段階ごとに再評価するための状態を保持します。</summary>
            public ConcatenationStage[]? SuffixChain { get; set; }
        }
    }
}
