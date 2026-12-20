using Ebnf;

namespace Bnf;

public abstract partial class BnfByteParser
{
    private sealed partial class MatchSession
    {
        // 参照元が再評価されても、同じ位置からの除外結果は変わりません。
        private Dictionary<EbnfExceptionExpression, Dictionary<int, HashSet<int>>?>? _excludedEnds;

        /// <summary>左辺の経路のうち、右辺が同じ開始位置と終了位置に一致しないものだけを返します。</summary>
        private IEnumerable<Path> MatchException(
            EbnfExceptionExpression expression, int offset, RuleState caller, Action<RuleState>? observeReference)
        {
            var cache = _excludedEnds ??= [];
            if (!cache.TryGetValue(expression, out var byOffset))
            {
                byOffset = [];
            }
            else if (byOffset is null)
            {
                // 解析後に別の規則を組み合わせた場合も、除外側の循環を検出します。
                throw new InvalidOperationException(BnfMessages.Get("RecursiveExclusion"));
            }

            if (!byOffset.TryGetValue(offset, out var excluded))
            {
                // 除外側が規則を参照する場合も、候補が確定してから左辺を登録します。
                // 評価キューと最遠一致位置は呼び出し元から分離します。
                // 入れ子の除外式とはキャッシュだけを共有し、計算中の式には null を設定します。
                cache[expression] = null;
                var session = new MatchSession(_parser, _source) { _excludedEnds = cache };
                excluded = session.CollectEnds(expression.Excluded, offset);
                byOffset.Add(offset, excluded);
                cache[expression] = byOffset;
            }

            // 子規則の一致結果と列挙順は左辺から引き継ぎます。
            return Match(expression.Included, offset, caller, observeReference)
                .Where(path => !excluded.Contains(path.End));
        }

        /// <summary>除外式を一時的な規則として評価し、到達したすべての終了位置を取得します。</summary>
        private HashSet<int> CollectEnds(BnfExpression expression, int offset)
        {
            var root = new RuleState(new Rule(string.Empty, [expression]), offset);
            Schedule(root);

            // 入力末尾まで一致しても、より短い一致が残っているので評価を続けます。
            while (_pending.Count > 0)
            {
                var state = _pending.Dequeue();
                state.IsQueued = false;
                Evaluate(state);
            }
            var ends = new HashSet<int>();
            for (int i = 0; i < root.MatchCount; i++)
            {
                ends.Add(root.EndAt(i));
            }
            return ends;
        }
    }
}
