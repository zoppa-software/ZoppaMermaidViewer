using Bnf;
using Xunit;

namespace Bnf.Tests
{
    public class RuleNameSearchTests
    {
        private static BnfByteMatch Node(string name, int offset, params BnfByteMatch[] children)
            => new(default, name, offset, 0,
                children.Length == 0 ? BnfByteMatchList.Empty : new BnfByteMatchList(children));

        private static readonly BnfByteMatchList Source = new(new[] {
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
            var result = BnfByteMatchList.FindByRuleName(Source, query);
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
            Assert.Same(BnfByteMatchList.Empty, BnfByteMatchList.FindByRuleName(Source, query));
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
            Assert.Throws<FormatException>(() => BnfByteMatchList.FindByRuleName(Source, query));
        }

        [Fact]
        public void FindByRuleName_NullArguments_ThrowArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>("source", () => BnfByteMatchList.FindByRuleName(null!, "item"));
            Assert.Throws<ArgumentNullException>("query", () => BnfByteMatchList.FindByRuleName(Source, null!));
            Assert.ThrowsAny<ArgumentNullException>(() => new BnfByteMatchList(null!));
        }

        [Fact]
        public void FindByRuleName_ConcurrentCalls_MatchSequentialResults()
        {
            // �������̕��@�͋��L�p�[�T�[�ŏƍ����邽�߁A����ɌĂ�ł����ʂ��ς��Ȃ����Ƃ��m�F����
            var queries = new[] { "item", "item>subitem", "> item>subitem", "subitem>item", "^ITEM", "item:0..1>subitem", "" };
            var expected = queries
                .Select(query => BnfByteMatchList.FindByRuleName(Source, query).Select(match => match.Offset).ToArray())
                .ToArray();

            var mismatches = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.For(0, 400, i => {
                var index = i % queries.Length;
                var actual = BnfByteMatchList.FindByRuleName(Source, queries[index]).Select(match => match.Offset).ToArray();
                if (!actual.SequenceEqual(expected[index]))
                    mismatches.Add(queries[index]);
            });

            Assert.Empty(mismatches);
        }
    }
}
