using Toml;
using Xunit;

namespace TomlAbnf.Tests
{
    public sealed class TomlDocumentTests
    {
        private static TomlDocument Read(string text) => TomlParser.Create().ParseDocument(text);

        [Fact]
        public void SingleValue_RequiresOneMatchOfRequestedType()
        {
            var doc = Read("title='猫'\na.port=80\nb.port=443");
            Assert.Equal("猫", doc["title"].GetSingleValue<string>());
            Assert.True(doc["title"].TryGetSingleValue<string>(out var title));
            Assert.Equal("猫", title);
            Assert.False(doc["title"].TryGetSingleValue<long>(out _));
            Assert.Throws<InvalidCastException>(() => doc["title"].GetSingleValue<long>());
            foreach (var hits in new[] { doc["missing"], doc["port"] })
            {
                Assert.False(hits.TryGetSingleValue<long>(out _));
                Assert.Throws<InvalidOperationException>(() => hits.GetSingleValue<long>());
            }
            Assert.Equal(new long[] { 80, 443 }, doc["port"].EnumerateValues<long>());
        }

        [Fact]
        public void Parse_InvalidUtf16_ReportsUtf8Offset()
        {
            var parser = TomlParser.Default;
            Assert.Same(parser, TomlParser.Create());
            foreach (char invalid in new[] { '\uD800', '\uDC00' })
            {
                string input = "x='猫" + invalid + "'";
                Assert.Null(parser.Parse(input, out int offset));
                Assert.Equal(6, offset);
                Assert.Throws<FormatException>(() => parser.ParseDocument(input));
                Assert.False(parser.TryParseDocument(input, out _));
            }
        }

        [Fact]
        public void Array_EnumeratesExplicitInfinitiesInOrder()
        {
            var array = Assert.IsType<TomlArray>(Read("x=[inf,+inf,-inf]").Values["x"]);
            IReadOnlyList<TomlNode> items = array;
            Assert.Equal(3, items.Count);
            Assert.Equal(new[] { double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity },
                items.Select(item => item.GetValue<double>()));
        }

        [Fact]
        public void FromMatch_RejectsNullAndUnrelatedTrees()
        {
            Assert.Throws<ArgumentNullException>(() => TomlDocument.FromMatch(null!));
            var foreign = new Bnf.BnfByteMatch("abc"u8.ToArray(), "toml", 0, 3, Bnf.BnfByteMatchList.Empty);
            Assert.Throws<ArgumentException>(() => TomlDocument.FromMatch(foreign));
        }

        [Fact]
        public void TypedValues_PreserveTypesAndSearchOrder()
        {
            var doc = Read("enabled=true\na.port=80\nb.port=443");
            ITomlNode flag = doc.Values["enabled"];
            Assert.True(flag.TryGetValue<bool>(out var enabled));
            Assert.True(enabled);
            Assert.False(flag.TryGetValue<string>(out var text));
            Assert.Null(text);
            Assert.Equal(80L, doc["port"][0].GetValue<long>());
            Assert.Throws<InvalidCastException>(() => doc["port"][0].GetValue<int>());
            Assert.Equal(new long[] { 80, 443 }, doc["port"].GetValues<long>());
            Assert.Empty(doc["missing"].GetValues<string>());
            Assert.Throws<InvalidCastException>(() => doc[""].GetValues<bool>());
        }

        [Theory]
        [InlineData("a=[")]
        [InlineData("a=1\na=2")]
        [InlineData("a=9223372036854775808")]
        [InlineData("a=1e999")]
        [InlineData("a=-1e999")]
        public void TryParseDocument_InvalidInput_DiscardsPartialDocument(string source)
        {
            var parser = TomlParser.Create();
            Assert.False(parser.TryParseDocument(source, out var document));
            Assert.Null(document);
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(source));
            Assert.False(parser.TryParseDocument(stream, out var streamed));
            Assert.Null(streamed);
            Assert.True(stream.CanRead);
        }

        [Fact]
        public void TryParseDocument_ReadsBytesAndFiles()
        {
            var parser = TomlParser.Create();
            Assert.True(parser.TryParseDocument("x=1"u8.ToArray(), out var document));
            Assert.Equal(1L, document!.Values["x"].GetValue<long>());
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "x=1");
                Assert.True(parser.TryParseFile(path, out var file));
                Assert.Equal(1L, file!.Values["x"].GetValue<long>());
                File.WriteAllText(path, "x=");
                Assert.False(parser.TryParseFile(path, out file));
                Assert.Null(file);
            }
            finally
            {
                File.Delete(path);
            }
            Assert.Throws<FileNotFoundException>(() => parser.TryParseFile(path, out _));
        }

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
            var server = Assert.IsType<TomlTable>(Assert.Single(root["server"]));
            var array = Assert.IsType<TomlArray>(server.Values["a.b"]);
            Assert.Same(server.Values, Assert.Single(root["server"].Value));
            Assert.Same(array.Items, server.Values["a.b"].Value);
            Assert.Equal(255L, array[0].Value);
            Assert.Equal(3, array.Items.Count);
            Assert.Equal(255L, Assert.IsType<TomlScalar>(array[0]).Value);
            Assert.Equal(true, Assert.IsType<TomlScalar>(Assert.IsType<TomlArray>(array[1])[0]).Value);
            var inline = Assert.IsType<TomlTable>(array[2]);
            Assert.True(inline.IsInline);
            Assert.Equal("🐈", Assert.IsType<TomlScalar>(inline.Values["name"]).Value);
            Assert.Equal(1.25, Assert.IsType<TomlScalar>(inline.Values["ratio"]).Value);
            var tls = Assert.IsType<TomlTable>(server.Values["tls"]);
            Assert.Equal(TomlKind.LocalDate, Assert.IsType<TomlScalar>(tls.Values["since"]).Kind);
        }

        [Fact]
        public void ParseDocument_RepeatedTables_AttachesChildrenToLatestEntry()
        {
            var root = Read("[[a]]\n[a.b]\nx=1\n[[a]]\n[[a.c]]\nx=2");
            var entries = Assert.IsType<TomlArray>(Assert.Single(root["a"]));
            Assert.True(entries.IsTableArray);
            Assert.Equal(2, entries.Items.Count);
            Assert.Single(Assert.IsType<TomlTable>(entries[0]).Values);
            var second = Assert.IsType<TomlTable>(entries[1]);
            var children = Assert.IsType<TomlArray>(second.Values["c"]);
            Assert.Equal(2L, Assert.IsType<TomlScalar>(Assert.IsType<TomlTable>(children[0]).Values["x"]).Value);
        }

        [Fact]
        public void ParseDocument_EmptyContainers_AreEmpty()
        {
            Assert.Empty(Read("").Values);
            var root = Read("''=[]\na={}");
            Assert.Empty(Assert.IsType<TomlArray>(root.Values[""]).Items);
            Assert.Empty(Assert.IsType<TomlTable>(Assert.Single(root["a"])).Values);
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
