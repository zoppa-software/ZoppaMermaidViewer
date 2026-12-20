using Bnf;
using Ebnf;
using Xunit;

namespace Bnf.Tests;

public class EbnfParserTests
{
    private static EbnfByteParser Compile(string grammar) => new(EbnfParser.Parse(grammar));

    [Fact]
    public void Parse_ForwardReferenceAndNestedComment_PreservesRuleOrder()
    {
        var rules = EbnfParser.Parse("""
            (* 外側 (* 内側 *) *)
            list = item, { ",", item };
            item = "a" | "猫";
            """);
        Assert.Equal(new[] { "list", "item" }, rules.Select(rule => rule.Name));
        var parser = new EbnfByteParser(rules);
        var match = Assert.IsType<BnfByteMatch>(parser.Parse("list", "a,猫", out var end));
        Assert.Equal(5, end);
        Assert.Equal(new[] { "a", "猫" }, match[">item"].Select(child => child.Value));
        Assert.Equal((2, 3), (match.Children[1].Offset, match.Children[1].Length));
        Assert.Null(parser.Parse("list", "a,"));
    }

    [Theory]
    [InlineData("root = 'a' | 'b', 'c';", "a", true)]
    [InlineData("root = 'a' | 'b', 'c';", "bc", true)]
    [InlineData("root = 'a' | 'b', 'c';", "ac", false)]
    [InlineData("root = ['-'], 2 * ('a' | 'b');", "-ab", true)]
    [InlineData("root = ['-'], 2 * ('a' | 'b');", "a", false)]
    [InlineData("root = ['-'], 2 * ('a' | 'b');", "aaa", false)]
    [InlineData("root ::= ('a' | 'b')+ 'c'? .", "abbc", true)]
    [InlineData("root ::= ('a' | 'b')+ 'c'? .", "c", false)]
    [InlineData("root = 'a'*;", "", true)]
    [InlineData("root = 0 * 'a';", "", true)]
    [InlineData("root = { ['a'] };", "aa", true)]
    [InlineData("root = '';", "", true)]
    [InlineData("root = 'a''b';", "a'b", true)]
    [InlineData("root = \"a\"\"b\";", "a\"b", true)]
    [InlineData("root = '(* abc *)';", "(* abc *)", true)]
    [InlineData("root = 'a';", "A", false)]
    [InlineData("root = 'a';", "aa", false)]
    [InlineData("root = 'a';", " a", false)]
    [InlineData("root = '猫🐈';", "猫🐈", true)]
    [InlineData("root = root, 'b' | 'a';", "abb", true)]
    [InlineData("root = 'a', root | '!';", "aa!", true)]
    [InlineData("root = '(', [root], ')';", "(())", true)]
    [InlineData("root = root;", "x", false)]
    public void Parse_EbnfGrammar_MatchesEntireInput(string grammar, string text, bool expected)
    {
        Assert.Equal(expected, Compile(grammar).Parse("root", text) is not null);
    }

    [Fact]
    public void Parse_RuleNames_AreCaseSensitiveAndExcludeCoreRules()
    {
        var parser = Compile("Root = item, Item; item = 'a'; Item = 'b';");
        var root = Assert.IsType<BnfByteMatch>(parser.Parse("Root", "ab"));
        Assert.Equal("a", Assert.Single(root["item"]).Value);
        Assert.Equal("b", Assert.Single(root["Item"]).Value);
        Assert.Empty(root["ITEM"]);
        Assert.Null(parser.Parse("Root", "aa"));
        Assert.Throws<ArgumentException>(() => parser.Parse("root", "ab"));
        Assert.Throws<ArgumentException>(() => parser.Parse("DIGIT", "1"));
        Assert.Throws<EbnfParseException>(() => EbnfParser.Parse("root = DIGIT;"));
    }

    [Theory]
    [InlineData("", 1, 1)]
    [InlineData("a = 'x';\r\nb = unknown;", 2, 5)]
    [InlineData("a = 'x';\ra = 'y';", 2, 1)]
    [InlineData("a = 'x';\n  (* open", 2, 3)]
    [InlineData("a = 'x", 1, 5)]
    [InlineData("a = 'x'", 1, 8)]
    [InlineData("a = 'x',;", 1, 9)]
    [InlineData("a = ['x');", 1, 9)]
    [InlineData("a = 3 'x';", 1, 7)]
    [InlineData("a = 'x' | ;", 1, 11)]
    [InlineData("a 'x';", 1, 3)]
    [InlineData("a = ? special ;", 1, 5)]
    [InlineData("a = 'a' - ;", 1, 11)]
    public void Parse_InvalidGrammar_ReportsLocation(string grammar, int line, int column)
    {
        var error = Assert.Throws<EbnfParseException>(() => EbnfParser.Parse(grammar));
        Assert.Equal((line, column), (error.Line, error.Column));
        Assert.Contains($"{line} 行 {column} 列", error.Message);
    }

    [Fact]
    public void Parse_UnderscoreNames_SearchUsesEbnfRulesAtEveryLevel()
    {
        var parser = Compile("root = 2 * _item; _item = 'a';");
        var root = Assert.IsType<BnfByteMatch>(parser.Parse("root", "aa"));
        Assert.Equal(2, root[">_item"].Count);
        Assert.Empty(root["_item"]["_Item"]);
        Assert.Empty(root.Children[0]["_item"]);
        Assert.Empty(root["missing"]["_item"]);
    }

    [Fact]
    public void Parse_DeepNesting_ReportsGrammarError()
    {
        var grammar = "root = " + new string('(', 257) + "'x'" + new string(')', 257) + ";";
        Assert.Throws<EbnfParseException>(() => EbnfParser.Parse(grammar));
    }

    [Fact]
    public void Parse_NestingAtMaximumDepth_Succeeds()
    {
        var grammar = "root = " + new string('(', 256) + "'x'" + new string(')', 256) + ";";
        var parser = Compile(grammar);

        Assert.NotNull(parser.Parse("root", "x"));
    }

    [Fact]
    public void Parse_CommandArguments_SeparatesValuesAndReportsMismatch()
    {
        const string grammar = "command = '--name', '\0', name; name = '猫';";
        var match = EbnfCommandParser.ParseOrThrow(grammar, "command", ["--name", "猫"]);
        Assert.Equal("猫", Assert.Single(match["name"]).Value);
        Assert.Null(EbnfCommandParser.Parse(grammar, "command", ["--name\0猫"]));
        var error = Assert.Throws<System.Data.DataException>(() =>
            EbnfCommandParser.ParseOrThrow(grammar, "command", ["--name", "犬"]));
        Assert.Contains("第2引数", error.Message);
    }

    [Fact]
    public void Parse_PartialUtf8Match_ReportsByteOffset()
    {
        var parser = Compile("root = '猫abc';");
        Assert.Null(parser.Parse("root", "猫abX"u8.ToArray(), out var end));
        Assert.Equal(5, end);
        Assert.Equal("猫abc", parser.Parse("root", "猫abc"u8.ToArray())!.Value);
    }
}
