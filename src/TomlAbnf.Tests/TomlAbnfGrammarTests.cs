using Toml;
using Xunit;

namespace TomlAbnf.Tests;

public sealed class TomlAbnfGrammarTests
{
    private static readonly TomlParser Parser = TomlParser.Create();

    [Fact]
    public void Create_RepeatedCalls_ReturnSameInstance()
    {
        Assert.Same(TomlParser.Create(), TomlParser.Create());
    }

    public static IEnumerable<object[]> OfficialValidTomlFiles()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "valid");
        return Directory.EnumerateFiles(root, "*.toml", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => new object[] { Path.GetRelativePath(root, path), path });
    }

    [Theory]
    [MemberData(nameof(OfficialValidTomlFiles))]
    public void OfficialToml10ValidFixture_MatchesEntireInput(string name, string path)
    {
        var input = File.ReadAllBytes(path);
        var match = Parser.Parse(input, out var offset);

        Assert.True(match is not null, $"{name} stopped at byte {offset} of {input.Length}.");
        var expected = TomlDocument.FromMatch(match);
        var streamed = Parser.ParseFile(path);
        Assert.Equal(expected.FindByKey("").Select(n => (n.Key, n.GetType(), (n as TomlScalar)?.Raw)),
            streamed.FindByKey("").Select(n => (n.Key, n.GetType(), (n as TomlScalar)?.Raw)));
    }

    [Theory]
    [InlineData("array/double-comma-01.toml")]
    [InlineData("array/no-close-01.toml")]
    [InlineData("key/bare-invalid-character-01.toml")]
    [InlineData("string/no-close-01.toml")]
    [InlineData("encoding/bad-utf8-in-comment.toml")]
    [InlineData("encoding/utf16-key.toml")]
    public void OfficialToml10InvalidSyntaxFixture_IsRejected(string relativePath)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "invalid", relativePath);
        var input = File.ReadAllBytes(path);

        Assert.Null(Parser.Parse(input, out _));
        Assert.Throws<FormatException>(() => Parser.ParseFile(path));
    }
}
