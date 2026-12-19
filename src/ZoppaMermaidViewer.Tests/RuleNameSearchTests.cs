using Abnf;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class RuleNameSearchTests
    {
        private static AbnfByteMatch Node(string name, int offset, params AbnfByteMatch[] children)
            => new(default, name, offset, 0,
                children.Length == 0 ? AbnfByteMatchList.Empty : new AbnfByteMatchList(children));

        private static readonly AbnfByteMatchList Source = new(new[] {
            Node("Item", 0, Node("subItem", 1, Node("ITEM", 2)), Node("item-end", 3)),
            Node("other", 4),
            Node("item", 5)
        });

        [Theory]
        [InlineData("", 0, 1, 2, 3, 4, 5)]
        [InlineData("> item", 0, 5)]
        [InlineData("item", 0, 2, 5)]
        [InlineData("^ITEM", 0, 2, 3, 5)]
        [InlineData("$item", 0, 1, 2, 5)]
        [InlineData("*TeM", 0, 1, 2, 3, 5)]
        [InlineData(">^item: 1..3", 5)]
        [InlineData("item: 1..2", 2)]
        [InlineData("item: ..2", 0, 2)]
        [InlineData("item: 1..", 2, 5)]
        [InlineData("item-end", 3)]
        [InlineData("item>subitem", 1)]
        [InlineData("> item>subitem", 1)]
        [InlineData("subitem>item", 2)]
        [InlineData("item:0..1>subitem", 1)]
        [InlineData("item:1..2>subitem")]
        [InlineData("item>missing")]
        public void FindByRuleName_Query_ReturnsMatchingOffsets(string query, params int[] expected)
        {
            var result = AbnfByteMatchList.FindByRuleName(Source, query);
            Assert.Equal(expected, result.Select(match => match.Offset));
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("item:0..0")]
        [InlineData("item:..0")]
        [InlineData("item>subitem:0..0")]
        [InlineData("item:2..2")]
        [InlineData("item:10..")]
        public void FindByRuleName_NoMatches_ReturnsSharedEmpty(string query)
        {
            Assert.Same(AbnfByteMatchList.Empty, AbnfByteMatchList.FindByRuleName(Source, query));
        }

        [Theory]
        [InlineData("item:2..1")]
        [InlineData("item:-1..")]
        [InlineData("item:..x")]
        [InlineData("item:1")]
        [InlineData(">")]
        [InlineData("^")]
        [InlineData(":2..4")]
        [InlineData("item>")]
        [InlineData("> > item")]
        [InlineData("item name:")]
        [InlineData("item name")]
        [InlineData("item name>child")]
        [InlineData("item!")]
        [InlineData("item_x")]
        [InlineData("item.x")]
        [InlineData("1item")]
        [InlineData("-item")]
        public void FindByRuleName_InvalidQuery_ThrowsFormatException(string query)
        {
            Assert.Throws<FormatException>(() => AbnfByteMatchList.FindByRuleName(Source, query));
        }

        [Fact]
        public void FindByRuleName_ConcurrentCalls_MatchSequentialResults()
        {
            // 検索式の文法は共有パーサーで照合するため、並列に呼んでも結果が変わらないことを確認する
            var queries = new[] { "item", "item>subitem", "> item>subitem", "subitem>item", "^ITEM", "item:0..1>subitem", "" };
            var expected = queries
                .Select(query => AbnfByteMatchList.FindByRuleName(Source, query).Select(match => match.Offset).ToArray())
                .ToArray();

            var mismatches = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.For(0, 400, i => {
                var index = i % queries.Length;
                var actual = AbnfByteMatchList.FindByRuleName(Source, queries[index]).Select(match => match.Offset).ToArray();
                if (!actual.SequenceEqual(expected[index]))
                    mismatches.Add(queries[index]);
            });

            Assert.Empty(mismatches);
        }
    }
}
