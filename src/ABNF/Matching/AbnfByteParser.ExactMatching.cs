namespace Abnf;

public sealed partial class AbnfByteParser
{
    private sealed partial class MatchSession
    {
        /// <summary>照合範囲を先に絞り、開始規則が入力全体に一致するか判定します。</summary>
        /// <param name="root">解析の開始規則。</param>
        /// <param name="match">入力全体に一致した場合は開始規則を根とする一致結果。不一致または判定できない場合は <see langword="null"/>。</param>
        /// <returns>一致または不一致を判定できた場合は <see langword="true"/>、通常の照合が必要な場合は <see langword="false"/>。</returns>
        /// <remarks>不一致と判定できても、最遠一致位置を追跡する場合は呼び出し元で通常の照合を行います。</remarks>
        private bool TryMatchExactRoot(Rule root, out AbnfByteMatch? match)
        {
            var rule = root;

            // 一致結果を初期化し、別名規則の復元と循環検出に使う変数を用意します。
            match = null;
            List<Rule>? aliases = null;
            HashSet<Rule>? visited = null;

            // 丸括弧を外した右辺が単一の規則参照なら、別名規則として参照先をたどります。
            while (rule.Alternatives.Count == 1 && UnwrapGroup(rule.Alternatives[0]) is AbnfReference reference) {
                // 循環参照や未定義の参照に出会った場合は、通常の照合に委ねます。
                visited ??= [];
                if (!visited.Add(rule) || !_rules.TryGetValue(reference.Name, out var target)) {
                    return false;
                }
                // 一致後にツリーを復元できるよう、参照元をたどった順に保存します。
                (aliases ??= []).Add(rule);
                rule = target;
            }

            // 右再帰や連結の照合で判定できなければ、上限付き反復として入力全体を照合できるか試します。
            // どちらでも判定できない場合だけ、通常の照合に委ねます。
            if (!TryMatchRequiredSequence(rule, out match)
                && (GetBoundedRepetition(rule) is not { } repetition
                    || !TryMatchBoundedRange(rule, repetition, 0, _source.Length, out match))) {
                return false;
            }

            // 直接照合した規則の外側に、途中でたどった別名規則のノードを戻します。
            if (match is not null && aliases is not null) {
                // 直接照合した規則に近い別名から、開始規則まで逆順にたどります。
                for (var index = aliases.Count - 1; index >= 0; index--) {
                    // 現在の一致結果を唯一の子とし、同じ入力範囲に一致する親ノードを作ります。
                    match = new AbnfByteMatch(
                        _source, aliases[index].Name,
                        0,
                        _source.Length,
                        AbnfByteMatchList.FromOwnedArray(new[] { match })
                    );
                }
            }
            return true;
        }

        /// <summary>固定幅の右再帰、または照合区間を特定できる連結を入力全体と照合します。</summary>
        /// <param name="root">解析の開始規則。</param>
        /// <param name="match">入力全体に一致した場合は開始規則を根とする一致結果。不一致または判定できない場合は <see langword="null"/>。</param>
        /// <returns>一致または不一致を判定できた場合は <see langword="true"/>、この方法で判定できない場合は <see langword="false"/>。</returns>
        private bool TryMatchRequiredSequence(Rule root, out AbnfByteMatch? match)
        {
            // 開始規則自体が固定幅の右再帰なら、入力長から再帰の深さを決めて照合します。
            match = null;
            if (GetFixedRightRecursion(root) is { } direct) {
                match = MatchFixedRightRecursion(root, direct, _source.Length);
                return true;
            }

            // ここからは、規則の右辺が一つの連結式である場合に絞ります。
            if (root.Alternatives.Count != 1
                || UnwrapGroup(root.Alternatives[0]) is not AbnfConcatenation sequence) {
                return false;
            }

            // 区切り位置が一意に決まる場合は、左右の上限付き反復を別々に照合します。
            if (TryMatchSeparatedBoundedFields(root, sequence, out match)) {
                return true;
            }

            // 前後の要素から照合範囲を決める対象として、右再帰または上限付き反復を探します。
            if (FindSequenceField(root, sequence) is not { } field) {
                return false;
            }

            // 右再帰の直後に規則参照が一つだけ続く場合は、その選択肢を入力末尾に合わせて境界を探します。
            if (field.Recursion is { } right && field.Index == 0 && sequence.Elements.Count == 2
                && TryMatchVariableRightSuffix(root, field.Rule, right, sequence.Elements[1], out match)) {
                return true;
            }

            // 固定幅の各要素が使うバイト数を両端から差し引き、フィールドに渡す区間を確定します。
            var parts = new FixedChoice[sequence.Elements.Count];
            var start = 0;
            var end = _source.Length;
            var fits = true;
            for (var index = 0; index < parts.Length; index++) {
                // 照合区間をこれから決める要素は、固定幅の計算から除きます。
                if (index == field.Index) {
                    continue;
                }
                // 前後に幅を確定できない要素があれば、この方法では区間を決められません。
                if (GetFixedChoice(sequence.Elements[index]) is not { } choice) {
                    return false;
                }

                // 後の照合に使う要素を保存し、残りの区間に収まるか確認します。
                parts[index] = choice;
                var width = choice.Terminal.Width;
                if (width > end - start) {
                    fits = false;
                    continue;
                }

                // 対象より前の要素は開始位置を進め、後ろの要素は終了位置を手前に戻します。
                if (index < field.Index) {
                    start += width;
                }
                else {
                    end -= width;
                }
            }

            // 固定幅の部分が収まらない場合、右再帰では不一致と確定し、反復ではこの方法による判定を見送ります。
            if (!fits) {
                return field.Recursion is not null;
            }

            // 前後の固定幅要素を除いた区間全体に、対象の規則または反復式を照合します。
            AbnfByteMatch? fieldMatch;
            if (field.Recursion is { } fixedShape) {
                fieldMatch = MatchFixedRightRecursion(field.Rule, fixedShape, end, start);
            }
            else if (field.Repetition is not { } repetition || !TryMatchBoundedRange(field.Rule, repetition, start, end, out fieldMatch, parts)) {
                return false;
            }

            // 省略可能な要素の区間が空なら、規則が空に一致しても、省略する経路を優先します。
            var omitField = field.IsOptional && start == end;
            if (fieldMatch is null && !omitField) {
                return true;
            }

            // 連結を先頭からたどり、固定幅要素の一致を確認しながら子規則を照合順に並べます。
            var offset = 0;
            List<AbnfByteMatch> children = [];
            for (var index = 0; index < parts.Length; index++) {
                if (index == field.Index) {
                    if (!omitField && fieldMatch is { } included) {
                        // 連結に直接書かれた反復の結果は、その子規則を連結の子として追加します。
                        if (field.IsInline) {
                            children.AddRange(included.Children);
                        }
                        else {
                            children.Add(included);
                        }
                    }
                    offset = end;
                }
                else {
                    // 固定幅の要素を実際の入力と比較し、一致しなければ match を null のまま返して不一致を確定します。
                    var (terminal, referenced) = parts[index];
                    if (!MatchesFixedTerminal(terminal, offset)) {
                        return true;
                    }
                    // 規則参照を介した要素だけを子として残し、直接書かれた終端式は子に含めません。
                    if (referenced is not null) {
                        children.Add(new AbnfByteMatch(
                            _source,
                            referenced.Name,
                            offset,
                            terminal.Width,
                            AbnfByteMatchList.Empty
                        ));
                    }
                    offset += terminal.Width;
                }
            }

            // すべての要素が一致したので、子規則を照合順に並べて開始規則の一致結果を作ります。
            match = new AbnfByteMatch(_source, root.Name, 0, _source.Length, AbnfByteMatchList.FromOwnedArray(children.ToArray()));
            return true;
        }

        /// <summary>連結を先頭から調べ、範囲を指定して照合できる最初の右再帰または上限付き反復を返します。</summary>
        private SequenceField? FindSequenceField(Rule root, AbnfConcatenation sequence)
        {
            for (var index = 0; index < sequence.Elements.Count; index++) {
                // 外側の丸括弧を外し、省略可能な要素ならその情報を残して内側の式を調べます。
                var element = UnwrapGroup(sequence.Elements[index]);
                var optional = element is AbnfOption;
                if (element is AbnfOption option) {
                    element = UnwrapGroup(option.Expression);
                }

                // 連結に直接書かれた反復では、照合結果をまとめるために開始規則を使います。
                if (element is AbnfRepetition { Maximum: not null } inline) {
                    return new SequenceField(index, root, inline, null, IsInline: true, IsOptional: optional);
                }

                // 参照先の規則を取得できない要素は、区間を指定して照合する対象から外します。
                if (element is not AbnfReference reference || !_rules.TryGetValue(reference.Name, out var rule)) {
                    continue;
                }

                // 省略可能な規則参照では、上限付き反復だけを対象にします。
                var recursion = optional ? null : GetFixedRightRecursion(rule);
                var repetition = GetBoundedRepetition(rule);
                if (recursion is not null || repetition is not null) {
                    return new SequenceField(index, rule, repetition, recursion, IsInline: false, IsOptional: optional);
                }
            }

            return null;
        }

        /// <summary>1 バイトの区切りで分けられる 2 つの上限付きフィールドを、それぞれの範囲で照合します。</summary>
        /// <param name="root">連結式を持つ規則。</param>
        /// <param name="sequence">左フィールド、区切り、右フィールド、末尾の終端式の順に調べる連結式。</param>
        /// <param name="match">入力全体に一致した結果。一致結果がない場合は null。</param>
        /// <returns>両フィールドの判定が完了した場合は true。区切りを特定できない場合や対象外の式では false。</returns>
        private bool TryMatchSeparatedBoundedFields(Rule root, AbnfConcatenation sequence, out AbnfByteMatch? match)
        {
            // 左の反復、1 バイトの区切り、右の反復、固定幅の終端式の順に並ぶ連結だけを扱います。
            match = null;
            if (sequence.Elements.Count != 4
                || GetBoundedField(sequence.Elements[0]) is not { } first
                || GetFixedChoice(sequence.Elements[1]) is not { Terminal.Width: 1 } separator
                || GetBoundedField(sequence.Elements[2]) is not { } second
                || GetFixedTerminal(sequence.Elements[3]) is not { } suffix) {
                return false;
            }

            // 末尾の固定幅部分を除いた範囲で、区切りに一致する位置を探します。
            var end = _source.Length - suffix.Width;

            // 区切りが複数あるとフィールドの分割候補も複数になるため、通常の照合に戻します。
            var boundary = -1;
            for (var index = 0; index < end; index++) {
                // 現在の位置で区切りに一致しなければ、次のバイトを調べます。
                if (!MatchesFixedTerminal(separator.Terminal, index)) {
                    continue;
                }
                // 二つ目の区切りが見つかった場合は分割位置を一意に決められないため、判定を見送ります。
                if (boundary >= 0) {
                    return false;
                }
                boundary = index;
            }

            // 左フィールドが区切りのバイトまで消費できる場合は、ここで分割せずに別の照合方法に委ねます。
            if (boundary < 0 || !StopsAtSeparator(first.Repetition.Element, boundary)) {
                return false;
            }

            // 区切りを越えないフィールドは、参照先の照合状態を互いに共有しません。
            var left = new MatchSession(_rules, _source);
            var right = new MatchSession(_rules, _source);
            if (!left.TryMatchBoundedRange(first.Rule, first.Repetition, 0, boundary, out var firstMatch)
                || !right.TryMatchBoundedRange(second.Rule, second.Repetition, boundary + 1, end, out var secondMatch)) {
                return false;
            }

            // 左右のフィールドと末尾がすべて一致した場合だけ、結果を組み立てます。区切りが規則参照なら子に含めます。
            if (firstMatch is not null && secondMatch is not null && MatchesFixedTerminal(suffix, end)) {
                AbnfByteMatch[] children = separator.Rule is { } separatorRule
                    ? new[] {
                        firstMatch,
                        new AbnfByteMatch(
                            _source,
                            separatorRule.Name,
                            boundary,
                            separator.Terminal.Width,
                            AbnfByteMatchList.Empty),
                        secondMatch
                    }
                    : new[] { firstMatch, secondMatch };
                match = new AbnfByteMatch(_source, root.Name, 0, _source.Length, AbnfByteMatchList.FromOwnedArray(children));
            }

            return true;
        }

        /// <summary>参照先が上限付き反復だけで構成される場合に、その規則と反復式を返します。</summary>
        private (Rule Rule, AbnfRepetition Repetition)? GetBoundedField(AbnfExpression expression) =>
            UnwrapGroup(expression) is AbnfReference reference
            && _rules.TryGetValue(reference.Name, out var rule) && GetBoundedRepetition(rule) is { } repetition
                ? (rule, repetition) : null;

        /// <summary>左フィールドの選択肢が区切り位置のバイトを消費できないことを確認します。</summary>
        private bool StopsAtSeparator(AbnfExpression expression, int boundary)
        {
            // 左フィールドで繰り返す要素から外側の丸括弧を取り除きます。
            var element = UnwrapGroup(expression);
            // 単一の式も一つの選択肢として扱い、選択式と同じ手順で調べます。
            IReadOnlyList<AbnfExpression> choices = element is AbnfAlternation alternation ? alternation.Alternatives : [element];
            // 各選択肢について、区切りのバイトを消費する可能性を調べます。
            foreach (var choice in choices) {
                // 幅を特定できない場合は、区切りを消費しないと保証できないため false を返します。
                if (GetFixedChoice(choice) is not { } fixedChoice) {
                    return false;
                }

                // 規則参照を介する場合も、参照先の終端式とその幅を使います。
                var terminal = fixedChoice.Terminal;
                
                // 区切りを含み得るすべての開始位置を確認します。
                for (var offset = Math.Max(0, boundary - terminal.Width + 1); offset <= boundary; offset++) {
                    if (terminal.Width <= _source.Length - offset && MatchesFixedTerminal(terminal, offset)) {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>入力末尾に一致する後続式から右再帰の終了位置を絞り、最も手前の候補を検証します。</summary>
        private bool TryMatchVariableRightSuffix(
            Rule root, Rule field, (FixedTerminal Prefix, FixedTerminal Ending) shape,
            AbnfExpression suffix, out AbnfByteMatch? match)
        {
            // 後続要素が規則参照で、参照先の右辺が一つの選択式であることを確認します。
            match = null;
            if (UnwrapGroup(suffix) is not AbnfReference reference
                || !_rules.TryGetValue(reference.Name, out var rule) || rule.Alternatives.Count != 1
                || UnwrapGroup(rule.Alternatives[0]) is not AbnfAlternation alternation) {
                return false;
            }

            // 境界を未決定の状態にし、後続規則の選択肢を順に調べます。
            var boundary = -1;
            foreach (var alternative in alternation.Alternatives) {
                // 幅が決まらない選択肢があれば、入力末尾から開始位置を逆算できないため判定を見送ります。
                if (GetFixedTerminal(alternative) is not { } terminal) {
                    return false;
                }

                // 後続の終端式の幅を入力長から引き、末尾まで一致するか確認します。
                var offset = _source.Length - terminal.Width;
                if (offset < 0 || !MatchesFixedTerminal(terminal, offset)) {
                    continue;
                }

                // 右再帰の末端が境界の直前に収まり、その手前を接頭部の幅で割り切れるか調べます。
                var terminalOffset = offset - shape.Ending.Width;
                if (terminalOffset < 0 || terminalOffset % shape.Prefix.Width != 0
                    || !MatchesFixedTerminal(shape.Ending, terminalOffset)) {
                    continue;
                }

                // 右再帰は浅い一致から返り、終端式だけの後続規則もその順で評価されます。
                if (boundary < 0 || offset < boundary) {
                    boundary = offset;
                }
            }

            // 選んだ境界まで接頭部も含めて照合し、右再帰と後続規則の結果を順に並べます。
            if (boundary >= 0 && MatchFixedRightRecursion(field, shape, boundary) is { } fieldMatch) {
                var suffixMatch = new AbnfByteMatch(_source, rule.Name, boundary, _source.Length - boundary,
                    AbnfByteMatchList.Empty);
                match = new AbnfByteMatch(_source, root.Name, 0, _source.Length,
                    AbnfByteMatchList.FromOwnedArray(new[] { fieldMatch, suffixMatch }));
            }
            return true;
        }

        /// <summary>
        /// 固定幅の接頭部を消費して自己参照する選択肢と、再帰を終える固定幅の終端式を取り出します。
        /// </summary>
        /// <param name="rule">右再帰の形を調べる規則。</param>
        /// <returns>接頭部と再帰を終える終端式の組。対象の形でなければ <see langword="null"/>。</returns>
        private (FixedTerminal Prefix, FixedTerminal Ending)? GetFixedRightRecursion(Rule rule)
        {
            // 規則の右辺が、二つの選択肢を持つ単一の選択式か確認します。
            if (rule.Alternatives.Count != 1
                || UnwrapGroup(rule.Alternatives[0]) is not AbnfAlternation { Alternatives.Count: 2 } alternation) {
                return null;
            }

            // 終端式が先に書かれている場合は、再帰側を先に検査できるように入れ替えます。
            var first = UnwrapGroup(alternation.Alternatives[0]);
            var second = UnwrapGroup(alternation.Alternatives[1]);
            if (GetFixedTerminal(first) is not null) {
                (first, second) = (second, first);
            }

            // 接頭部が必ず入力を消費し、直後に同じ規則を参照し、もう一方の選択肢が固定幅であることを確認します。
            if (first is AbnfConcatenation { Elements.Count: 2 } sequence
                && GetFixedTerminal(sequence.Elements[0]) is { Width: > 0 } prefix
                && UnwrapGroup(sequence.Elements[1]) is AbnfReference reference
                && _rules.TryGetValue(reference.Name, out var target) && ReferenceEquals(target, rule)
                && GetFixedTerminal(second) is { } ending) {
                return (prefix, ending);
            }

            return null;
        }

        /// <summary>リテラルまたは文法解析で作った数値式から、照合に必要なバイト数を取得します。</summary>
        private static FixedTerminal? GetFixedTerminal(AbnfExpression expression) => UnwrapGroup(expression) switch {
            AbnfLiteral literal => new FixedTerminal(literal, literal.Value.Length),
            AbnfNumeric { Values: AbnfNumeric.ParsedValues } numeric => new FixedTerminal(numeric, numeric.Width),
            _ => null
        };

        /// <summary>固定幅の終端式を取得し、規則参照なら一致結果に残す参照先の規則も返します。</summary>
        private FixedChoice? GetFixedChoice(AbnfExpression expression)
        {
            // 終端式が直接書かれている場合は、結果に残す参照先がないため null とします。
            Rule? referenced = null;
            
            // 丸括弧を外し、規則参照なら参照先の右辺が一つの式に定まることを確認します。
            expression = UnwrapGroup(expression);
            if (expression is AbnfReference reference) {
                if (!_rules.TryGetValue(reference.Name, out referenced) || referenced.Alternatives.Count != 1) {
                    return null;
                }
                expression = referenced.Alternatives[0];
            }

            return GetFixedTerminal(expression) is { } terminal ? new FixedChoice(terminal, referenced) : null;
        }

        /// <summary>指定位置に固定幅の終端式が一致するか調べます。</summary>
        private bool MatchesFixedTerminal(FixedTerminal terminal, int offset) =>
            terminal.Expression is AbnfLiteral literal
                ? MatchesLiteral(literal, offset)
                : MatchNumeric((AbnfNumeric)terminal.Expression, offset).Length > 0;

        /// <summary>指定区間の長さから右再帰の深さを求め、その深さの一致結果を組み立てます。</summary>
        /// <param name="rule">右再帰する規則。</param>
        /// <param name="shape">各段で消費する接頭部と、再帰を終える終端式。</param>
        /// <param name="end">照合区間の直後のバイト位置。</param>
        /// <param name="start">照合区間の先頭のバイト位置。</param>
        /// <returns>区間全体に一致した結果。不一致の場合は null。</returns>
        private AbnfByteMatch? MatchFixedRightRecursion(Rule rule, (FixedTerminal Prefix, FixedTerminal Ending) shape, int end, int start = 0)
        {
            // 末端の幅を除いた部分が接頭部の整数回分になることと、末端の一致を確認します。
            var terminalOffset = end - shape.Ending.Width;
            var width = shape.Prefix.Width;
            if (terminalOffset < start || (terminalOffset - start) % width != 0 || !MatchesFixedTerminal(shape.Ending, terminalOffset)) {
                return null;
            }

            // 区間の先頭から接頭部を一つずつ照合します。
            for (var offset = start; offset < terminalOffset; offset += width) {
                if (!MatchesFixedTerminal(shape.Prefix, offset)) {
                    return null;
                }
            }

            // 末端の一致を最も深い子とし、接頭部一つ分ずつ開始位置を戻して親ノードを作ります。
            var match = new AbnfByteMatch(_source, rule.Name, terminalOffset, shape.Ending.Width, AbnfByteMatchList.Empty);
            for (var offset = terminalOffset - width; offset >= start; offset -= width) {
                match = new AbnfByteMatch(_source, rule.Name, offset, end - offset, AbnfByteMatchList.FromOwnedArray(new[] { match }));
            }
            return match;
        }

        /// <summary>規則の右辺が上限付き反復だけの場合に、その反復式を返します。</summary>
        private static AbnfRepetition? GetBoundedRepetition(Rule rule) =>
            rule.Alternatives.Count == 1 && UnwrapGroup(rule.Alternatives[0]) is AbnfRepetition { Maximum: not null } repetition
                ? repetition : null;

        /// <summary>固定幅の選択肢からなる上限付き反復を、指定区間全体に対して照合します。</summary>
        /// <param name="root">一致結果の根となる規則。</param>
        /// <param name="repetition">上限が指定された反復式。</param>
        /// <param name="start">照合を開始するバイト位置。</param>
        /// <param name="end">照合区間の直後のバイト位置。</param>
        /// <param name="match">区間全体に一致した結果。不一致または判定できない場合は null。</param>
        /// <param name="surrounding">反復と規則参照を共有するか調べるための前後の固定幅要素。</param>
        /// <returns>区間全体の一致または不一致を判定できた場合は true、通常の照合が必要な場合は false。</returns>
        private bool TryMatchBoundedRange(
            Rule root, AbnfRepetition repetition, int start, int end,
            out AbnfByteMatch? match, FixedChoice[]? surrounding = null)
        {
            match = null;
            var maximum = repetition.Maximum!.Value;
            var length = end - start;
            var element = UnwrapGroup(repetition.Element);
            IReadOnlyList<AbnfExpression> choices = element is AbnfAlternation alternation ? alternation.Alternatives : [element];
            FixedTerminal widest = default;
            Rule? widestRule = null;
            var unique = false;
            var hasReferences = false;
            var fixedChoices = new FixedChoice[choices.Count];
            // 各選択肢の幅を確認し、規則参照の有無と、最大幅の選択肢が一つだけかどうかを記録します。
            for (var index = 0; index < choices.Count; index++) {
                if (GetFixedChoice(choices[index]) is not { } choice) {
                    return false;
                }
                fixedChoices[index] = choice;
                var (terminal, referenced) = choice;
                hasReferences |= referenced is not null;
                
                // 前後の式と反復が同じ規則状態を共有し得る場合は、通常の評価順を使います。
                if (referenced is not null && surrounding is not null
                    && surrounding.Any(part => ReferenceEquals(part.Rule, referenced)))
                    return false;

                // 最大幅を更新したらその選択肢を記録し、同じ幅の候補があれば最長の選択肢は一意でないと記録します。
                if (terminal.Width > widest.Width) {
                    widest = terminal;
                    widestRule = referenced;
                    unique = true;
                }
                else if (terminal.Width == widest.Width) {
                    unique = false;
                }
            }

            // 入力を消費する選択肢がない場合や、反復回数の下限が上限を超える場合は通常の照合に委ねます。
            if (widest.Width == 0 || repetition.Minimum > maximum) {
                return false;
            }

            // 上限回数だけ最大幅の要素を繰り返しても区間を埋められなければ、不一致と確定します。
            var maximumLength = maximum * widest.Width;
            if (maximumLength < length) {
                return true;
            }

            // 最長の選択肢が一つだけで、区間長が消費可能な最大バイト数と等しいか確認します。
            if (unique && maximumLength == length) {
                // この場合、上限回数まで毎回その選択肢を使う経路だけを検証します。
                match = MatchSaturatedRepetition(root, widest, widestRule, start, end);
                return true;
            }

            // 規則参照を含む場合は、参照先の評価を予約しながら到達可能な位置を探索します。
            if (hasReferences) {
                // 規則参照を含む探索では、毎回入力が進むことを前提とするため、幅 0 の選択肢があれば通常の照合に戻します。
                if (fixedChoices.Any(choice => choice.Terminal.Width == 0)) {
                    return false;
                }
                match = MatchBoundedRangeWithReferences(root, repetition, fixedChoices, widest.Width, start, end);
                return true;
            }

            // 規則参照がない場合は、残りの反復で指定区間の末尾に届かない候補を探索から除きます。
            foreach (var path in MatchBoundedOrDependentRepetition(
                repetition, start, new RuleState(root, start), stable: true, maximumElementWidth: widest.Width, requiredEnd: end)) {
                if (path.End == end) {
                    match = new AbnfByteMatch(_source, root.Name, start, end - start, AbnfByteMatchList.Empty);
                    break;
                }
            }
            return true;
        }

        /// <summary>参照先を評価し、指定した終了位置へ到達する反復経路のうち最初の一致を返します。</summary>
        private AbnfByteMatch? MatchBoundedRangeWithReferences(
            Rule rule, AbnfRepetition repetition, FixedChoice[] choices, int maximumWidth, int start, int end)
        {
            var root = GetState(rule, start);
            var search = new BoundedSearch(start);
            
            // 各要素が入力を進めるため、入力長を超える回数の反復はありません。
            var maximum = (int)System.Numerics.BigInteger.Min(repetition.Maximum!.Value, _source.Length - start);
            while (_pending.Count > 0) {
                var state = _pending.Dequeue();
                state.IsQueued = false;
                // 反復の起点以外は通常どおり評価し、新しい一致を起点に通知します。
                if (!ReferenceEquals(state, root)) {
                    Evaluate(state);
                    continue;
                }

                // 指定の終了位置に到達するまでは、参照先の評価を進めます。
                if (!ScheduleBoundedChoices(root, choices, maximum, search, end))
                    continue;

                // 参照先を従来と同じ順序で予約してから、末尾に届く経路だけを照合します。
                foreach (var path in MatchBoundedOrDependentRepetition(
                    repetition, start, root, stable: true, maximumElementWidth: maximumWidth, requiredEnd: end)) {
                    if (path.End == end) {
                        return new AbnfByteMatch(_source, rule.Name, start, end - start,
                            path.Children is { } children ? AbnfByteMatchList.FromOwnedArray(children.ToArray()) : AbnfByteMatchList.Empty);
                    }
                }
            }
            return null;
        }

        /// <summary>変更された位置以降の探索を再開し、到達可能な位置の規則参照を評価待ちにします。</summary>
        /// <returns>探索中に指定の終了位置へ到達した場合は true。反復回数の下限は後続の照合で確認します。</returns>
        private bool ScheduleBoundedChoices(
            RuleState root, FixedChoice[] choices, int maximum, BoundedSearch search, int requiredEnd)
        {
            var steps = search.Steps;
            var firstChanged = search.FirstChanged;
            if (firstChanged < steps.Count) {
                // 幅優先の探索順を保つため、変化した位置より後に発見した経路だけ再構築します。
                var retained = firstChanged == 0 ? 1 : steps[firstChanged - 1].DiscoveredCount;
                for (var index = retained; index < steps.Count; index++) {
                    search.Seen.Remove(steps[index].Offset);
                }
                steps.RemoveRange(retained, steps.Count - retained);

                // 変更位置から幅優先で展開し、次の巻き戻しに備えて各段階の発見済み件数を保存します。
                for (var index = firstChanged; index < steps.Count; index++) {
                    var step = steps[index];
                    if (step.Count < maximum) {
                        ScheduleBoundedStep(root, choices, search, step, index);
                    }
                    steps[index] = step with { DiscoveredCount = steps.Count };
                }
                search.FirstChanged = steps.Count;
            }

            return search.Seen.Contains(requiredEnd);
        }

        /// <summary>一つの到達位置から次の反復候補を調べ、参照先の一致が増えたときの再開位置を登録します。</summary>
        private void ScheduleBoundedStep(
            RuleState root, FixedChoice[] choices, BoundedSearch search, BoundedSearchStep step, int index)
        {
            var offset = step.Offset;

            // 同じ位置への最短経路で、後続の参照先はすべて予約できます。
            foreach (var (terminal, referenced) in choices) {
                if (referenced is null) {
                    // 直接書かれた終端式が残りの入力に収まり、一致した場合だけ次の位置と反復回数を記録します。
                    if (terminal.Width <= _source.Length - offset && MatchesFixedTerminal(terminal, offset)) {
                        search.Add(offset + terminal.Width, step.Count + 1);
                    }
                }
                else {
                    // 参照先の更新通知を登録し、現時点で判明している終了位置を探索に追加します。
                    var target = GetState(referenced, offset);
                    ObserveMatches(target, root, search, () => search.MarkChanged(index, offset));
                    foreach (var end in target.MatchEnds) {
                        search.Add(end, step.Count + 1);
                    }
                }
            }
        }

        /// <summary>反復の上限まで最長の選択肢を使う経路が、指定区間に一致するか調べます。</summary>
        private AbnfByteMatch? MatchSaturatedRepetition(Rule root, FixedTerminal terminal, Rule? referenced, int start, int end)
        {
            // 指定区間を最大幅ずつ進み、各位置で最長の選択肢が一致することを確認します。
            var width = terminal.Width;
            for (var offset = start; offset < end; offset += width) {
                if (!MatchesFixedTerminal(terminal, offset))
                    return null;
            }

            // 終端式を直接繰り返す場合は子を作らず、規則参照の場合だけ反復ごとの一致結果を残します。
            if (referenced is null) {
                return new AbnfByteMatch(_source, root.Name, start, end - start, AbnfByteMatchList.Empty);
            }

            // 規則参照の一致結果を、反復ごとに子として並べます。
            var children = new AbnfByteMatch[(end - start) / width];
            for (var index = 0; index < children.Length; index++) {
                children[index] = new AbnfByteMatch(_source, referenced.Name, start + index * width, width, AbnfByteMatchList.Empty);
            }
            return new AbnfByteMatch(_source, root.Name, start, end - start, AbnfByteMatchList.FromOwnedArray(children));
        }

        /// <summary>連結内で照合区間を絞る要素の位置、照合方法、直接記述と省略の有無を保持します。</summary>
        private readonly record struct SequenceField(
            int Index, Rule Rule, AbnfRepetition? Repetition, (FixedTerminal Prefix, FixedTerminal Ending)? Recursion,
            bool IsInline, bool IsOptional);

        /// <summary>終端式と、一致したときに消費するバイト数を表します。</summary>
        private readonly record struct FixedTerminal(AbnfExpression Expression, int Width);

        /// <summary>固定幅の終端式と、規則参照を介している場合の参照先を表します。</summary>
        private readonly record struct FixedChoice(FixedTerminal Terminal, Rule? Rule);

        /// <summary>到達位置、到達に要した反復回数、この位置の展開直後に発見済みの位置の総数を保持します。</summary>
        private readonly record struct BoundedSearchStep(int Offset, int Count, int DiscoveredCount = 0);

        /// <summary>上限付き反復で規則参照を評価するため、幅優先の探索順と再開位置を管理します。</summary>
        private sealed class BoundedSearch(int offset)
        {
            /// <summary>反復開始位置を先頭に、到達した位置を発見順に保持します。</summary>
            public List<BoundedSearchStep> Steps { get; } = [new BoundedSearchStep(offset, 0)];
            /// <summary>同じ位置を重複して探索しないための到達済み位置の集合です。</summary>
            public HashSet<int> Seen { get; } = [offset];
            /// <summary>再展開が必要な最初のインデックスです。変更がなければ探索位置の総数と一致します。</summary>
            public int FirstChanged { get; set; }

            /// <summary>まだ発見していない終了位置を、到達までの反復回数とともに記録します。</summary>
            public void Add(int nextOffset, int count)
            {
                if (Seen.Add(nextOffset)) { 
                    Steps.Add(new BoundedSearchStep(nextOffset, count));
                }
            }

            /// <summary>記録済みの探索位置に対する通知を受け、再探索が必要な最初の位置を更新します。</summary>
            public void MarkChanged(int index, int offset)
            {
                // 巻き戻しで削除された位置や、同じインデックスが別の位置に割り当てられた場合の通知は無視します。
                if (index < Steps.Count && Steps[index].Offset == offset) {
                    FirstChanged = Math.Min(FirstChanged, index);
                }
            }
        }
    }
}
