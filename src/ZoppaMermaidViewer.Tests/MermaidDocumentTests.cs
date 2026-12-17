using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class MermaidDocumentTests
    {
        [Fact]
        public void Compose_PlainCode_AddsDefaultTheme()
        {
            var document = MermaidDocument.Parse("graph TD");
            Assert.Equal("{\r\n  \"theme\": \"default\"\r\n}", document.Settings);
            Assert.Equal("%%{init: {\"theme\":\"default\"}}%%\r\ngraph TD", document.Compose());
        }

        [Theory]
        [InlineData("flowchart TD\nA-->B")]
        [InlineData("---\ntitle: Test\n---\nflowchart TD\nA-->B")]
        public void Parse_SavedDiagram_RestoresCodeAndSettingsWithoutDuplication(string code)
        {
            var document = new MermaidDocument(code, """{"theme":"dark","flowchart":{"curve":"linear"}}""");
            string saved = document.Compose();
            var reopened = MermaidDocument.Parse(saved);
            Assert.Equal(code, reopened.Code);
            Assert.Equal(saved, reopened.Compose());
            Assert.StartsWith(code.StartsWith("---") ? "---" : "%%{init:", saved);
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("null")]
        public void Compose_InvalidSettings_RejectsInput(string settings)
        {
            Assert.Throws<FormatException>(() => new MermaidDocument("graph TD", settings).Compose());
        }
    }
}
