using Abnf;
using Bnf;
using Ebnf;
using Xunit;

namespace Bnf.Tests
{
    public class BnfIntegrationTests
    {
        [Fact]
        public void Parse_BothGrammars_ShareRuleAndMatchTypes()
        {
            IReadOnlyList<BnfRule> abnf = AbnfParser.Parse("root = item\r\nitem = \"abc\"\r\n");
            IReadOnlyList<BnfRule> ebnf = EbnfParser.Parse("root = item; item = 'abc';");
            Assert.IsType<BnfReference>(abnf[0].Expression);
            Assert.IsType<BnfReference>(ebnf[0].Expression);

            BnfByteParser[] parsers = [new AbnfByteParser(abnf), new EbnfByteParser(ebnf)];
            foreach (var parser in parsers)
            {
                var match = Assert.IsType<BnfByteMatch>(parser.Parse("root", "abc", out var end));
                Assert.Equal(3, end);
                BnfByteMatchList items = match[">item"];
                Assert.Equal("abc", Assert.Single(items).Value);
                Assert.Equal("abc", parser.ParseArgumentsOrThrow("root", ["abc"]).Value);
            }
            Assert.NotNull(parsers[0].Parse("ROOT", "ABC"));
            Assert.Null(parsers[1].Parse("root", "ABC"));
            Assert.Throws<ArgumentException>(() => parsers[1].Parse("ROOT", "abc"));
        }

        [Fact]
        public void Parse_InvalidGrammars_ReportLocationsThroughCommonBase()
        {
            BnfParseException abnf = Assert.Throws<AbnfParseException>(() => AbnfParser.Parse("!"));
            BnfParseException ebnf = Assert.Throws<EbnfParseException>(() => EbnfParser.Parse("!"));
            Assert.Equal((1, 1), (abnf.Line, abnf.Column));
            Assert.Equal((1, 1), (ebnf.Line, ebnf.Column));
        }

        [Fact]
        public void ParserEntryPoints_NullRulesAndRuleNames_ThrowArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>("rules", () => new AbnfByteParser(null!));
            Assert.Throws<ArgumentNullException>("rules", () => new EbnfByteParser(null!));

            var abnf = new AbnfByteParser(AbnfParser.Parse("root = \"a\""));
            var ebnf = new EbnfByteParser(EbnfParser.Parse("root = 'a';"));
            Assert.Throws<ArgumentNullException>("ruleName", () => abnf.Parse(null!, "a"));
            Assert.Throws<ArgumentNullException>("ruleName", () => ebnf.Parse(null!, "a"));
        }

        [Fact]
        public void Assembly_GrammarEntryPoints_UseSingleLibrary()
        {
            var library = typeof(BnfByteParser).Assembly;
            Assert.Equal("Bnf", library.GetName().Name);
            Assert.Same(library, typeof(AbnfParser).Assembly);
            Assert.Same(library, typeof(EbnfParser).Assembly);
        }
    }
}
