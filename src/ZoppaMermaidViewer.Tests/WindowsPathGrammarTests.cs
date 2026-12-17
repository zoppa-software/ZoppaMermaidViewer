using Abnf;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class WindowsPathGrammarTests
    {
        private static readonly AbnfByteParser Parser = new(AbnfParser.Parse(WindowsPathGrammar.Rules));

        [Fact]
        public void FileNameChar_AllAscii_MatchesWindowsFileNameCharacters()
        {
            for (byte b = 0; b < 128; b++)
            {
                bool allowed = !Path.GetInvalidFileNameChars().Contains((char)b);
                Assert.Equal(allowed, Parser.Parse("file-name-char", new byte[] { b }) != null);
            }
        }

        [Theory]
        [InlineData("file-name", "設計 図😀.mmd", true)]
        [InlineData("file-name", "a\0b", false)]
        [InlineData("file-name", "", false)]
        [InlineData("file-name-char", "é", true)]
        [InlineData("file-name-char", "図", true)]
        [InlineData("file-name-char", "😀", true)]
        [InlineData("file-name-char", "図形", false)]
        [InlineData("path-separator", "/", true)]
        [InlineData("path-separator", "\\", true)]
        [InlineData("drive-prefix", "C:", true)]
        [InlineData("drive-prefix", "1:", false)]
        public void Parse_CommandArgument_MatchesRule(string rule, string input, bool expected)
        {
            Assert.Equal(expected, AbnfCommandParser.Parse(WindowsPathGrammar.Rules, rule, [input]) != null);
        }

        [Theory]
        [InlineData("C0AF")]
        [InlineData("EDA080")]
        [InlineData("F4908080")]
        [InlineData("E381")]
        public void FileNameChar_InvalidUtf8_RejectsInput(string hex)
        {
            Assert.Null(Parser.Parse("file-name-char", Convert.FromHexString(hex)));
        }
    }
}
