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
        [InlineData(">", 0, 4, 5)]
        [InlineData("item", 0, 2, 5)]
        [InlineData("^ITEM", 0, 2, 3, 5)]
        [InlineData("$item", 0, 1, 2, 5)]
        [InlineData("*TeM", 0, 1, 2, 3, 5)]
        [InlineData(">^item: 1..3", 5)]
        [InlineData("item: 1..2", 2)]
        [InlineData("item: ..2", 0, 2)]
        [InlineData("item: 1..", 2, 5)]
        [InlineData(":2..4", 2, 3)]
        public void FindByRuleName_Query_ReturnsMatchingOffsets(string query, params int[] expected)
        {
            var result = AbnfByteMatchList.FindByRuleName(Source, query);
            Assert.Equal(expected, result.Select(match => match.Offset));
        }

        [Theory]
        [InlineData("missing")]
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
        public void FindByRuleName_InvalidRange_ThrowsFormatException(string query)
        {
            Assert.Throws<FormatException>(() => AbnfByteMatchList.FindByRuleName(Source, query));
        }
    }
}
