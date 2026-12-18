using Abnf;
using System.Text;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    /// <summary>
    /// 行末コメントの扱いを確認します。RFC 5234 から意図的に外れて、非 ASCII 文字をコメントに許可しています。
    /// </summary>
    public class AbnfCommentTests
    {
        [Theory]
        [InlineData("root = %x61 ; ascii comment\n")]
        [InlineData("root = %x61 ; 日本語のコメント\n")]
        [InlineData("root = %x61 ; 日本語\r\nother = %x62\r\n")]
        [InlineData("root = %x61 ; a,b:c>d\nother = %x62\n")]
        [InlineData("root = %x61 ;\nother = %x62\n")]
        public void Parse_TrailingComment_PreservesRuleMatching(string grammar)
        {
            var rules = AbnfParser.Parse(grammar);

            Assert.Equal("root", rules[0].Name);
            var parser = new AbnfByteParser(rules);

            Assert.NotNull(parser.Parse("root", Encoding.UTF8.GetBytes("a")));
            Assert.Null(parser.Parse("root", Encoding.UTF8.GetBytes("b")));
        }
    }
}
