using Abnf;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class AbnfByteMatchListTests
    {
        [Fact]
        public void Constructor_SourceArrayChanged_PreservesOriginalChild()
        {
            var child = new AbnfByteMatch(default, "first", 0, 0, AbnfByteMatchList.Empty);
            var source = new[] { child };
            var list = new AbnfByteMatchList(source);
            source[0] = new AbnfByteMatch(default, "second", 0, 0, AbnfByteMatchList.Empty);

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
            Assert.Empty(AbnfByteMatchList.Empty);
            Assert.Equal(new[] { 0, 1, 2 }, root.Children.Select(child => child.Offset));
            Assert.All(root.Children, child => Assert.Same(AbnfByteMatchList.Empty, child.Children));
        }
    }
}
