using Abnf;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class AbnfNumericWidthTests
    {
        private static AbnfByteParser CreateParser(string expression) =>
            new AbnfByteParser(AbnfParser.Parse($"root = {expression}"));

        [Fact]
        public void SingleValue_ThreeBytes_UsesMinimumWidth()
        {
            var parser = CreateParser("%x010000");

            Assert.NotNull(parser.Parse("root", new byte[] { 0x01, 0x00, 0x00 }));
            Assert.Null(parser.Parse("root", new byte[] { 0x01, 0x00 }));
        }

        [Fact]
        public void Range_EightBytes_MatchesFullWidthValue()
        {
            var parser = CreateParser("%x0000000000000000-FFFFFFFFFFFFFFFF");

            Assert.NotNull(parser.Parse("root", new byte[] { 0x80, 0, 0, 0, 0, 0, 0, 0 }));
            Assert.Null(parser.Parse("root", new byte[] { 0x80, 0, 0, 0, 0, 0, 0 }));
        }

        [Theory]
        [InlineData(new byte[] { 0x01, 0x00 }, true)]
        [InlineData(new byte[] { 0x01, 0xFF }, true)]
        [InlineData(new byte[] { 0x00, 0xFF }, false)]
        [InlineData(new byte[] { 0x02, 0x00 }, false)]
        [InlineData(new byte[] { 0x01 }, false)]
        public void Range_TwoBytes_MatchesBigEndianValue(byte[] input, bool expected)
        {
            var parser = CreateParser("%x0100-01FF");

            var match = parser.Parse("root", input);

            Assert.Equal(expected, match is not null);
        }

        [Fact]
        public void Concatenation_MultiByteValues_MatchesEachValueWithItsWidth()
        {
            var parser = CreateParser("%x0100.0200");

            Assert.NotNull(parser.Parse("root", new byte[] { 0x01, 0x00, 0x02, 0x00 }));
            Assert.Null(parser.Parse("root", new byte[] { 0x01, 0x00, 0x02 }));
        }

        [Fact]
        public void SingleValue_MultiByte_MatchesBigEndianBytes()
        {
            var parser = CreateParser("%x3042");

            Assert.NotNull(parser.Parse("root", new byte[] { 0x30, 0x42 }));
            Assert.Null(parser.Parse("root", new byte[] { 0x42, 0x30 }));
        }

        [Fact]
        public void Range_OneByte_StillMatchesSingleByte()
        {
            var parser = CreateParser("%x30-39");

            Assert.NotNull(parser.Parse("root", new byte[] { 0x35 }));
            Assert.Null(parser.Parse("root", new byte[] { 0x41 }));
        }

        [Fact]
        public void Value_64Bits_IsAccepted()
        {
            var parser = CreateParser("%xFFFFFFFFFFFFFFFF");

            Assert.NotNull(parser.Parse("root", new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }));
        }

        [Fact]
        public void Value_Over64Bits_IsSyntaxError()
        {
            Assert.Throws<AbnfParseException>(() => AbnfParser.Parse("root = %x010000000000000000"));
        }
    }
}
