using System.Text;
using Abnf;
using Toml;
using Xunit;

namespace TomlAbnf.Tests;

public class TomlApiTests
{
    private static TomlParser Parser => TomlParser.Default;

    [Fact]
    public void Comment_RejectsDelAndAcceptsAdjacentCharacters()
    {
        Assert.True(Parser.TryParseDocument("x=1 #\t~猫", out _));
        const string input = "x=1 #\u007F";
        Assert.Null(Parser.Parse(input));
        Assert.False(Parser.TryParseDocument(input, out _, out var error));
        Assert.Equal(TomlErrorKind.Syntax, error.Kind);
        Assert.Equal(5, error.ByteOffset);
    }

    [Fact]
    public void IsValidQuery_ChecksUnreachedSteps()
    {
        Assert.True(TomlDocument.IsValidQuery(""));
        Assert.True(TomlDocument.IsValidQuery(">server>'a.b':0..2"));
        Assert.True(TomlDocument.IsValidQuery("　猫"));
        Assert.False(TomlDocument.IsValidQuery(null));
        Assert.False(TomlDocument.IsValidQuery("a>"));
        Assert.False(TomlDocument.IsValidQuery("missing>x:3..1"));
        Assert.False(TomlDocument.IsValidQuery("missing>x:2147483648.."));
        Assert.False(TomlDocument.IsValidQuery("missing>\"\\uD800\""));
        Assert.False(TomlDocument.IsValidQuery("\uD800"));
        Assert.Empty(Parser.ParseDocument("").FindByKey("missing>x:3..1"));
    }

    [Fact]
    public void TypedSearch_UsesDefaultOnlyWhenMissing()
    {
        var doc = Parser.ParseDocument("server.port=80\nserver.other.port=81");
        foreach (ITomlSearch source in new ITomlSearch[] { doc, doc.Values["server"], doc["server"] })
        {
            Assert.Equal(80L, source.Get<long>("port:..1"));
            Assert.True(source.TryGet<long>("port:..1", out var port));
            Assert.Equal(80L, port);
            Assert.Equal(80L, source.GetOrDefault("port:..1", 443L));
            Assert.Equal(443L, source.GetOrDefault("missing", 443L));
            Assert.False(source.TryGet<long>("missing", out _));
            Assert.False(source.TryGet<long>("port", out _));
            Assert.False(source.TryGet<string>("port:..1", out _));
            Assert.Throws<FormatException>(() => source.TryGet<long>("port>", out _));
            Assert.Throws<InvalidOperationException>(() => source.Get<long>("missing"));
            Assert.Throws<InvalidOperationException>(() => source.GetOrDefault("port", 443L));
            Assert.Throws<InvalidCastException>(() => source.GetOrDefault("port:..1", "443"));
        }
    }

    [Theory]
    [InlineData("2025-02-29")]
    [InlineData("2024-04-31")]
    [InlineData("25:99:99")]
    [InlineData("23:59:61")]
    [InlineData("2024-01-01T00:00:00+24:00")]
    [InlineData("2024-01-01T00:00:00-00:60")]
    [InlineData("2024-01-01T12:00:60Z")]
    public void InvalidDateTime_ReturnsPosition(string value)
    {
        Assert.False(Parser.TryParseDocument("x=" + value, out var doc, out var error));
        Assert.Null(doc);
        Assert.Equal(TomlErrorKind.InvalidDateTime, error.Kind);
        Assert.Equal(2, error.ByteOffset);
        Assert.Equal(3, error.Column);
    }

    [Theory]
    [InlineData("2024-02-29")]
    [InlineData("2016-12-31T23:59:60Z")]
    [InlineData("2017-01-01T08:59:60.123456789+09:00")]
    public void ValidDateTime_PreservesPrecision(string value)
    {
        Assert.True(Parser.TryParseDocument("x=" + value, out var doc, out var error));
        Assert.Null(error);
        Assert.Equal(value, doc["x"].GetSingleValue<string>());
    }

    [Theory]
    [InlineData("a=2", TomlErrorKind.DuplicateKey, 0)]
    [InlineData("b=1e999", TomlErrorKind.NumericOverflow, 2)]
    [InlineData("b=\"\\uD800\"", TomlErrorKind.InvalidEscape, 2)]
    [InlineData("b=[", TomlErrorKind.Syntax, 3)]
    public void Errors_AgreeAcrossInputTypes(string last, TomlErrorKind kind, int index)
    {
        const string prefix = "a=\"\"\"猫\r\n犬\"\"\"\r\n";
        var bytes = Encoding.UTF8.GetBytes(prefix + last);
        using var stream = new MemoryStream(bytes);
        Assert.False(Parser.TryParseDocument(bytes, out _, out var fromBytes));
        Assert.False(Parser.TryParseDocument(prefix + last, out _, out var fromText));
        Assert.False(Parser.TryParseDocument(stream, out _, out var fromStream));
        foreach (var error in new[] { fromBytes, fromText, fromStream })
        {
            Assert.Equal(kind, error.Kind);
            Assert.Equal(Encoding.UTF8.GetByteCount(prefix) + index, error.ByteOffset);
            Assert.Equal(3, error.Line);
            Assert.Equal(index + 1, error.Column);
        }
    }

    [Theory]
    [InlineData("a=1\na=2\n!", TomlErrorKind.DuplicateKey, 4)]
    [InlineData("a=2025-02-29\nb=[", TomlErrorKind.InvalidDateTime, 2)]
    [InlineData("a=\"\\uD800\"\n!", TomlErrorKind.InvalidEscape, 2)]
    [InlineData("a=[1e999]\n!", TomlErrorKind.NumericOverflow, 3)]
    [InlineData("a={x=1,x=2}\n!", TomlErrorKind.DuplicateKey, 7)]
    [InlineData("!\na=1\na=2", TomlErrorKind.Syntax, 0)]
    public void FirstInvalidStatement_WinsForAllInputs(string text, TomlErrorKind kind, int position)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        using var stream = new MemoryStream(bytes);
        Assert.False(Parser.TryParseDocument(text, out var document, out var expected));
        Assert.Null(document);
        Assert.Equal(kind, expected.Kind);
        Assert.Equal(position, expected.ByteOffset);
        Assert.False(Parser.TryParseDocument(bytes, out _, out var fromBytes));
        Assert.False(Parser.TryParseDocument(stream, out _, out var fromStream));
        foreach (var error in new[] { fromBytes, fromStream })
        {
            Assert.Equal(expected.Kind, error.Kind);
            Assert.Equal(expected.Message, error.Message);
            Assert.Equal(expected.ByteOffset, error.ByteOffset);
            Assert.Equal(expected.Line, error.Line);
            Assert.Equal(expected.Column, error.Column);
        }
    }

    [Fact]
    public void Query_PreservesUnicodeSpacesInKeys()
    {
        var doc = Parser.ParseDocument("'　'=1\n'　猫'=2\n'猫'=3\n'猫　'=4");
        Assert.Equal(1L, doc["　"].GetSingleValue<long>());
        Assert.Equal(2L, doc[" 　猫 "].GetSingleValue<long>());
        Assert.Equal(3L, doc[" 猫 "].GetSingleValue<long>());
        Assert.Equal(4L, doc["猫　"].GetSingleValue<long>());
        Assert.Equal(4, doc["  "].Count);
    }

    [Fact]
    public void EarlierStatement_PrecedesInvalidEncoding()
    {
        Assert.False(Parser.TryParseDocument("a=1\na=2\n\uD800", out _, out var error));
        Assert.Equal(TomlErrorKind.DuplicateKey, error.Kind);
        Assert.Equal(4, error.ByteOffset);
    }

    [Fact]
    public void MalformedEncoding_RespectsEarlierSyntaxAndUnicodeColumns()
    {
        Assert.False(Parser.TryParseDocument("!bad\uD800", out _, out var syntax));
        Assert.Equal(TomlErrorKind.Syntax, syntax.Kind);
        Assert.Equal(0, syntax.ByteOffset);
        Assert.False(Parser.TryParseDocument("x='猫🐈\uD800'", out _, out var encoding));
        Assert.Equal(TomlErrorKind.InvalidEncoding, encoding.Kind);
        Assert.Equal(6, encoding.Column);
        Assert.Equal(10, encoding.ByteOffset);
        Assert.False(Parser.TryParseDocument(new byte[] { 120, 61, 39, 255, 39 }, out _, out var raw));
        Assert.Equal(TomlErrorKind.InvalidEncoding, raw.Kind);
        Assert.Equal(3, raw.ByteOffset);
        var doc = Parser.ParseDocument("'�'=42");
        Assert.Throws<FormatException>(() => doc.FindByKey("\uD800"));
    }

    [Fact]
    public void FromMatch_RejectsForeignGrammarAndPreservesOriginalBytes()
    {
        var parser = new AbnfByteParser(AbnfParser.Parse("toml = expression\r\nexpression = 1*ALPHA\r\n"));
        var foreign = parser.Parse("toml", "abc")!;
        Assert.Throws<ArgumentException>(() => TomlDocument.FromMatch(foreign));
        var bytes = "x=1"u8.ToArray();
        var matches = new[] { Parser.Parse(bytes)!, Parser.Parse(bytes, out _)!, Parser.ParseOrThrow(bytes) };
        bytes[2] = (byte)'2';
        foreach (var match in matches)
            Assert.Equal(1L, TomlDocument.FromMatch(match)["x"].GetSingleValue<long>());
    }

    [Fact]
    public void FileError_ReportsLineAndColumn()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "a=1\na=2");
            Assert.False(Parser.TryParseFile(path, out _, out var error));
            Assert.Equal(TomlErrorKind.DuplicateKey, error.Kind);
            Assert.Equal(2, error.Line);
            Assert.Equal(1, error.Column);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void StatementMatches_CanBeReused()
    {
        using var stream = new MemoryStream("a=1\nb=2"u8.ToArray());
        var values = new List<long>();
        Assert.True(Parser.TryParseStatements(stream, (match, _) =>
        {
            var document = TomlDocument.FromMatch(match);
            values.Add(document[""].GetSingleValue<long>());
        }, out _));
        Assert.Equal(new long[] { 1, 2 }, values);
    }

    [Fact]
    public void Table_SeparatesDirectKeysFromDescendants()
    {
        var table = Assert.IsType<TomlTable>(Parser.ParseDocument("a.b.c=1").Values["a"]);
        IReadOnlyDictionary<string, TomlNode> dictionary = table;
        Assert.True(table.TryGetValue("b", out var child));
        Assert.Same(child, dictionary["b"]);
        Assert.False(table.ContainsKey("c"));
        Assert.Equal(1L, table["c"].GetSingleValue<long>());
        Assert.Equal("nodes", Assert.Throws<ArgumentNullException>(
            () => TomlValueExtensions.GetSingleValue<long>(null!)).ParamName);
    }
}
