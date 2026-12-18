using System.Text.Json;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class SettingsCompletionTests
    {
        [Theory]
        [InlineData("{th|}", "theme", "{\"theme\": \"default\"}")]
        [InlineData("{\"the|me\":\"dark\"}", "theme", "{\"theme\":\"dark\"}")]
        [InlineData("{\"theme\":\"da|\"}", "dark", "{\"theme\":\"dark\"}")]
        [InlineData("{\"theme\":|}", "forest", "{\"theme\":\"forest\"}")]
        [InlineData("{\"themeVariables\":{\"pri|}}", "primaryColor", "{\"themeVariables\":{\"primaryColor\": \"#DBEAFE\"}}")]
        [InlineData("{\"sequence\":{\"showSequenceNumbers\":tr|}}", "true", "{\"sequence\":{\"showSequenceNumbers\":true}}")]
        [InlineData("{\"flowchart\":{\"nodeSpacing\":|}}", "80", "{\"flowchart\":{\"nodeSpacing\":80}}")]
        [InlineData("{\"sequence\":{}, fl|}", "flowchart", "{\"sequence\":{}, \"flowchart\": {}}")]
        public void FindSettings_EditingJson_InsertsTypedValue(string input, string keyword, string expected)
        {
            int caret = input.IndexOf('|');
            string source = input.Remove(caret, 1);
            var result = KeywordCompletion.FindSettings(source, caret, false);
            Assert.NotNull(result);
            Assert.Contains(keyword, result.Items);
            string actual = source.Remove(result.Start, result.Length).Insert(result.Start, result.InsertionText(keyword, source));
            Assert.Equal(expected, actual);
            using var parsed = JsonDocument.Parse(actual);
        }

        [Fact]
        public void FindSettings_SelectedTheme_ReplacesExistingValue()
        {
            const string source = "{\"theme\": \"default\"}";
            int start = source.IndexOf("default", StringComparison.Ordinal);
            var result = KeywordCompletion.FindSettings(source, start, true, 7);
            Assert.NotNull(result);
            Assert.Equal("\"default\"", source.Substring(result.Start, result.Length));
            Assert.Equal("\"dark\"", result.InsertionText("dark", source));
        }

        [Fact]
        public void FindSettings_ManualInsideFlowchart_OnlyShowsFlowchartKeys()
        {
            const string source = "{\"theme\":\"dark\", \"flowchart\": {\r\n    ";
            var result = KeywordCompletion.FindSettings(source, source.Length, true);
            Assert.NotNull(result);
            Assert.Contains("curve", result.Items);
            Assert.DoesNotContain("theme", result.Items);
        }

        [Theory]
        [InlineData("{\"unknown\": ")]
        [InlineData("{\"theme\": [")]
        [InlineData("{bad, ")]
        public void FindSettings_UnsupportedContext_DoesNotSuggest(string source)
        {
            Assert.Null(KeywordCompletion.FindSettings(source, source.Length, true));
        }
    }
}
