using Tom;
using Xunit;

namespace TomlAbnf.Tests
{
    public sealed class TomlDocumentTests
    {
        private static TomlTable Read(string text) => TomlParser.Create().ParseDocument(text).Root;

        [Theory]
        [InlineData("a=1\na=2", "キー「a」の定義が競合しています（バイト位置 4）。")]
        [InlineData("a=[", "TOML の構文エラー（バイト位置 3）。")]
        [InlineData("a=\"\\uD800\"", "無効な Unicode エスケープです。")]
        public void ParseDocument_InvalidInput_FormatsResourceMessage(string text, string expected)
        {
            Assert.Equal(expected, Assert.Throws<FormatException>(() => Read(text)).Message);
        }

        [Fact]
        public void ParseDocument_NestedValues_PreservesTypesAndKeys()
        {
            var root = Read("""
                server."a.b" = [0xFF, [true], { name = "\U0001F408", ratio = 1.25 }]
                [server.tls]
                since = 2020-01-01
                """);
            var server = Assert.IsType<TomlTable>(root["server"]);
            var array = Assert.IsType<TomlArray>(server["a.b"]);
            Assert.Equal(3, array.Items.Count);
            Assert.Equal(255L, Assert.IsType<TomlScalar>(array[0]).Value);
            Assert.Equal(true, Assert.IsType<TomlScalar>(Assert.IsType<TomlArray>(array[1])[0]).Value);
            var inline = Assert.IsType<TomlTable>(array[2]);
            Assert.True(inline.IsInline);
            Assert.Equal("🐈", Assert.IsType<TomlScalar>(inline["name"]).Value);
            Assert.Equal(1.25, Assert.IsType<TomlScalar>(inline["ratio"]).Value);
            var tls = Assert.IsType<TomlTable>(server["tls"]);
            Assert.Equal(TomlKind.LocalDate, Assert.IsType<TomlScalar>(tls["since"]).Kind);
        }

        [Fact]
        public void ParseDocument_RepeatedTables_AttachesChildrenToLatestEntry()
        {
            var root = Read("[[a]]\n[a.b]\nx=1\n[[a]]\n[[a.c]]\nx=2");
            var entries = Assert.IsType<TomlArray>(root["a"]);
            Assert.True(entries.IsTableArray);
            Assert.Equal(2, entries.Items.Count);
            Assert.Single(Assert.IsType<TomlTable>(entries[0]).Values);
            var second = Assert.IsType<TomlTable>(entries[1]);
            var children = Assert.IsType<TomlArray>(second["c"]);
            Assert.Equal(2L, Assert.IsType<TomlScalar>(Assert.IsType<TomlTable>(children[0])["x"]).Value);
        }

        [Fact]
        public void ParseDocument_EmptyContainers_AreEmpty()
        {
            Assert.Empty(Read("").Values);
            var root = Read("''=[]\na={}");
            Assert.Empty(Assert.IsType<TomlArray>(root[""]).Items);
            Assert.Empty(Assert.IsType<TomlTable>(root["a"]).Values);
        }

        [Theory]
        [InlineData("a=[")]
        [InlineData("a=1\n\"\\u0061\"=2")]
        [InlineData("a=1\na.b=2")]
        [InlineData("a={}\n[a.b]")]
        [InlineData("a=[]\n[[a]]")]
        [InlineData("a.b=1\n[a]")]
        [InlineData("[a]\n[a]")]
        [InlineData("a=\"\\uD800\"")]
        public void ParseDocument_InvalidInput_ThrowsFormatException(string input)
        {
            Assert.Throws<FormatException>(() => Read(input));
        }
    }
}
