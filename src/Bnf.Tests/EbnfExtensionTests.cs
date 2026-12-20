using Bnf;
using Ebnf;
using Xunit;

namespace Bnf.Tests;

public class EbnfExtensionTests
{
    private static EbnfByteParser Compile(string grammar, EbnfSyntaxMode mode = EbnfSyntaxMode.Extended)
        => new(EbnfParser.Parse(grammar, mode));

    [Theory]
    [InlineData("root = ('a' | 'ab') - 'a';", "ab", true)]
    [InlineData("root = ('a' | 'ab') - 'ab';", "a", true)]
    [InlineData("root = ('a' | 'ab') - ('a' | 'ab');", "a", false)]
    [InlineData("root = ('a' | 'ab') - ('a' | 'ab');", "ab", false)]
    [InlineData("root = ('a' | 'ab') - 'ab', 'b';", "ab", true)]
    [InlineData("root = 'x', ('a' | 'ab') - 'a', 'b';", "xab", false)]
    [InlineData("root = 'x', 'a' - 'b' | 'b';", "b", true)]
    [InlineData("root = ['a'] - '';", "", false)]
    [InlineData("root = ['a'] - 'a';", "", true)]
    [InlineData("root = 2 * 'a' - 'aa';", "aa", false)]
    [InlineData("root = 'a' - ('a' - 'a');", "a", true)]
    [InlineData("root = {('a' | 'b') - 'b'};", "aaa", true)]
    [InlineData("root = {('a' | 'b') - 'b'};", "aba", false)]
    [InlineData("root = '猫' - '猫';", "猫", false)]
    [InlineData("root = 'a' - blocked; blocked = token; token = 'a';", "a", false)]
    [InlineData("root = root, 'b' | 'a' - 'b';", "abb", true)]
    [InlineData("root = word - reserved; word = word, 'a' | 'a'; reserved = 'aa';", "aaa", true)]
    [InlineData("root = word - reserved; word = word, 'a' | 'a'; reserved = 'aa';", "aa", false)]
    public void Parse_Exception_ExcludesOnlyIdenticalSpans(string grammar, string input, bool matches)
    {
        Assert.Equal(matches, Compile(grammar).Parse("root", input) != null);
    }

    [Fact]
    public void Parse_ExceptionWithForwardReferences_DoesNotPublishTemporaryMatches()
    {
        var parser = Compile("""
            root = name - reserved;
            name = letter, { letter };
            letter = ? letter ?;
            reserved = keywords;
            keywords = "if" | "else" | "while";
            """);
        parser.RegisterSpecialSequence("letter", char.IsLetter);
        Assert.Null(parser.Parse("root", "if"));
        Assert.Null(parser.Parse("root", "while"));
        var result = Assert.IsType<BnfByteMatch>(parser.Parse("root", "iffy"));
        Assert.Equal("name", Assert.Single(result.Children).RuleName);
        Assert.Equal(4, result["letter"].Count);
        Assert.Empty(result["reserved"]);
    }

    [Fact]
    public void Parse_ReplacedRuleCreatesExclusionCycle_RejectsAtRuntime()
    {
        var rules = EbnfParser.Parse("root = 'a' - excluded; excluded = 'b';");
        var parser = new EbnfByteParser([rules[0], new BnfRule("excluded", false, new BnfReference("root"))]);
        Assert.Throws<InvalidOperationException>(() => parser.Parse("root", "a"));
    }

    [Fact]
    public void Parse_ExcludedSide_ProgressIsIsolated()
    {
        var parser = Compile("root = 'x' - 'abcd';");
        Assert.Null(parser.Parse("root", "abc", out var end));
        Assert.Equal(0, end);
    }

    [Theory]
    [InlineData("root = 'a' - root;")]
    [InlineData("root = 'a' - x; x = y; y = [x];")]
    [InlineData("root = ?   ?;")]
    [InlineData("root = ? missing;")]
    [InlineData("root = 'a' - 'b' - 'c';")]
    public void Parse_InvalidExtensions_RejectsGrammar(string grammar)
    {
        Assert.Throws<EbnfParseException>(() => EbnfParser.Parse(grammar));
    }

    [Theory]
    [InlineData("root = 'a'?;")]
    [InlineData("root = 'a'+;")]
    [InlineData("root = 'a'*;")]
    [InlineData("root ::= 'a';")]
    [InlineData("root = 'a' 'b';")]
    public void Parse_IsoMode_RejectsExtendedNotation(string grammar)
    {
        Assert.Throws<EbnfParseException>(() => EbnfParser.Parse(grammar, EbnfSyntaxMode.Iso));
        Assert.NotEmpty(EbnfParser.Parse(grammar));
    }

    [Fact]
    public void Parse_IsoMode_DistinguishesExceptionAndEmptyFactor()
    {
        var parser = Compile("root = {digit-'0'}-; digit = ? digit ?;", EbnfSyntaxMode.Iso);
        parser.RegisterSpecialSequence("digit", char.IsDigit);
        Assert.Null(parser.Parse("root", ""));
        Assert.Null(parser.Parse("root", "101"));
        Assert.NotNull(parser.Parse("root", "１２3"));
    }

    [Fact]
    public void Parse_SpecialAndPostfix_UsesContextAndRegisteredPredicate()
    {
        var rules = EbnfParser.Parse("root = 'a'?, ? word character ?+, '?';");
        var parser = new EbnfByteParser(rules);
        parser.RegisterSpecialSequence("word character", char.IsLetter);
        Assert.NotNull(parser.Parse("root", "a猫?"));
        Assert.NotNull(parser.Parse("root", "é?"));
        Assert.Null(parser.Parse("root", "1?"));
        Assert.Null(parser.Parse("root", "猫X", out var end));
        Assert.Equal(4, end);
        var other = new EbnfByteParser(rules);
        Assert.Throws<InvalidOperationException>(() => other.Parse("root", "猫?"));
    }

    [Fact]
    public void Parse_SpecialSequenceWithInvalidUtf8_RejectsIncompleteAndOverlongEncodings()
    {
        var parser = Compile("root = ? any ?;");
        parser.RegisterSpecialSequence("any", _ => true);
        Assert.Null(parser.Parse("root", new byte[] { 0xC0, 0x80 }));
        Assert.Null(parser.Parse("root", new byte[] { 0xE0, 0x80, 0x80 }));
        Assert.Null(parser.Parse("root", new byte[] { 0xED, 0xA0, 0x80 }));
        Assert.Null(parser.Parse("root", new byte[] { 0xE7, 0x8C }));
        Assert.Null(parser.Parse("root", new byte[] { 0xC3, 0x41 }));
        Assert.Null(parser.Parse("root", "🐈"));
    }

    [Fact]
    public void Parse_ByteMatcher_HandlesVariableWidthAndZeroWidth()
    {
        var parser = Compile("root = ? cat ?, {? end ?};");
        parser.RegisterSpecialSequenceMatcher("cat", input => input.Span.StartsWith("🐈"u8) ? 4 : -1);
        parser.RegisterSpecialSequenceMatcher("end", input => input.IsEmpty ? 0 : -1);
        Assert.Equal(4, parser.Parse("root", "🐈")!.Length);
        Assert.Null(parser.Parse("root", "猫"));
        parser.RegisterSpecialSequenceMatcher("cat", _ => 5);
        Assert.Throws<InvalidOperationException>(() => parser.Parse("root", "🐈"));
        parser.RegisterSpecialSequenceMatcher("cat", _ => -2);
        Assert.Throws<InvalidOperationException>(() => parser.Parse("root", "🐈"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("name?part")]
    [InlineData("?name")]
    public void RegisterSpecialSequenceMatcher_InvalidName_ThrowsArgumentException(string name)
    {
        var parser = Compile("root = ? name ?;");

        Assert.Throws<ArgumentException>("name", () => parser.RegisterSpecialSequenceMatcher(name, _ => 0));
    }

    [Fact]
    public void RegisterSpecialSequenceMatcher_NullArguments_ThrowArgumentNullException()
    {
        var parser = Compile("root = ? name ?;");

        Assert.Throws<ArgumentNullException>("name", () => parser.RegisterSpecialSequenceMatcher(null!, _ => 0));
        Assert.Throws<ArgumentNullException>("matcher", () => parser.RegisterSpecialSequenceMatcher("name", null!));
        Assert.Throws<ArgumentNullException>("name", () => parser.RegisterSpecialSequence(null!, char.IsLetter));
        Assert.Throws<ArgumentNullException>("predicate", () => parser.RegisterSpecialSequence("name", null!));
    }

    [Fact]
    public void ParseArguments_SpecialSequence_UsesInstanceRegistry()
    {
        var parser = Compile("root = '--id', '\0', ? digit ? - '0';");
        parser.RegisterSpecialSequence("digit", char.IsDigit);
        Assert.Null(parser.ParseArguments("root", ["--id", "0"]));
        Assert.NotNull(parser.ParseArgumentsOrThrow("root", ["--id", "9"]));
    }
}
