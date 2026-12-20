using Toml;
using Xunit;

namespace TomlAbnf.Tests
{
    public class TomlQueryTests
    {
        [Fact]
        public void ChainedSearch_DeduplicatesNodesBeforeApplyingRange()
        {
            var doc = TomlParser.Default.ParseDocument("a.a.x=1\nb.a.x=1");
            var roots = doc["a"];
            var matches = roots["x"];
            Assert.Equal(new long[] { 1, 1 }, matches.GetValues<long>());
            Assert.NotSame(matches[0], matches[1]);
            Assert.Same(matches[1], Assert.Single(roots["x:1.."]));
        }

        [Fact]
        public void FindByKey_CachedQuery_UsesCurrentDocumentAndPreservesQuotedKeys()
        {
            var parser = TomlParser.Create();
            var first = parser.ParseDocument("a.'b.c'.d=1");
            var second = parser.ParseDocument("a.'b.c'.d=2");
            const string query = "a>'b.c'>d:..1";
            Parallel.For(0, 32, i =>
            {
                var doc = i % 2 == 0 ? first : second;
                var value = Assert.IsType<TomlScalar>(Assert.Single(doc[query]));
                Assert.Equal(i % 2 == 0 ? 1L : 2L, value.Value);
            });
        }

        [Fact]
        public void FindByKey_CachedInvalidRange_OnlyThrowsWhenReached()
        {
            const string query = "missing>name:2..1";
            var other = TomlParser.Create().ParseDocument("missing.name=1");
            Assert.Empty(Document.FindByKey(query));
            var error = Assert.Throws<FormatException>(() => other.FindByKey(query));
            Assert.Equal(error.Message, Assert.Throws<FormatException>(() => other.FindByKey(query)).Message);
            Assert.Empty(Document.FindByKey(query));
        }

        private static readonly TomlDocument Document = TomlParser.Create().ParseDocument("""
            name = 0
            Name = 1
            server.host_name = 2
            server.name = 3
            "日本語" = 4
            "a>b:c" = 5
            "" = 6
            123 = 7
            values = [[{name=8}]]
            [[products]]
            name = 9
            [[products]]
            name = 10
            """);

        [Fact]
        public void Indexer_ReturnsAllValuesInSearchOrder()
        {
            ITomlNodeList names = Document["name"];
            Assert.Equal(5, names.Count);
            Assert.Same(Document.Values["name"], names[0]);
            Assert.Null(names.Key);
            Assert.Null(Document[">name"].Key);
            Assert.Equal("name", names[0].Key);
            ITomlNode node = names;
            Assert.Equal(new object[] { 0L, 3L, 8L, 9L, 10L }, Assert.IsType<object[]>(node.Value));
            Assert.Null(node.Key);
            Assert.Equal(new long[] { 9, 10 }, Document["products"]["name"].Select(n => (long)n.Value));
            Assert.Equal(new object[] { 10L }, Document[""][" >name:3..4"].Value);
            Assert.Equal(new object[] { 9L, 10L }, Document["products > name"].Value);
            Assert.Equal(new object[] { 10L }, Document["products > name:1.."].Value);
        }

        [Fact]
        public void Search_DocumentNodeAndList_ShareQueryContract()
        {
            ITomlSearch[] sources = { Document, Document.Values["server"], Document["server"] };
            foreach (var source in sources)
            {
                ITomlNodeList matches = source.FindByKey("host_name");
                Assert.Equal(2L, Assert.Single(matches).Value);
                Assert.Same(matches[0], Assert.Single(source["host_name"]));
            }
        }

        [Fact]
        public void FindByKey_TableNode_SearchesOnlyDescendants()
        {
            ITomlNode server = Document.Values["server"];
            var table = Assert.IsType<TomlTable>(server);
            Assert.Empty(server["server"]);
            Assert.Same(table.Values["name"], Assert.Single(server[">name"]));
            Assert.Equal(server["$name"], table["$name"]);
            Assert.Empty(table["missing"]);
            Assert.Equal(new[] { "host_name", "name" }, table.FindByKey("$name").Select(n => n.Key));
            Assert.Equal(server[""], table.FindByKey("$name"));
        }

        [Fact]
        public void FindByKey_ArrayNode_AppliesRangeAcrossElements()
        {
            var products = Assert.IsType<TomlArray>(Document.Values["products"]);
            Assert.Same(Assert.Single(products[1]["name"]), Assert.Single(products[">^na:1.."]));
            Assert.Equal(Document.FindByKey("values>name"), Document.Values["values"]["name"]);
        }

        [Fact]
        public void FindByKey_LeafOrEmptyNode_ValidatesSyntaxAndReturnsEmpty()
        {
            var root = TomlParser.Create().ParseDocument("x=[]\ny={}\nz=1");
            foreach (var node in root.Values.Values)
            {
                Assert.Empty(node[""]);
                Assert.Empty(node["x"]);
                Assert.Throws<FormatException>(() => node.FindByKey("a>"));
                Assert.Throws<ArgumentNullException>(() => node.FindByKey(null!));
            }
        }

        [Theory]
        [InlineData("name", 0, 3, 8, 9, 10)]
        [InlineData("> name", 0)]
        [InlineData("^na", 0, 3, 8, 9, 10)]
        [InlineData("$name:..3", 0, 2, 3)]
        [InlineData("*am: 1..3", 1, 2)]
        [InlineData("server > host_name", 2)]
        [InlineData(">products>name:1..", 10)]
        [InlineData("values>name", 8)]
        [InlineData("日本語", 4)]
        [InlineData("'a>b:c':0..1", 5)]
        [InlineData("\"a>b:c\"", 5)]
        [InlineData("\"\\u004Eame\"", 1)]
        [InlineData("''", 6)]
        [InlineData("123", 7)]
        [InlineData("missing")]
        [InlineData("name:2..2")]
        [InlineData("name:99..")]
        public void FindByKey_Query_ReturnsValuesInOrder(string query, params int[] values)
        {
            Assert.Equal(values.Select(i => (long)i),
                Document.FindByKey(query).Select(n => (long)Assert.IsType<TomlScalar>(n).Value));
        }

        [Fact]
        public void FindByKey_EmptyQuery_ReturnsNamedNodesInDepthFirstOrder()
        {
            Assert.Equal(new[] { "name", "Name", "server", "host_name", "name", "日本語",
                "a>b:c", "", "123", "values", "name", "products", "name", "name" },
                Document.FindByKey("").Select(n => n.Key));
            Assert.Same(Document.Values["products"], Assert.Single(Document["products"]));
        }

        [Theory]
        [InlineData("name:2..1")]
        [InlineData("name:2147483648..")]
        [InlineData("server>>name")]
        [InlineData("name:1")]
        [InlineData("'unclosed")]
        [InlineData("\"\\q\"")]
        [InlineData(">")]
        public void FindByKey_InvalidQuery_ThrowsFormatException(string query)
        {
            Assert.Throws<FormatException>(() => Document.FindByKey(query));
        }

        [Fact]
        public void FindByKey_EmptyDocument_ValidatesQuery()
        {
            var empty = TomlParser.Create().ParseDocument("");
            Assert.Empty(empty.FindByKey("name"));
            var missing = empty["name"];
            Assert.Empty(missing);
            Assert.Empty(missing["child"]);
            Assert.Throws<FormatException>(() => missing.FindByKey("a>"));
            Assert.Empty(missing.Value);
            Assert.Null(missing.Key);
            Assert.Throws<ArgumentNullException>(() => empty.FindByKey(null!));
            Assert.Throws<FormatException>(() => empty.FindByKey("a>"));
        }
    }
}
