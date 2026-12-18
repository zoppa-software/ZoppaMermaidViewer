using System.Diagnostics;
using System.Text;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class StartupInputTests
    {
        [Fact]
        public void Load_SvgOutputBeforeInput_ReturnsSourceAndDestination()
        {
            const string option = "--svg-output";
            string path = Path.GetFullPath($"図 {Guid.NewGuid():N}.mmd");
            const string output = "変換 結果.svg";
            const string source = "flowchart TD\nA --> B";
            try
            {
                File.WriteAllText(path, source);
                var input = StartupInput.Load([option, output, path]);
                Assert.Equal(new StartupInput(Path.GetFileName(path), source, OutputPath: output), input);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("input.mmd", "out.png", "拡張子")]
        [InlineData("same.svg", "./same.svg", "別のファイル")]
        public void Load_InvalidOutput_ReturnsSpecificError(string path, string output, string reason)
        {
            var input = StartupInput.Load(["--svg-output", output, path]);

            Assert.Contains(reason, input.Error);
            Assert.Null(input.OutputPath);
        }

        [Fact]
        public void Load_NoArguments_ReturnsEmptyInput()
        {
            Assert.Equal(new StartupInput(), StartupInput.Load([]));
        }

        [Theory]
        [InlineData("--help")]
        [InlineData("-h", "diagram.mmd")]
        public void Load_HelpOption_SkipsReadingInput(params string[] args)
        {
            var input = StartupInput.Load(args);

            Assert.Equal(new StartupInput(ShowHelp: true), input);
        }

        [Theory]
        [InlineData("--help")]
        [InlineData("-h")]
        public async Task Startup_HelpOption_PrintsUsageAndExitsSuccessfully(string option)
        {
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ZoppaMermaidViewer.exe"))
            {
                ArgumentList = { option },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            }
            catch (TimeoutException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }

            Assert.Equal(0, process.ExitCode);
            Assert.Empty(await error);
            string help = await output;
            Assert.Contains("使い方", help);
            Assert.Contains("--help, -h", help);
            Assert.Contains("--svg-output sample.svg sample.mmd", help);
            Assert.Contains("--excel-output sample.xlsx sample.mmd", help);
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

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Load_MissingFile_ReturnsReadError(bool export)
        {
            string path = $"{Guid.NewGuid():N}.mmd";
            var input = StartupInput.Load(export ? ["--svg-output", "out.svg", path] : [path]);

            Assert.StartsWith("ファイルを読み込めませんでした。", input.Error);
            Assert.Null(input.FileName);
            Assert.Null(input.Source);
            Assert.Null(input.OutputPath);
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
        [InlineData("input.mmd", "--svg-output", "out.svg")]
        [InlineData("--svg-output", "out.svg")]
        [InlineData("input.mmd", "--svg-output")]
        [InlineData("--svg-output", "out.svg", "--svg-output")]
        public void Load_InvalidArguments_ReturnsUsageError(params string[] args)
        {
            var input = StartupInput.Load(args);

            Assert.StartsWith("ファイルは1つだけ", input.Error);
            Assert.Null(input.FileName);
            Assert.Null(input.Source);
        }
    }
}
