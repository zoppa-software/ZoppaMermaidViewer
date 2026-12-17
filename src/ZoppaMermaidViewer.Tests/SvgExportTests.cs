using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public sealed class SvgExportTests : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
        private const string InputName = "申請 フロー.mmd";
        private const string OutputName = "変換 結果.svg";
        private string OutputPath => Path.Combine(directory.FullName, OutputName);

        [Fact]
        public async Task Export_SavedDiagram_WritesSvgWithJapaneseLabels()
        {
            var document = new MermaidDocument("flowchart LR\nA[申請] --> B[承認]", """{"theme":"dark"}""");
            var result = await ExportAsync(document.Compose());

            Assert.True(result.ExitCode == 0, result.Error);
            var svg = XElement.Load(OutputPath);
            XNamespace ns = "http://www.w3.org/2000/svg";
            Assert.Equal(ns + "svg", svg.Name);
            Assert.NotNull(svg.Attribute("viewBox"));
            var labels = svg.Descendants(ns + "text").Select(node => node.Value).ToArray();
            Assert.Contains("申請", labels);
            Assert.Contains("承認", labels);
        }

        [Theory]
        [InlineData("not a diagram")]
        [InlineData(" \r\n\t")]
        public async Task Export_InvalidDiagram_ReportsFailureAndPreservesExistingFile(string source)
        {
            const string original = "<svg><!-- original --></svg>";
            await File.WriteAllTextAsync(OutputPath, original);

            var result = await ExportAsync(source);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("SVG 出力エラー", result.Error);
            Assert.Equal(original, await File.ReadAllTextAsync(OutputPath));
        }

        [Fact]
        public async Task Export_OverCharacterLimit_RejectsInputWithoutCreatingFile()
        {
            var result = await ExportAsync("graph TD\nA-->B".PadRight(40001));

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("40,000", result.Error);
            Assert.False(File.Exists(OutputPath));
        }

        private async Task<(int ExitCode, string Error)> ExportAsync(string source)
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, InputName), source);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ZoppaMermaidViewer.exe"))
            {
                WorkingDirectory = directory.FullName,
                ArgumentList = { InputName, "--output", OutputName },
                UseShellExecute = false,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };
            using var process = Process.Start(start) ?? throw new InvalidOperationException("アプリを起動できませんでした。");
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            }
            catch (TimeoutException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw;
            }
            return (process.ExitCode, await error);
        }

        public void Dispose()
        {
            directory.Delete(recursive: true);
        }
    }
}
