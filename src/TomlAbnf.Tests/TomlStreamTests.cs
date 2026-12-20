using System.Text;
using Toml;
using Xunit;

namespace TomlAbnf.Tests
{
    public class TomlStreamTests
    {
        private static readonly TomlParser Parser = TomlParser.Create();

        private sealed class ChunkStream(byte[] bytes) : MemoryStream(bytes)
        {
            public override bool CanSeek => false;
            public override long Length => throw new NotSupportedException();
            public override int Read(byte[] buffer, int offset, int count)
                => base.Read(buffer, offset, Math.Min(count, 1));
        }

        [Fact]
        public void ParseDocument_SingleByteReads_PreservesMultilineAndTableScope()
        {
            const string text = "[[a]]\r\nx=[1, # ]\r\n2]\r\ns=\"\"\"猫#\r\n[abc]\"\"\"\r\n[[a]]\ns='end'";
            using var input = new ChunkStream(Encoding.UTF8.GetBytes(text));
            var doc = Parser.ParseDocument(input);
            Assert.True(input.CanRead);
            var entries = Assert.IsType<TomlArray>(Assert.Single(doc["a"]));
            var first = Assert.IsType<TomlTable>(entries[0]);
            Assert.Equal(2, Assert.IsType<TomlArray>(first.Values["x"]).Items.Count);
            Assert.Equal("猫#\n[abc]", Assert.IsType<TomlScalar>(first.Values["s"]).Value);
            Assert.Equal("end", Assert.IsType<TomlScalar>(Assert.IsType<TomlTable>(entries[1]).Values["s"]).Value);
        }

        [Theory]
        [InlineData("# 猫\r\na=1\r\na=2")]
        [InlineData("a=1\nb={x=1,x=2}")]
        [InlineData("a=1\nb=[1,\n")]
        [InlineData("a=1\nb='''abc\n")]
        public void ParseDocument_InvalidStream_ReportsAbsoluteByteOffset(string text)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
            var expected = Assert.Throws<FormatException>(() => Parser.ParseDocument(text));
            Assert.Equal(expected.Message, Assert.Throws<FormatException>(() => Parser.ParseDocument(input)).Message);
            Assert.True(input.CanRead);
        }

        [Fact]
        public void TryParseStatements_NonSeekableStream_NotifiesBeforeEndOfInput()
        {
            using var input = new ChunkStream("x=1\ny=2"u8.ToArray());
            var starts = new List<long>();
            Assert.True(Parser.TryParseStatements(input, (_, start) =>
            {
                starts.Add(start);
                if (start == 0)
                {
                    Assert.Equal(4, input.Position);
                }
            }, out long offset));
            Assert.Equal(new long[] { 0, 4 }, starts);
            Assert.Equal(7, offset);
        }
    }
}
