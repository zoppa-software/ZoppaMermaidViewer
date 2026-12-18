using Abnf;
using System.Text;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class AbnfPatternTests
    {
        private const string Grammar = """
            version = %s"v" component 1*2("." component) ["-" tag]
            component = "0" / (%x31-39 *DIGIT)
            tag = ALPHA *(ALPHA / DIGIT / "-")

            color = "#" (3HEXDIG / 6HEXDIG)
            field = 1*ALPHA ":" LWSP 1*VCHAR CRLF
            quoted = DQUOTE *(%x20-21 / %x23-5B / %x5D-7E / escaped) DQUOTE
            escaped = %x5C (DQUOTE / %x5C)

            group = "(" *(ALPHA / group) ")"
            format = %i"svg"
            FORMAT =/ %s"PNG"
            """;

        [Theory]
        [InlineData("version", "v0.1", true)]
        [InlineData("version", "v12.0.30-rc1", true)]
        [InlineData("version", "V1.2", false)]
        [InlineData("version", "v1", false)]
        [InlineData("version", "v1.2.3.4", false)]
        [InlineData("version", "v1.02", false)]
        [InlineData("version", "v1.2-", false)]
        [InlineData("color", "#f0A", true)]
        [InlineData("color", "#09aBcF", true)]
        [InlineData("color", "#1234", false)]
        [InlineData("color", "#12G", false)]
        [InlineData("field", "Name:value\r\n", true)]
        [InlineData("field", "Name:\r\n\tvalue\r\n", true)]
        [InlineData("field", "Name:\r\nvalue\r\n", false)]
        [InlineData("field", "Name: value\n", false)]
        [InlineData("quoted", "\"\"", true)]
        [InlineData("quoted", "\"a\\\"b\\\\c\"", true)]
        [InlineData("quoted", "\"a\\q\"", false)]
        [InlineData("quoted", "\"a\nb\"", false)]
        [InlineData("group", "(a(b()c)(d))", true)]
        [InlineData("group", "((a)", false)]
        [InlineData("group", "(a))", false)]
        [InlineData("format", "SvG", true)]
        [InlineData("format", "PNG", true)]
        [InlineData("format", "png", false)]
        public void Parse_CompositePattern_RequiresCompleteMatch(string rule, string input, bool expected)
        {
            var parser = new AbnfByteParser(AbnfParser.Parse(Grammar));
            var match = parser.Parse(rule, Encoding.UTF8.GetBytes(input));

            Assert.Equal(expected, match != null);
            if (match != null)
            {
                Assert.Equal(input, match.Value);
            }
        }

        [Fact]
        public void Parse_Version_CapturesComponentsInOrder()
        {
            var parser = new AbnfByteParser(AbnfParser.Parse(Grammar));
            var match = parser.Parse("version", Encoding.UTF8.GetBytes("v12.0.30-rc1"));

            Assert.NotNull(match);
            Assert.Equal(new[] { "12", "0", "30" }, match[">component"].Select(part => part.Value));
            Assert.Equal("rc1", Assert.Single(match[">tag"]).Value);
        }

        [Theory]
        [InlineData("%d18446744073709551616")]
        [InlineData("%x00-10000000000000000")]
        [InlineData("%x01.10000000000000000")]
        public void Parse_NumericOverflow_RejectsGrammar(string expression)
        {
            Assert.Throws<AbnfParseException>(() => AbnfParser.Parse($"root = {expression}"));
        }
    }
}
