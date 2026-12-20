using Abnf;
using Bnf;
using Xunit;

namespace Bnf.Tests
{
    public class BnfByteMatchListTests
    {
        [Fact]
        public void Constructor_SourceArrayChanged_PreservesOriginalChild()
        {
            var child = new BnfByteMatch(default, "first", 0, 0, BnfByteMatchList.Empty);
            var source = new[] { child };
            var list = new BnfByteMatchList(source);
            source[0] = new BnfByteMatch(default, "second", 0, 0, BnfByteMatchList.Empty);

            Assert.Same(child, Assert.Single(list));
        }

        [Theory]
        [InlineData("root = 3DIGIT")]
        [InlineData("root = 1*DIGIT")]
        public void Parse_Digits_PreservesOrderAndSharesEmptyChildren(string grammar)
        {
            var parser = new AbnfByteParser(AbnfParser.Parse(grammar));
            var root = parser.Parse("root", "123"u8.ToArray());

            Assert.NotNull(root);
            Assert.Empty(BnfByteMatchList.Empty);
            Assert.Equal(new[] { 0, 1, 2 }, root.Children.Select(child => child.Offset));
            Assert.All(root.Children, child => Assert.Same(BnfByteMatchList.Empty, child.Children));
        }
    }
}
