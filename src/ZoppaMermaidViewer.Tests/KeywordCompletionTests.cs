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

        [Theory]
        [InlineData("flowchart TD\nid", false, "id{\"text\"}")]
        [InlineData("graph LR\nA ", true, "-.->")]
        [InlineData("flowchart TD\nA --", false, "-->|label|")]
        [InlineData("graph LR\nA --> ", true, "id((\"text\"))")]
        [InlineData("graph LR\nA -->id", false, "id[\"text\"]")]
        public void Find_FlowElement_OffersTemplateAtCaret(string text, bool manual, string expected)
        {
            var result = KeywordCompletion.Find(text, text.Length, manual);
            Assert.NotNull(result);
            Assert.Contains(expected, result.Items);
            Assert.DoesNotContain("", result.Items);
            Assert.Equal(text.Length, result.Start + result.Length);
        }

        [Theory]
        [InlineData("flowchart TD\n", "キーワード,図形,接続線")]
        [InlineData("graph LR\nid", "図形")]
        [InlineData("graph LR\nA ", "接続線")]
        [InlineData("sequenceDiagram\n", "キーワード,図形,接続線")]
        [InlineData("sequenceDiagram\nAlice ", "接続線")]
        [InlineData("sequenceDiagram\nda", "図形")]
        public void Find_FilteredCandidates_OnlyShowsMatchingCategories(string text, string expected)
        {
            var result = KeywordCompletion.Find(text, text.Length, true);
            Assert.NotNull(result);
            Assert.Equal(expected, string.Join(",", result.Suggestions.Select(item => item.Category).Distinct()));
        }

        [Theory]
        [InlineData("flowchart TD\n", "id[\"text\"]", "id1[\"text\"] ")]
        [InlineData("graph LR\nid1[\"text\"] --> ", "id{\"text\"}", "id2{\"text\"} ")]
        [InlineData("graph LR\nid2-->id9\nid4((A))", "id((\"text\"))", "id10((\"text\")) ")]
        [InlineData("graph LR\n%% id90\nmyid7[id42] -->|id8| id3[\"id99\"]", "id(\"text\")", "id4(\"text\") ")]
        [InlineData("graph LR\nid1 ", "-->|label|", "-->|label| ")]
        [InlineData("graph LR\nid1 ", "-->", "--> ")]
        [InlineData("graph LR\nid1\n", "subgraph", "subgraph")]
        public void InsertionText_FlowTemplate_NumbersNodesAndSpacesNodesAndLinks(string source, string template, string expected)
        {
            const string context = "flowchart TD\n";
            var completion = KeywordCompletion.Find(context, context.Length, true);
            Assert.NotNull(completion);
            Assert.Contains(template, completion.Items);
            Assert.Equal(expected, completion.InsertionText(template, source));
        }

        [Theory]
        [InlineData("actor id as text", "actor id5 as text ")]
        [InlineData("participant id as text", "participant id5 as text ")]
        [InlineData("database", "participant id5@{ \"type\": \"database\" } as text ")]
        [InlineData("-->>:", "-->>: ")]
        [InlineData("participant", "participant")]
        public void InsertionText_SequenceDiagram_UsesParticipantIds(string template, string expected)
        {
            const string source = "sequenceDiagram\nactor id1 as id50\nid1->>id4: id99\n%% id88\n";
            var completion = KeywordCompletion.Find(source, source.Length, true);
            Assert.NotNull(completion);
            Assert.Contains(template, completion.Items);
            Assert.Equal(expected, completion.InsertionText(template, source));
        }

        [Fact]
        public void Find_SequenceSender_OffersOnlySequenceLinks()
        {
            const string text = "sequenceDiagram\nid1 --";
            var result = KeywordCompletion.Find(text, text.Length, false);
            Assert.NotNull(result);
            Assert.Contains("-->>:", result.Items);
            Assert.DoesNotContain("---", result.Items);
            Assert.Contains("破線", result.Suggestions.Single(item => item.Keyword == "-->:").Description);
        }

        [Fact]
        public void Find_EveryDiagram_OffersDrawingTemplates()
        {
            foreach (string diagram in KeywordCompletion.Diagrams)
            {
                string source = diagram + "\n";
                var completion = KeywordCompletion.Find(source, source.Length, true);
                Assert.NotNull(completion);
                var templates = completion.Suggestions.Where(item => item.Category != "キーワード");
                Assert.NotEmpty(templates);
                Assert.All(templates, item =>
                {
                    var insertion = completion.InsertionText(item.Keyword, source);
                    Assert.EndsWith(" ", insertion);
                    Assert.DoesNotContain("{id}", insertion);
                    Assert.DoesNotContain("{nextId}", insertion);
                });
            }
        }

        [Theory]
        [InlineData("classDiagram\nA ", "<|--")]
        [InlineData("stateDiagram-v2\nA ", "-->")]
        [InlineData("erDiagram\nA ", "||--o{")]
        [InlineData("block-beta\nA ", "-.->")]
        [InlineData("C4Container\n", "Rel")]
        [InlineData("architecture-beta\n", "Horizontal")]
        [InlineData("requirementDiagram\n", "satisfies")]
        public void Find_DiagramRelationship_UsesLinkTab(string source, string key)
        {
            var completion = KeywordCompletion.Find(source, source.Length, true);
            Assert.NotNull(completion);
            Assert.Contains(completion.Suggestions, item => item.Category == "接続線" && item.Keyword == key);
        }

        [Theory]
        [InlineData("C4Deployment\nContainer(id5, \"A\", \"Web\")\n", "Deployment_Node", "Container(id7,")]
        [InlineData("sankey-beta\nid1,id2,10\n", "Flow", "id3,id4,10")]
        [InlineData("journey\n", "Task", "id1: 5: User")]
        [InlineData("timeline\n", "Event", "2026 : id1")]
        [InlineData("xychart-beta\n", "LineSeries", "line [10, 20, 15]")]
        public void InsertionText_DiagramTemplate_ExpandsExpectedSyntax(string source, string key, string expected)
        {
            var completion = KeywordCompletion.Find(source, source.Length, true);
            Assert.NotNull(completion);
            Assert.Contains(key, completion.Items);
            Assert.Contains(expected, completion.InsertionText(key, source));
        }

        [Fact]
        public void Find_AllCandidates_HaveDescriptions()
        {
            var contexts = KeywordCompletion.Diagrams
                .Where(diagram => KeywordCompletion.Keywords(diagram).Length > 0)
                .Select(diagram => diagram + "\n")
                .Append("").Append("flowchart ");
            foreach (string text in contexts)
            {
                var result = KeywordCompletion.Find(text, text.Length, true);
                Assert.NotNull(result);
                Assert.Equal(result.Items, result.Suggestions.Select(item => item.Keyword));
                Assert.All(result.Suggestions, item =>
                    Assert.False(string.IsNullOrWhiteSpace(item.Description), item.Keyword));
            }
        }

        [Theory]
        [InlineData("classDiagram\ncl", "メンバー")]
        [InlineData("flowchart TD\ncl", "スタイル")]
        public void Find_Class_DescribesDiagramSpecificMeaning(string text, string expected)
        {
            var result = KeywordCompletion.Find(text, text.Length, false);
            Assert.NotNull(result);
            Assert.Contains(expected, result.Suggestions.Single(item => item.Keyword == "class").Description);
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
