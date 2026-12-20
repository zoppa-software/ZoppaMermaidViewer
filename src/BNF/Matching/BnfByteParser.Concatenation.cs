namespace Bnf;

public abstract partial class BnfByteParser
{
    private sealed partial class MatchSession
    {
        /// <summary>
        /// 規則の選択肢を照合し、再帰や反復で前回の結果を再利用できる場合は、新しい候補だけを処理します。
        /// </summary>
        /// <param name="expression">評価する規則の右辺またはその選択肢。</param>
        /// <param name="state">評価中の規則と開始位置に対応する照合状態。</param>
        /// <returns>各経路の終了位置と、照合順に並んだ子規則の一致結果。</returns>
        private IEnumerable<Path> MatchRuleAlternative(BnfExpression expression, RuleState state)
        {
            // 選択式は各選択肢を定義順に評価し、得られた経路を順に返します。
            if (expression is BnfAlternation alternation) {
                return alternation.Alternatives.SelectMany(part => MatchRuleAlternative(part, state));
            }

            // 2 要素の連結が自己参照で始まる場合は、後続要素の種類に応じて左再帰の候補を延ばします。
            if (expression is BnfConcatenation { Elements.Count: 2 } concatenation
                && concatenation.Elements[0] is BnfReference reference
                && _rules.TryGetValue(reference.Name, out var referencedRule)
                && ReferenceEquals(referencedRule, state.Rule)) {
                // 後続が別の規則への参照なら、先頭候補ごとに後続規則の一致を追跡します。
                var suffix = concatenation.Elements[1];
                if (suffix is BnfReference suffixReference
                    && _rules.TryGetValue(suffixReference.Name, out var suffixRule)
                    && !ReferenceEquals(suffixRule, state.Rule)) {
                    return MatchLeftRecursiveReference(state, suffixRule);
                }

                // 後続が終端式だけなら、自分自身を再評価の対象にし、前回以降に増えた先頭候補だけを延ばします。
                if (IsTerminalExpression(suffix)) {
                    state.AddDependent(state);
                    var cursors = state.LeftRecursionCursors ??= [];
                    cursors.TryGetValue(concatenation, out var start);
                    var end = state.MatchCount;
                    cursors[concatenation] = end;
                    return ExtendLeftRecursiveMatches(suffix, state, start, end);
                }
            }

            // 終端式の直後に自己参照が続く場合は、右再帰の参照先に追加された候補を調べます。
            if (expression is BnfConcatenation { Elements.Count: 2 } rightRecursive
                && UnwrapGroup(rightRecursive.Elements[0]) is (BnfLiteral or BnfNumeric)
                && UnwrapGroup(rightRecursive.Elements[1]) is BnfReference self
                && _rules.TryGetValue(self.Name, out var selfRule)
                && ReferenceEquals(selfRule, state.Rule)) {
                return MatchRightRecursiveReference(rightRecursive, state);
            }

            // 別の規則への参照だけで構成される場合は、参照先の未処理の候補を返します。
            if (UnwrapGroup(expression) is BnfReference alias
                && _rules.TryGetValue(alias.Name, out var aliasRule) && !ReferenceEquals(aliasRule, state.Rule)) {
                return MatchNewReferencePaths(expression, aliasRule, state);
            }

            // 先頭の規則参照に終端式だけが続く場合は、新しい先頭候補から後続の照合を始めます。
            if (UnwrapGroup(expression) is BnfConcatenation leading
                && leading.Elements.Count >= 2
                && UnwrapGroup(leading.Elements[0]) is BnfReference leadingReference
                && _rules.TryGetValue(leadingReference.Name, out var leadingRule)
                && !ReferenceEquals(leadingRule, state.Rule)
                && leading.Elements.Skip(1).All(IsTerminalExpression)) {
                var paths = MatchNewReferencePaths(expression, leadingRule, state);
                return MatchConcatenation(leading.Elements, paths, state, firstElement: 1);
            }

            // 反復だけの選択肢では、参照先の更新によって変化した経路を再評価します。
            if (UnwrapGroup(expression) is BnfRepetition repetition
                && GetIncrementalRepetition(repetition, state) is { } repeatedRule) {
                return MatchUnboundedReferenceRepetition(repeatedRule, state.Offset, state, expression);
            }

            // 連結の先頭が差分照合できる反復なら、後続要素に応じて再利用する候補を決めます。
            if (UnwrapGroup(expression) is BnfConcatenation sequence
                && sequence.Elements.Count > 0
                && UnwrapGroup(sequence.Elements[0]) is BnfRepetition first
                && GetIncrementalRepetition(first, state) is { } firstRule) {
                // 先頭の反復だけで、同じ無制限反復を続けた場合の到達位置をすべて探索できます。
                var firstSuffix = 1;
                while (first.Minimum.IsZero && firstSuffix < sequence.Elements.Count
                    && Equals(first, UnwrapGroup(sequence.Elements[firstSuffix]))) {
                    firstSuffix++;
                }

                // 反復の直後が規則参照で、残りが終端式だけなら、反復と参照先の両方の更新を追跡します。
                if (firstSuffix < sequence.Elements.Count
                    && UnwrapGroup(sequence.Elements[firstSuffix]) is BnfReference following
                    && _rules.TryGetValue(following.Name, out var followingRule)
                    && sequence.Elements.Skip(firstSuffix + 1).All(IsTerminalExpression)) {
                    var paths = MatchRepetitionWithSuffix(sequence, firstRule, followingRule, state);
                    return sequence.Elements.Count == firstSuffix + 1
                        ? paths
                        : MatchConcatenation(sequence.Elements, paths, state, firstElement: firstSuffix + 1);
                }

                // 後続が終端式だけなら、既に調べた反復経路を渡し直す必要がありません。
                if (sequence.Elements.Skip(firstSuffix).All(IsTerminalExpression)) {
                    var paths = MatchUnboundedReferenceRepetition(firstRule, state.Offset, state, expression);
                    return firstSuffix == sequence.Elements.Count
                        ? paths
                        : MatchConcatenation(sequence.Elements, paths, state, firstElement: firstSuffix);
                }

                // 後続の全要素を個別に追跡できる場合は、各段の出力を保存して変更箇所から照合し直します。
                if (sequence.Elements.Skip(firstSuffix).All(part =>
                    UnwrapGroup(part) is BnfReference reference && _rules.ContainsKey(reference.Name)
                    || IsTerminalExpression(part) || GetFixedRepeatedRule(part, state) is not null)) {
                    return MatchRepetitionWithSuffixChain(sequence, firstRule, state, firstSuffix);
                }
            }

            // item *(separator item) のような末尾反復は、変更された部分だけを再展開する。
            if (ReferenceEquals(state, _fullMatchOnly)
                && UnwrapGroup(expression) is BnfConcatenation { Elements.Count: 2 } list
                && UnwrapGroup(list.Elements[0]) is BnfReference head
                && _rules.TryGetValue(head.Name, out var headRule) && !headRule.IsCore
                && UnwrapGroup(list.Elements[1]) is BnfRepetition { Minimum.IsZero: true } tail
                && GetIncrementalRepetition(tail, state) is { Expression: not null } tracked)
            {
                var prefix = GetState(headRule, state.Offset);
                prefix.AddDependent(state);
                // 開始候補が多い場合は既存の探索で到達済み位置を全候補間で共有する。
                if (prefix.MatchCount <= 8)
                {
                    return MatchRepeatedTail(expression, state, prefix, tracked);
                }
            }

            return Match(expression, state.Offset, state);
        }

        private IEnumerable<Path> MatchRepeatedTail(
            BnfExpression expression, RuleState caller, RuleState prefix, RepeatedExpression repeated)
        {
            for (int i = 0; i < prefix.MatchCount; i++)
            {
                int end = prefix.EndAt(i);
                foreach (var suffix in MatchUnboundedReferenceRepetition(repeated, end, caller, expression))
                {
                    if (suffix.End == _source.Length)
                    {
                        var head = new ChildSequence(prefix.FindMatch(end)!);
                        yield return new Path(suffix.End, ChildSequence.Concat(head, suffix.Children));
                    }
                }
            }
        }

        /// <summary>参照先の規則に追加された終了候補だけを読み取ります。</summary>
        private IEnumerable<Path> MatchNewReferencePaths(BnfExpression expression, Rule rule, RuleState state)
        {
            if (RejectsByte(rule, state.Offset))
            {
                return Array.Empty<Path>();
            }
            var cursors = state.ReferenceCursors ??= [];

            var target = GetState(rule, state.Offset);
            target.AddDependent(state);

            // 前回読み取った件数を、今回読み始めるインデックスにします。初回は 0 です。
            cursors.TryGetValue(expression, out var start);

            // 現在の候補数を上限として保存し、今回の列挙中に追加される候補は次回に回します。
            var end = target.MatchCount;
            cursors[expression] = end;
            return ReadMatches(target, end, start);
        }

        /// <summary>先頭の反復と後続の各要素の候補を保持し、変更が伝わった位置から連結を評価します。</summary>
        private IEnumerable<Path> MatchRepetitionWithSuffixChain(
            BnfConcatenation sequence, RepeatedExpression repeated, RuleState caller, int firstSuffix)
        {
            var repetition = GetReferencedRepetition(repeated, caller.Offset, caller, sequence);
            var steps = repetition.Steps;
            var firstChanged = repetition.FirstChanged;
            AdvanceReferencedRepetition(repeated, caller, repetition);

            var stages = repetition.SuffixChain ??= Enumerable.Range(firstSuffix, sequence.Elements.Count - firstSuffix)
                .Select(index => new ConcatenationStage(UnwrapGroup(sequence.Elements[index]))).ToArray();
            var skip = repeated.FirstResultIndex;
            var inputCount = Math.Max(0, steps.Count - skip);

            firstChanged = Math.Max(0, firstChanged - skip);
            Func<int, Path> readPath = index => steps[index + skip].Path;
            // 各段で固定幅の反復とそれ以外の要素を区別し、再計算が必要な出力の先頭を求めます。
            foreach (var stage in stages) {
                firstChanged = GetFixedRepeatedRule(stage.Element, caller) is { } repeatedRule
                    ? AdvanceFixedRepetitionStage(stage, repeatedRule, caller, inputCount, firstChanged, readPath)
                    : AdvanceConcatenationStage(stage, caller, inputCount, firstChanged, readPath);
                // この要素の候補列と、その変化が始まる位置を次の要素に引き継ぎます。
                inputCount = stage.Paths.Count;
                readPath = index => stage.Paths[index];
            }

            return stages[stages.Length - 1].Paths.Skip(firstChanged);
        }

        /// <summary>各要素の候補順を保持し、入力か参照先が変わった位置から連結をやり直します。</summary>
        private int AdvanceConcatenationStage(
            ConcatenationStage stage, RuleState caller, int inputCount, int firstChanged, Func<int, Path> readPath)
        {
            var start = Math.Min(firstChanged, stage.FirstChanged);

            // OutputCounts には、各入力候補まで処理した時点の累計出力数が入ります。
            var retainedCount = start == 0 ? 0 : stage.OutputCounts[start - 1];
            for (var index = retainedCount; index < stage.Paths.Count; index++) {
                stage.Seen.Remove(stage.Paths[index].End);
            }
            // 変更の影響を受ける出力経路と、対応する入力ごとの累計件数を取り除きます。
            stage.Paths.RemoveRange(retainedCount, stage.Paths.Count - retainedCount);
            stage.OutputCounts.RemoveRange(start, stage.OutputCounts.Count - start);

            // 変更された最初の入力候補から順に、この段の要素を照合して出力を作り直します。
            for (var index = start; index < inputCount; index++) {
                var path = readPath(index);
                var candidates = MatchConcatenationElement(stage, caller, path.End, index);
                foreach (var next in candidates) {
                    if (stage.Seen.Add(next.End))
                        stage.Paths.Add(new Path(next.End, ChildSequence.Concat(path.Children, next.Children)));
                }
                stage.OutputCounts.Add(stage.Paths.Count);
            }

            // 全入力を処理済みにし、次の段には再利用した出力数を最初の変更位置として返します。
            stage.FirstChanged = inputCount;
            return retainedCount;
        }

        /// <summary>入力を必ず進める固定幅の規則を、回数制限なしで繰り返す式か調べます。</summary>
        private Rule? GetFixedRepeatedRule(BnfExpression expression, RuleState caller) =>
            UnwrapGroup(expression) is BnfRepetition { Minimum.IsZero: true, Maximum: null } repetition
            && GetFixedChoice(repetition.Element) is { Terminal.Width: > 0, Rule: { } rule }
            && !ReferenceEquals(rule, caller.Rule) ? rule : null;

        /// <summary>固定幅の反復を含む連結の一段を更新し、影響を受けない出力候補を再利用します。</summary>
        /// <returns>更新前と共通する出力候補の先頭部分の件数です。</returns>
        private int AdvanceFixedRepetitionStage(
            ConcatenationStage stage, Rule rule, RuleState caller, int inputCount, int firstChanged, Func<int, Path> readPath)
        {
            var start = Math.Min(firstChanged, stage.FirstChanged);
            var owners = stage.RepetitionOwners ??= [];

            // 入力の経路に変化がなければ、規則の一致が増えた位置までの経路を残せます。
            var resume = stage.FirstChanged < firstChanged && stage.ChangedOutput < stage.Paths.Count;
            var retainedCount = resume ? stage.ChangedOutput + 1 : start == 0 ? 0 : stage.OutputCounts[start - 1];
            for (var index = retainedCount; index < stage.Paths.Count; index++) {
                stage.Seen.Remove(stage.Paths[index].End);
            }
            stage.Paths.RemoveRange(retainedCount, stage.Paths.Count - retainedCount);
            owners.RemoveRange(retainedCount, owners.Count - retainedCount);
            stage.OutputCounts.RemoveRange(start, stage.OutputCounts.Count - start);

            // 参照先だけが更新された場合は、残した最後の出力から同じ入力候補の反復を再開します。
            if (resume) {
                ExpandFixedRepetitionStage(stage, rule, caller, start, retainedCount - 1);
                stage.OutputCounts.Add(stage.Paths.Count);
                start++;
            }

            // 残りの入力候補は、未訪問の終了位置から順に反復を展開します。
            for (var index = start; index < inputCount; index++) {
                var path = readPath(index);
                if (stage.Seen.Add(path.End)) {
                    var outputIndex = stage.Paths.Count;
                    stage.Paths.Add(path);
                    owners.Add(index);
                    ExpandFixedRepetitionStage(stage, rule, caller, index, outputIndex);
                }
                stage.OutputCounts.Add(stage.Paths.Count);
            }

            stage.FirstChanged = inputCount;
            stage.ChangedOutput = int.MaxValue;
            return retainedCount;
        }

        /// <summary>現在の候補を固定幅の規則で延長し、未確定の参照先か到達済みの位置で止めます。</summary>
        private void ExpandFixedRepetitionStage(
            ConcatenationStage stage, Rule rule, RuleState caller, int inputIndex, int outputIndex)
        {
            while (true) {
                var path = stage.Paths[outputIndex];
                var target = GetState(rule, path.End);
                var index = outputIndex;

                // 参照先の更新通知を登録し、まだ一致がなければ通知を受けるまでこの経路の展開を止めます。
                ObserveMatches(target, caller, stage, () => stage.MarkRepetitionChanged(inputIndex, index, target.Offset));
                if (target.MatchCount == 0) {
                    return;
                }

                // 固定幅の規則では終了位置が一つに決まるため、最初の一致を使い、到達済みなら展開を止めます。
                var end = target.EndAt(0);
                if (!stage.Seen.Add(end)) {
                    return;
                }

                outputIndex = stage.Paths.Count;
                stage.Paths.Add(new Path(end, ChildSequence.Concat(path.Children, new ChildSequence(target.FindMatch(end)!))));
                stage.RepetitionOwners!.Add(inputIndex);
            }
        }

        /// <summary>連結の一要素を照合し、規則参照の場合は候補が増えたときの再評価を登録します。</summary>
        private IEnumerable<Path> MatchConcatenationElement(
            ConcatenationStage stage, RuleState caller, int offset, int index)
        {
            // 規則参照以外の要素は、式の種類に応じて通常の照合を行います。
            if (stage.Element is not BnfReference reference) {
                return Match(stage.Element, offset, caller);
            }

            // 参照先の候補が増えたら、影響を受ける最も早い入力候補からこの段を再評価します。
            var target = GetState(_rules[reference.Name], offset);
            ObserveMatches(target, caller, stage, () => stage.FirstChanged = Math.Min(stage.FirstChanged, index));

            return ReadMatches(target, target.MatchCount);
        }

        /// <summary>入力を進める右再帰では、参照先に追加された候補だけを読み取ります。</summary>
        private IEnumerable<Path> MatchRightRecursiveReference(
            BnfConcatenation sequence, RuleState state)
        {
            var cursors = state.RightRecursionCursors ??= [];
            if (!cursors.TryGetValue(sequence, out var cursor)) {
                var element = UnwrapGroup(sequence.Elements[0]);

                // 初回は自己参照の手前にある文字列または数値式を照合します。
                var prefix = element is BnfLiteral literal
                    ? MatchLiteral(literal, state.Offset)
                    : MatchNumeric((BnfNumeric)element, state.Offset);
                if (prefix.Length == 0) {
                    return [];
                }

                // 先頭の終端式が入力を消費しない場合は、同じ位置での自己参照を通常の連結として扱います。
                if (prefix[0].End == state.Offset) {
                    return MatchConcatenation(sequence.Elements, prefix, state, firstElement: 1);
                }

                // 入力を消費した直後の位置で同じ規則を参照し、次の評価に備えて参照先と読み取り件数を保存します。
                var target = GetState(state.Rule, prefix[0].End);
                target.AddDependent(state);
                cursor = (target, 0);
            }

            var (reference, start) = cursor;
            var end = reference.MatchCount;
            cursors[sequence] = (reference, end);
            return ReadMatches(reference, end, start);
        }

        /// <summary>反復で新たに到達した位置と、後続規則で新たに得られた一致を処理します。</summary>
        private IEnumerable<Path> MatchRepetitionWithSuffix(
            BnfConcatenation sequence, RepeatedExpression repeatedRule, Rule suffixRule, RuleState caller)
        {
            var repetition = GetReferencedRepetition(repeatedRule, caller.Offset, caller, sequence);
            var index = repetition.FirstChanged;
            var steps = repetition.Steps;

            // 通常の連結と同じ順序で、反復を展開してから後続規則の評価を予約します。
            AdvanceReferencedRepetition(repeatedRule, caller, repetition);

            // 反復の下限を満たす候補のうち、再評価が必要な位置から後続規則の照合を準備します。
            var suffixes = repetition.Suffixes ??= new RepetitionSuffixes();
            for (index = Math.Max(index, repeatedRule.FirstResultIndex); index < steps.Count; index++) {
                var offset = steps[index].Path.End;

                // 初めて到達した位置でだけ後続規則の状態を取得し、一致が増えたときの通知を登録します。
                if (!suffixes.ByOffset.TryGetValue(offset, out var suffix)) {
                    var target = GetState(suffixRule, offset);
                    suffix = new RepetitionSuffix(target);
                    suffixes.ByOffset.Add(offset, suffix);
                    ObserveMatches(target, caller, suffixes, () => suffixes.Changed.Add(suffix));
                }

                // 再探索後の候補順に合わせてインデックスを更新し、未結合の一致があれば処理対象に加えます。
                suffix.PrefixIndex = index;
                if (suffix.MatchCount < suffix.Target.MatchCount) {
                    suffixes.Changed.Add(suffix);
                }
            }

            // 後続規則に新しく結合できる一致がなければ、今回は経路を返しません。
            if (suffixes.Changed.Count == 0) {
                return [];
            }

            List<Path> paths = [];

            // 複数の経路が同じ終了位置に届く場合に備え、反復の探索順で結合します。
            foreach (var suffix in suffixes.Changed.OrderBy(suffix => suffix.PrefixIndex)) {
                var target = suffix.Target;

                // 反復の再探索で候補が消えた場合や、同じ番号の候補の終了位置が変わった場合は通知を無視します。
                var prefixIndex = suffix.PrefixIndex;
                if (prefixIndex >= steps.Count || steps[prefixIndex].Path.End != target.Offset) {
                    continue;
                }

                // 反復の経路に、前回の結合後に追加された後続規則の一致だけをつなぎます。
                var prefix = steps[prefixIndex].Path;
                var count = target.MatchCount;
                for (var matchIndex = suffix.MatchCount; matchIndex < count; matchIndex++) {
                    var end = target.EndAt(matchIndex);
                    paths.Add(new Path(end, ChildSequence.Concat(prefix.Children, new ChildSequence(target.FindMatch(end)!))));
                }
                suffix.MatchCount = count;
            }
            suffixes.Changed.Clear();
            return paths;
        }

        /// <summary>先頭候補ごとに、後続規則に追加された一致だけを結合します。</summary>
        private IEnumerable<Path> MatchLeftRecursiveReference(RuleState state, Rule suffixRule)
        {
            state.AddDependent(state);

            // 後続規則ごとに、先頭候補と結合済み件数を管理する状態を取得します。
            var suffixes = state.LeftRecursiveSuffixes ??= [];
            if (!suffixes.TryGetValue(suffixRule, out var suffixesForRule)) {
                suffixesForRule = new LeftRecursiveSuffixes();
                suffixes.Add(suffixRule, suffixesForRule);
            }

            var prefixes = suffixesForRule.Prefixes;
            var changed = suffixesForRule.Changed;
            for (var index = prefixes.Count; index < state.MatchCount; index++) {
                // 新しい先頭候補の終了位置を、後続規則の照合開始位置にします。
                var suffix = GetState(suffixRule, state.EndAt(index));
                var prefixIndex = index;

                // 後続規則の一致が増えたときに、対応する先頭候補の番号を記録します。
                ObserveMatches(suffix, state, suffixesForRule, () => changed.Add(prefixIndex));

                // 結合済み件数を 0 で初期化し、既に一致があれば今回の結合対象に加えます。
                prefixes.Add((suffix, 0));
                if (suffix.MatchCount > 0) {
                    changed.Add(index);
                }
            }

            List<Path> paths = [];
            // 再評価でも、先頭候補が見つかった順に結合します。
            foreach (var index in changed) {
                var prefixEnd = state.EndAt(index);
                var (target, matchedCount) = prefixes[index];
                var count = target.MatchCount;
                var prefix = new ChildSequence(state.FindMatch(prefixEnd)!);
                // この先頭候補とまだ結合していない後続の一致を、追加された順に連結します。
                for (var matchIndex = matchedCount; matchIndex < count; matchIndex++) {
                    var end = target.EndAt(matchIndex);
                    paths.Add(new Path(end, ChildSequence.Concat(prefix, new ChildSequence(target.FindMatch(end)!))));
                }

                prefixes[index] = (target, count);
            }

            changed.Clear();

            // 連結の照合と同じように、後続規則の評価を予約してから候補を返します。
            return paths;
        }

        /// <summary>指定した候補だけを対象に、自己参照の後続式を照合します。</summary>
        private IEnumerable<Path> ExtendLeftRecursiveMatches(
            BnfExpression suffix, RuleState state, int start, int end)
        {
            // 評価中に得られた候補は、次回の評価で延長します。
            for (var index = start; index < end; index++) {
                var prefixEnd = state.EndAt(index);
                foreach (var next in Match(suffix, prefixEnd, state)) {
                    yield return new Path(next.End, new ChildSequence(state.FindMatch(prefixEnd)!));
                }
            }
        }

        /// <summary>各要素の一致終了位置を次の要素の開始位置として、連結全体を照合します。</summary>
        private IEnumerable<Path> MatchConcatenation(
            IReadOnlyList<BnfExpression> elements, int offset, RuleState caller, Action<RuleState>? observeReference = null) =>
            MatchConcatenation(elements, [new Path(offset, null)], caller, observeReference: observeReference);

        /// <summary>渡された候補から連結の残りを照合し、終了位置ごとに最初の経路を保持します。</summary>
        private IEnumerable<Path> MatchConcatenation(
            IReadOnlyList<BnfExpression> elements, IEnumerable<Path> initialPaths, RuleState caller,
            int firstElement = 0, Action<RuleState>? observeReference = null)
        {
            List<Path> paths = initialPaths as List<Path> ?? initialPaths.ToList();
            List<Path> nextPaths = [];
            var seenEnds = new HashSet<int>();
            // 同じ終了位置からは次の要素を同じ条件で照合するため、最初に到達した経路を残します。
            for (var index = firstElement; index < elements.Count && paths.Count > 0; index++) {
                nextPaths.Clear();
                seenEnds.Clear();
                if (UnwrapGroup(elements[index]) is BnfRepetition { Minimum.IsZero: true, Maximum: null } repetition
                    && (IsTerminalExpression(repetition.Element)
                        || (paths.Count > 1 && HasStableMatchesDuringEvaluation(repetition.Element, caller.Rule)))) {
                    // 0 回以上の反復で探索結果を共有できる場合は、複数の開始候補から同じ位置を重ねて探索しないようにします。
                    MatchRepetitionFromPaths(repetition.Element, paths, nextPaths, seenEnds, caller, observeReference);
                }
                else {
                    // 各経路の終了位置から次の要素を照合し、新しい終了位置に到達した経路だけを残します。
                    foreach (var path in paths) {
                        foreach (var next in Match(elements[index], path.End, caller, observeReference)) {
                            if (seenEnds.Add(next.End)) {
                                nextPaths.Add(new Path(next.End, ChildSequence.Concat(path.Children, next.Children)));
                            }
                        }
                    }
                }

                (paths, nextPaths) = (nextPaths, paths);
            }

            return paths;
        }

        /// <summary>先行経路の探索結果を共有しながら、各開始候補から無制限の反復を展開します。</summary>
        private void MatchRepetitionFromPaths(BnfExpression element, List<Path> paths,
            List<Path> results, HashSet<int> seen, RuleState caller, Action<RuleState>? observeReference)
        {
            foreach (var path in paths) {
                // 先行する経路から到達済みの開始位置は、再度展開する必要がありません。
                if (!seen.Add(path.End)) {
                    continue;
                }

                // 先行経路が到達した位置から先は、その経路ですでに探索済みです。
                var index = results.Count;
                results.Add(path);

                // 結果の末尾に加えた経路も順に展開し、新しい終了位置が見つからなくなるまで反復します。
                for (; index < results.Count; index++) {
                    var current = results[index];
                    foreach (var next in Match(element, current.End, caller, observeReference)) {
                        if (seen.Add(next.End)) {
                            results.Add(new Path(next.End, ChildSequence.Concat(current.Children, next.Children)));
                        }
                    }
                }
            }
        }

        /// <summary>左再帰の先頭候補ごとに、後続規則の照合状態と結合の進み具合を管理します。</summary>
        private sealed class LeftRecursiveSuffixes
        {
            /// <summary>先頭候補の追加順に、後続規則の状態と結合済みの一致件数を保持します。</summary>
            public List<(RuleState Target, int MatchCount)> Prefixes { get; } = [];

            /// <summary>未結合の一致がある先頭候補のインデックスを、昇順で取り出せるように保持します。</summary>
            public SortedSet<int> Changed { get; } = [];
        }

        /// <summary>
        /// 連結の一要素について、前回の出力と再評価を始める位置を保持します。
        /// </summary>
        /// <param name="element">この段で照合する連結要素。</param>
        private sealed class ConcatenationStage(BnfExpression element)
        {
            /// <summary>各入力候補の終了位置から照合する式です。</summary>
            public BnfExpression Element { get; } = element;

            /// <summary>この段を通過した経路を、次の段に渡す順に保持します。</summary>
            public List<Path> Paths { get; } = [];

            /// <summary>同じ終了位置の経路を重複して出力しないための集合です。</summary>
            public HashSet<int> Seen { get; } = [];

            /// <summary>各入力候補まで処理した時点の累計出力数です。再評価時に残す経路数を求めるために使います。</summary>
            public List<int> OutputCounts { get; } = [];

            /// <summary>参照先の更新によって再評価が必要になった最初の入力候補のインデックスです。</summary>
            public int FirstChanged { get; set; }

            /// <summary>固定幅の反復で、各出力経路の起点となった入力候補のインデックスを保持します。</summary>
            public List<int>? RepetitionOwners { get; set; }

            /// <summary>固定幅の反復を再開する最初の出力インデックスです。更新通知がない場合は int.MaxValue です。</summary>
            public int ChangedOutput { get; set; } = int.MaxValue;

            /// <summary>現在の経路に対応する通知から、再評価が必要な最初の入力位置と出力位置を記録します。</summary>
            public void MarkRepetitionChanged(int inputIndex, int outputIndex, int offset)
            {
                // 再評価で出力が消えた場合や、終了位置または起点の入力候補が変わった場合は古い通知を無視します。
                if (outputIndex >= Paths.Count || Paths[outputIndex].End != offset
                    || RepetitionOwners![outputIndex] != inputIndex) {
                    return;
                }

                // 複数の通知のうち、最も早い入力候補を再評価の起点にします。
                FirstChanged = Math.Min(FirstChanged, inputIndex);

                // 反復を途中から再開できるよう、更新の影響を受ける最初の出力位置も記録します。
                ChangedOutput = Math.Min(ChangedOutput, outputIndex);
            }
        }

        /// <summary>反復の終了位置ごとに後続規則の状態を管理し、再結合が必要なものを記録します。</summary>
        private sealed class RepetitionSuffixes
        {
            /// <summary>反復の終了位置をキーに、そこから照合する後続規則の情報を保持します。</summary>
            public Dictionary<int, RepetitionSuffix> ByOffset { get; } = [];

            /// <summary>参照先の更新などにより、未結合の一致を確認する必要がある後続規則の集合です。</summary>
            public HashSet<RepetitionSuffix> Changed { get; } = [];
        }

        /// <summary>
        /// 一つの反復経路に続く規則の照合状態と、結合済みの候補数を保持します。
        /// </summary>
        /// <param name="target">反復の終了位置から照合する後続規則の状態。</param>
        private sealed class RepetitionSuffix(RuleState target)
        {
            /// <summary>後続規則の一致候補を取得する参照先です。</summary>
            public RuleState Target { get; } = target;

            /// <summary>後続規則の開始位置に到達した反復経路のインデックスです。</summary>
            public int PrefixIndex { get; set; }

            /// <summary>対象の反復経路と既に結合した後続規則の一致件数です。</summary>
            public int MatchCount { get; set; }
        }
    }
}
