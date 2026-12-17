using Abnf;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class StartupInputTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Load_SvgOutputInEitherPosition_ReturnsSourceAndDestination(bool optionFirst)
        {
            string path = Path.GetFullPath($"図 {Guid.NewGuid():N}.mmd");
            const string output = "変換 結果.svg";
            const string source = "flowchart TD\nA --> B";
            try
            {
                File.WriteAllText(path, source);
                var input = StartupInput.Load(optionFirst
                    ? ["--output", output, path] : [path, "--output", output]);
                Assert.Equal(new StartupInput(Path.GetFileName(path), source, OutputPath: output), input);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("input.mmd", "--output", "input.mmd")]
        [InlineData("same.svg", "--output", "same.svg")]
        [InlineData("--output", "out.svg", "--output")]
        [InlineData("input.mmd", "--output")]
        public void Load_InvalidOutput_ReturnsError(params string[] args)
        {
            var input = StartupInput.Load(args);
            Assert.NotNull(input.Error);
            Assert.Null(input.OutputPath);
        }

        [Theory]
        [InlineData(@"\\server\share\申請 フロー.mmd")]
        [InlineData(@"\\server\share\設計\申請.mmd")]
        [InlineData("//server/share/申請.mmd")]
        [InlineData(@"C:\図\申請.mmd")]
        public void Parse_FileArgument_PreservesFullPath(string path)
        {
            var parsed = AbnfCommandParser.ParseOrThrow(StartupInput.CommandRule, "arguments", [path]);

            Assert.Equal(path, parsed["mermaid-file"].Single().Value);
        }

        [Theory]
        [InlineData(@"\\server")]
        [InlineData(@"\\server\share")]
        [InlineData(@"\\server\share\")]
        public void Parse_IncompleteUncPath_RejectsArgument(string path)
        {
            Assert.Null(AbnfCommandParser.Parse(StartupInput.CommandRule, "arguments", [path]));
        }

        [Fact]
        public void Load_NoArguments_ReturnsEmptyInput()
        {
            Assert.Equal(new StartupInput(), StartupInput.Load([]));
        }

        [Theory]
        [InlineData("--help")]
        [InlineData("-h")]
        [InlineData("--help", "diagram.mmd")]
        [InlineData("-h", "diagram.mmd")]
        public void Load_HelpOption_ReturnsHelpMessage(params string[] args)
        {
            var input = StartupInput.Load(args);

            Assert.Equal(new StartupInput(Error: "ヘルプを表示します。"), input);
        }

        [Theory]
        [InlineData(true, "graph TD\n    A[開始] --> B[終了]\n")]
        [InlineData(false, "sequenceDiagram\r\n    A->>B: Hello")]
        [InlineData(false, "")]
        public void Load_ExistingFile_PreservesNameAndContent(bool relative, string source)
        {
            string name = $"テスト 図 {Guid.NewGuid():N}.mmd";
            string path = Path.GetFullPath(name);
            try
            {
                File.WriteAllText(path, source);

                var input = StartupInput.Load([relative ? name : path]);

                Assert.Equal(new StartupInput(name, source), input);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Load_MissingFile_ReturnsReadError()
        {
            string path = $"{Guid.NewGuid():N}.mmd";

            var input = StartupInput.Load([path]);

            Assert.StartsWith("ファイルを読み込めませんでした。", input.Error);
            Assert.Null(input.FileName);
            Assert.Null(input.Source);
        }

        [Fact]
        public void Load_TwoExistingFiles_ReturnsUsageError()
        {
            var directory = Directory.CreateTempSubdirectory();
            try
            {
                string first = Path.Combine(directory.FullName, "one.mmd");
                string second = Path.Combine(directory.FullName, "two.mmd");
                File.WriteAllText(first, "graph TD\nA --> B");
                File.WriteAllText(second, "graph LR\nC --> D");

                var input = StartupInput.Load([first, second]);

                AssertUsageError(input);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Theory]
        [InlineData("", "第1引数の末尾")]
        [InlineData("invalid\0name", "第1引数の8文字目「U+0000」")]
        [InlineData("図😀?.mmd", "第1引数の3文字目「?」")]
        [InlineData("folder/", "第1引数の末尾")]
        public void Load_MalformedPath_ReportsPosition(string path, string position)
        {
            var input = StartupInput.Load([path]);

            Assert.Contains(position, input.Error);
            Assert.Null(input.FileName);
            Assert.Null(input.Source);
        }

        [Fact]
        public void Load_InvalidSecondArgument_ReportsPositionWithinArgument()
        {
            var input = StartupInput.Load(["申請.mmd", "図*.mmd"]);

            Assert.Contains("第2引数の2文字目「*」", input.Error);
        }

        [Theory]
        [InlineData("one.mmd", "two.mmd")]
        [InlineData("--output", "out.svg")]
        public void Load_InvalidArguments_ReturnsUsageError(params string[] args)
        {
            var input = StartupInput.Load(args);

            AssertUsageError(input);
        }

        private static void AssertUsageError(StartupInput input)
        {
            Assert.StartsWith("ファイルは1つだけ", input.Error);
            Assert.Null(input.FileName);
            Assert.Null(input.Source);
        }
    }
}
