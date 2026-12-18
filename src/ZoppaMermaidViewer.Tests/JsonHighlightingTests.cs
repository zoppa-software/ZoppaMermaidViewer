using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class JsonHighlightingTests
    {
        [Fact]
        public void Scan_DefaultSettings_DistinguishesKeyAndValue()
        {
            var tokens = JsonHighlighting.Scan(MermaidDocument.DefaultSettings)[1];
            Assert.Equal(new Highlight(4, 7, TokenKind.Keyword), tokens[0]);
            Assert.Equal(new Highlight(13, 9, TokenKind.String), tokens[1]);
        }

        [Fact]
        public void Scan_IncompleteArray_RecognizesEscapesAndTypedValues()
        {
            var tokens = JsonHighlighting.Scan("""["a\"true", -2.1e+3, true, false, null, "入力中""")[0];
            Assert.Equal(new[] { TokenKind.String, TokenKind.Number, TokenKind.Constant,
                TokenKind.Constant, TokenKind.Constant, TokenKind.String }, tokens.Select(token => token.Kind));
        }
    }
}
