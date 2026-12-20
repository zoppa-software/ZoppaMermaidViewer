using Abnf;
using Ebnf;
using Xunit;

namespace Bnf.Tests
{
    public class TerminalStateTests
    {
        [Fact]
        public void Parse_ByteChoicesAndIncrementalRules_MatchExactlyAllowedBytes()
        {
            var parser = new AbnfByteParser(AbnfParser.Parse("""
                root = token %x21
                token = %x00 / %x30-39 / %s"A" / "b"
                token =/ %x80-FF
                """));
            for (int i = 0; i <= 255; i++)
            {
                byte[] input = [(byte)i, 0x21];
                bool allowed = i is 0 or >= 0x30 and <= 0x39 or 'A' or 'b' or 'B' or >= 0x80;
                var match = parser.Parse("root", input, out int offset);
                Assert.Equal(allowed, match != null);
                Assert.Equal(allowed ? 2 : 0, offset);
                Assert.Equal(allowed, parser.Parse("root", input) != null);
                if (match != null)
                {
                    Assert.Equal("token", Assert.Single(match.Children).RuleName);
                }
            }
        }

        [Theory]
        [InlineData("A!", true, 2)]
        [InlineData("a!", false, 0)]
        [InlineData("z", false, 1)]
        [InlineData("猫!", true, 4)]
        [InlineData("猫?", false, 3)]
        [InlineData("", false, 0)]
        public void Parse_EbnfTerminalChoices_PreserveCaseAndUtf8Offsets(string text, bool valid, int expected)
        {
            var parser = new EbnfByteParser(EbnfParser.Parse(
                "root = (letter | word), '!'; letter = 'A' | 'z'; word = '猫';"));
            var result = parser.Parse("root", System.Text.Encoding.UTF8.GetBytes(text), out int offset);
            Assert.Equal(valid, result != null);
            Assert.Equal(expected, offset);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Parse_SharedAmbiguousRule_PreservesAllCandidatesAndDependents(bool ebnf)
        {
            BnfByteParser parser = ebnf
                ? new EbnfByteParser(EbnfParser.Parse(
                    "root = x | y | z; x = part, '1'; y = part, '2'; z = part, '3'; part = '' | 'a' | 'ab';"))
                : new AbnfByteParser(AbnfParser.Parse("""
                    root = x / y / z
                    x = part "1"
                    y = part "2"
                    z = part "3"
                    part = "" / "a" / "ab"
                    """));
            foreach (string prefix in new[] { "", "a", "ab" })
            {
                foreach (string suffix in new[] { "1", "2", "3" })
                {
                    var match = parser.Parse("root", prefix + suffix);
                    Assert.NotNull(match);
                    Assert.Equal(prefix, Assert.Single(match["part"]).Value);
                }
                Assert.Null(parser.Parse("root", prefix + "4"));
            }
        }
    }
}
