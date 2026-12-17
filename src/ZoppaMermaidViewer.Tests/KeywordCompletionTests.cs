using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class KeywordCompletionTests
    {
        [Theory]
        [InlineData("Fl", "flowchart")]
        [InlineData("%% comment\r\nseq", "sequenceDiagram")]
        [InlineData("flowchart L", "LR")]
        [InlineData("graph TD\n  su", "subgraph")]
        [InlineData("---\ntitle: Test\n---\nsequenceDiagram\n\tpa", "participant")]
        [InlineData("classDiagram\nna", "namespace")]
        [InlineData("gantt\nda", "dateFormat")]
        public void Find_Prefix_SuggestsMatchingKeyword(string text, string expected)
        {
            var result = KeywordCompletion.Find(text, text.Length, false);
            Assert.NotNull(result);
            Assert.Contains(expected, result.Items);
        }

        [Theory]
        [InlineData("flowchart TD\n%% su")]
        [InlineData("graph LR\nA[su")]
        [InlineData("sequenceDiagram\nsu")]
        [InlineData("flowchart TD\nclass")]
        [InlineData("sequenceDiagram\npar")]
        [InlineData("f")]
        [InlineData("flowchart TD\n日本語")]
        public void Find_NonKeywordOrCompleteWord_SuppressesPopup(string text)
        {
            Assert.Null(KeywordCompletion.Find(text, text.Length, false));
        }

        [Fact]
        public void Find_ManualOnBlankLine_UsesDiagramContext()
        {
            const string text = "sequenceDiagram\r\n  ";
            var result = KeywordCompletion.Find(text, text.Length, true);
            Assert.NotNull(result);
            Assert.Contains("participant", result.Items);
            Assert.DoesNotContain("subgraph", result.Items);
        }

        [Fact]
        public void Find_InsideWord_ReplacesWholeWordOnly()
        {
            const string text = "  flowchrt TD";
            var result = KeywordCompletion.Find(text, 5, true);
            Assert.NotNull(result);
            Assert.Equal("  flowchart TD", text.Remove(result.Start, result.Length).Insert(result.Start, result.Items[0]));
        }
    }
}
