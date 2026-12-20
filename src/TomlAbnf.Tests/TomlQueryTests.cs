using Tom;
using Xunit;

namespace TomlAbnf.Tests
{
    public class TomlQueryTests
    {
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
            Assert.Empty(Document[query]);
            var error = Assert.Throws<FormatException>(() => other.FindByKey(query));
            Assert.Equal(error.Message, Assert.Throws<FormatException>(() => other.FindByKey(query)).Message);
            Assert.Empty(Document[query]);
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
        public void FindByKey_TableNode_SearchesOnlyDescendants()
        {
            TomlNode server = Document.Root["server"];
            var table = Assert.IsType<TomlTable>(server);
            Assert.Empty(server["server"]);
            Assert.Same(table["name"], Assert.Single(server[">name"]));
            Assert.Equal(new[] { "host_name", "name" }, table.FindByKey("$name").Select(n => n.Key));
            Assert.Equal(server[""], table.FindByKey("$name"));
        }

        [Fact]
        public void FindByKey_ArrayNode_AppliesRangeAcrossElements()
        {
            var products = Assert.IsType<TomlArray>(Document.Root["products"]);
            Assert.Same(Assert.Single(products[1]["name"]), Assert.Single(products[">^na:1.."]));
            Assert.Equal(Document["values>name"], Document.Root["values"]["name"]);
        }

        [Fact]
        public void FindByKey_LeafOrEmptyNode_ValidatesSyntaxAndReturnsEmpty()
        {
            var root = TomlParser.Create().ParseDocument("x=[]\ny={}\nz=1").Root;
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
                Document[query].Select(n => (long)Assert.IsType<TomlScalar>(n).Value));
        }

        [Fact]
        public void FindByKey_EmptyQuery_ReturnsNamedNodesInDepthFirstOrder()
        {
            Assert.Equal(new[] { "name", "Name", "server", "host_name", "name", "日本語",
                "a>b:c", "", "123", "values", "name", "products", "name", "name" },
                Document.FindByKey("").Select(n => n.Key));
            Assert.Same(Document.Root["products"], Assert.Single(Document["products"]));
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
            Assert.Empty(empty["name"]);
            Assert.Throws<ArgumentNullException>(() => empty.FindByKey(null!));
            Assert.Throws<FormatException>(() => empty.FindByKey("a>"));
        }
    }
}
