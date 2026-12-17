using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class MermaidDocumentTests
    {
        [Fact]
        public void Compose_DirectiveDelimiterInString_PreservesValueAndCode()
        {
            var document = new MermaidDocument("graph LR\nA-->B", """{"themeVariables":{"fontFamily":"日本語 }%% 100%"}}""");
            string saved = document.Compose();
            Assert.Equal(saved.IndexOf("}%%", StringComparison.Ordinal), saved.LastIndexOf("}%%", StringComparison.Ordinal));

            var reopened = MermaidDocument.Parse(saved);
            using var settings = System.Text.Json.JsonDocument.Parse(reopened.Settings);
            Assert.Equal("日本語 }%% 100%", settings.RootElement.GetProperty("themeVariables").GetProperty("fontFamily").GetString());
            Assert.Equal(document.Code, reopened.Code);
        }

        [Fact]
        public void Parse_MultilineInitAfterFrontMatter_PreservesHeaderAndLineEndings()
        {
            const string header = "---\r\ntitle: 申請\r\n---\r\n";
            const string code = "flowchart LR\r\nA --> B\r\n";
            var document = MermaidDocument.Parse(header + "%%{init: {\r\n  \"theme\": \"dark\"\r\n}}%%\r\n" + code);

            Assert.Equal(header + code, document.Code);
            Assert.Equal(header + "%%{init: {\"theme\":\"dark\"}}%%\r\n" + code, document.Compose());
        }

        [Fact]
        public void Parse_NonJsonDirective_KeepsOriginalSource()
        {
            const string source = "%%{init: {'theme': 'dark'}}%%\ngraph TD";
            Assert.Equal(new MermaidDocument(source, "{}"), MermaidDocument.Parse(source));
        }

        [Fact]
        public void Compose_MalformedJson_ReportsOneBasedLineNumber()
        {
            var document = new MermaidDocument("graph TD", "{\n  \"theme\": \"dark\",\n  invalid\n}");
            var error = Assert.Throws<FormatException>(() => document.Compose());
            Assert.Contains("3 行目", error.Message);
        }

        [Theory]
        [InlineData("graph TD")]
        [InlineData("---\nconfig:\n  theme: dark\n---\nflowchart LR\nA --> B")]
        [InlineData("%%{init: {'theme': 'dark'}}%%\ngraph TD")]
        public void Compose_NoEditorSettings_PreservesOriginalSource(string source)
        {
            var document = MermaidDocument.Parse(source);

            Assert.Equal("{}", document.Settings);
            Assert.Equal(source, document.Compose());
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
