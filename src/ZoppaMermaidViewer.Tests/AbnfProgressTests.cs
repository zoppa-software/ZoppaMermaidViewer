using Abnf;
using System.Text;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class AbnfProgressTests
    {
        [Theory]
        [InlineData("\"abc\"", "x", 0)]
        [InlineData("\"abc\"", "Ab", 2)]
        [InlineData("\"abc\"", "abc!", 3)]
        [InlineData("\"abcd\" / \"ax\"", "abc!", 3)]
        [InlineData("%x61.62.63", "ab!", 2)]
        [InlineData("2*3DIGIT", "12x4", 2)]
        [InlineData("\"a\" 1*DIGIT \"end\"", "a12en", 5)]
        [InlineData("\"a\" 1*DIGIT \"end\"", "x12end", 0)]
        [InlineData("root \"+\" DIGIT / DIGIT", "1+2+?", 4)]
        public void Parse_Mismatch_ReturnsFurthestByteOffset(string expression, string input, int expected)
        {
            var parser = new AbnfByteParser(AbnfParser.Parse($"root = {expression}"));
            var bytes = Encoding.UTF8.GetBytes(input);

            Assert.Null(parser.Parse("root", bytes, out int offset));
            Assert.Equal(expected, offset);
            Assert.Null(parser.Parse("root", bytes));
        }
    }
}
