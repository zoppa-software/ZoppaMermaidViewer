using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class MermaidHighlightingTests
    {
        [Fact]
        public void Scan_Flowchart_ColorsLabelsWithoutNodeIdsOrDelimiters()
        {
            const string line = "A1[買い物] -->|はい| B2{購入?} --> C(完了)";
            var tokens = MermaidHighlighting.Scan("flowchart TD\n" + line)[1];
            Assert.All(tokens, token => Assert.Equal(TokenKind.String, token.Kind));
            Assert.Equal(new[] { "買い物", "はい", "購入?", "完了" },
                tokens.Select(token => line.Substring(token.Start, token.Length)));
        }

        [Fact]
        public void Scan_Pie_SeparatesQuotedNumbersFromValues()
        {
            const string line = "\"販売 2026\" : 12.5";
            var tokens = MermaidHighlighting.Scan("pie\n" + line + "\n%% \"販売\" 12.5");
            Assert.Equal(new Highlight(0, 9, TokenKind.String), tokens[1][0]);
            Assert.Equal(new Highlight(12, 4, TokenKind.Number), tokens[1][1]);
            Assert.Equal(TokenKind.Comment, Assert.Single(tokens[2]).Kind);
        }

        [Fact]
        public void Scan_Flowchart_DistinguishesLabelsFromKeywords()
        {
            var tokens = MermaidHighlighting.Scan("flowchart TD\r\n  subgraph Test\r\nA[flowchart] --> B\r\nend");
            Assert.Equal(new Highlight(0, 9, TokenKind.Keyword), tokens[0][0]);
            Assert.Equal(new Highlight(10, 2, TokenKind.Direction), tokens[0][1]);
            Assert.Equal(new Highlight(2, 8, TokenKind.Keyword), Assert.Single(tokens[1]));
            Assert.Equal(new Highlight(2, 9, TokenKind.String), Assert.Single(tokens[2]));
            Assert.Equal(new Highlight(0, 3, TokenKind.Keyword), Assert.Single(tokens[3]));
        }

        [Fact]
        public void Scan_SequenceDiagram_SkipsHeaderAndUsesDiagramContext()
        {
            var tokens = MermaidHighlighting.Scan("---\ntitle: Test\n---\n%%\tflowchart\nsequenceDiagram\nparticipant A\nsubgraph Test");
            Assert.Equal(3, tokens.Count);
            Assert.Equal(new Highlight(3, 9, TokenKind.Comment), tokens[3][1]);
            Assert.Equal(new Highlight(0, 11, TokenKind.Keyword), Assert.Single(tokens[5]));
            Assert.False(tokens.ContainsKey(6));
        }
    }
}
