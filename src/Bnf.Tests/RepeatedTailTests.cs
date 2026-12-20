using Abnf;
using Ebnf;
using System.Text;
using Xunit;

namespace Bnf.Tests
{
    public class RepeatedTailTests
    {
        private static BnfByteParser Compile(bool ebnf, bool referenced)
        {
            // 別規則から参照させると、途中の一致も保持する汎用経路で照合される。
            if (ebnf)
            {
                return new EbnfByteParser(EbnfParser.Parse(
                    "root = item, { sep, item }; item = 'a' | 'ab' | 'abx'; sep = ',' | ',,';"
                    + (referenced ? "outer = root;" : "")));
            }
            return new AbnfByteParser(AbnfParser.Parse(
                "root = item *(sep item)\r\nitem = \"a\" / \"ab\" / \"abx\"\r\nsep = \",\" / \",,\"\r\n"
                + (referenced ? "outer = ROOT\r\n" : "")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Parse_AmbiguousList_PreservesTreeAndFurthestByte(bool ebnf)
        {
            var parser = Compile(ebnf, false);
            var baseline = Compile(ebnf, true);
            foreach (var input in new[] { "", "a", "abx", "a,ab,,abx,a", "a,", "ab,,?", "a,abx,ab!" })
            {
                var bytes = Encoding.UTF8.GetBytes(input);
                var expected = baseline.Parse("root", bytes, out int end);
                var actual = parser.Parse("root", bytes, out int offset);
                Assert.Equal(end, offset);
                Assert.Equal(expected?.ToTreeString(), actual?.ToTreeString());
                Assert.Equal(expected?.ToTreeString(), parser.Parse("root", bytes)?.ToTreeString());
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Parse_LongList_PreservesAllChildren(bool ebnf)
        {
            var parser = Compile(ebnf, false);
            var match = parser.Parse("root", string.Join(",", Enumerable.Repeat("ab", 200)));
            Assert.NotNull(match);
            Assert.Equal(399, match.Children.Count);
            Assert.Equal(200, match[">item"].Count);
        }

        [Theory]
        [InlineData("")]
        [InlineData("a,a,")]
        [InlineData("aaaaaaaa,a")]
        [InlineData("aaaaaaaaa,a")]
        [InlineData("aaaaaaaaaa,?")]
        public void Parse_NullableAndManyPrefixes_MatchesGeneralSearch(string input)
        {
            const string grammar = "root = item, { sep, item }; item = { 'a' }; sep = [ ',' ];";
            var parser = new EbnfByteParser(EbnfParser.Parse(grammar));
            var baseline = new EbnfByteParser(EbnfParser.Parse(grammar + " outer = root;"));
            var bytes = Encoding.UTF8.GetBytes(input);
            var expected = baseline.Parse("root", bytes, out int end);
            var result = parser.Parse("root", bytes, out int offset);
            Assert.Equal(end, offset);
            Assert.Equal(expected?.ToTreeString(), result?.ToTreeString());
        }

        [Fact]
        public void Parse_EbnfSpecialAndException_RejectsExcludedItem()
        {
            var parser = new EbnfByteParser(EbnfParser.Parse(
                "root = item, { sep, item }; item = ? letter ? - 'x'; sep = ',';"));
            parser.RegisterSpecialSequence("letter", char.IsLetter);
            Assert.NotNull(parser.Parse("root", "a,猫,b"));
            Assert.Null(parser.Parse("root", "a,x,b"));
        }
    }
}
