using System.Diagnostics;
using System.IO.Compression;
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

        [Fact]
        public async Task ExcelExport_SequenceDiagram_ParticipantLabelsContrastWithBoxes()
        {
            const string file = "sequence.xlsx";
            const string source = "sequenceDiagram\n    participant id1 as text \n    participant id2 as text \n    id1 <<->> id2:";
            var document = new MermaidDocument(source, MermaidDocument.DefaultSettings);
            var result = await ExportAsync(document.Compose(), "--excel-output", file);
            Assert.True(result.ExitCode == 0, result.Error);

            using var archive = ZipFile.OpenRead(Path.Combine(directory.FullName, file));
            using var stream = archive.GetEntry("xl/drawings/drawing1.xml")!.Open();
            var drawing = XElement.Load(stream);
            XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            var boxes = drawing.Descendants(xdr + "spPr")
                .Where(shape => (string?)shape.Element(a + "prstGeom")?.Attribute("prst") == "roundRect")
                .Select(shape => (string)shape.Element(a + "solidFill")!.Element(a + "srgbClr")!.Attribute("val")!)
                .ToArray();
            var labels = drawing.Descendants(a + "r").Where(run => run.Element(a + "t")?.Value == "text").ToArray();
            Assert.Equal(4, boxes.Length);
            Assert.Equal(4, labels.Length);
            Assert.All(labels, label =>
            {
                var ink = (string)label.Element(a + "rPr")!.Element(a + "solidFill")!.Element(a + "srgbClr")!.Attribute("val")!;
                Assert.DoesNotContain(ink, boxes);
                Assert.Equal("000000", ink);
            });
        }

        [Fact]
        public async Task ExcelExport_Flowchart_WritesEditableShapesAndConnectors()
        {
            const string file = "申請 フロー.xlsx";
            var result = await ExportAsync("flowchart LR\nA[申請] -->|はい| B{確認} --> C((完了))", "--excel-output", file);
            Assert.True(result.ExitCode == 0, result.Error);

            using var archive = ZipFile.OpenRead(Path.Combine(directory.FullName, file));
            XNamespace sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
            using (var manifest = archive.GetEntry("[Content_Types].xml")!.Open())
            {
                var overrides = XElement.Load(manifest).Elements(types + "Override");
                Assert.Contains(overrides, item => (string?)item.Attribute("PartName") == "/xl/workbook.xml");
            }
            using (var workbook = archive.GetEntry("xl/workbook.xml")!.Open())
            {
                Assert.Single(XElement.Load(workbook).Descendants(sheet + "workbookView"));
            }
            var entry = archive.GetEntry("xl/drawings/drawing1.xml");
            Assert.NotNull(entry);
            using var stream = entry.Open();
            var drawing = XElement.Load(stream);
            XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            Assert.Empty(drawing.Descendants(xdr + "pic"));
            Assert.NotEmpty(drawing.Elements(xdr + "twoCellAnchor"));
            Assert.All(drawing.Descendants(xdr + "from").Concat(drawing.Descendants(xdr + "to")), origin =>
            {
                Assert.InRange((long)origin.Element(xdr + "colOff")!, 0, 64 * 9525 - 1);
                Assert.InRange((long)origin.Element(xdr + "rowOff")!, 0, 20 * 9525 - 1);
            });
            var labels = drawing.Descendants(xdr + "sp").Where(s => s.Descendants(a + "t").Any())
                .ToDictionary(s => s.Descendants(a + "t").First().Value,
                    s => (string?)s.Descendants(a + "prstGeom").Single().Attribute("prst"));
            Assert.Equal("rect", labels["申請"]);
            Assert.Equal("diamond", labels["確認"]);
            Assert.Equal("ellipse", labels["完了"]);
            Assert.Contains("はい", labels.Keys);
            var connectors = drawing.Descendants(xdr + "cxnSp").ToArray();
            Assert.Equal(2, connectors.Length);
            Assert.All(connectors, edge =>
            {
                Assert.Single(edge.Descendants(a + "tailEnd"));
                Assert.Single(edge.Descendants(a + "stCxn"));
                Assert.Single(edge.Descendants(a + "endCxn"));
                Assert.Equal("straightConnector1", (string?)edge.Descendants(a + "prstGeom").Single().Attribute("prst"));
            });
        }

        [Fact]
        public async Task ExcelExport_ApprovalLoop_UsesStandardConnectorsWithValidShapeReferences()
        {
            const string source = """
                flowchart LR
                    A["申請を提出"] --> B{"承認する？"}
                    B -->|はい| C["結果を通知"]
                    B -->|いいえ| D["申請を修正"]
                    D --> A
                """;
            var result = await ExportAsync(source, "--excel-output", "approval.xlsx");
            Assert.True(result.ExitCode == 0, result.Error);
            using var archive = ZipFile.OpenRead(Path.Combine(directory.FullName, "approval.xlsx"));
            using var stream = archive.GetEntry("xl/drawings/drawing1.xml")!.Open();
            var drawing = XElement.Load(stream);
            XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            var nodeIds = drawing.Descendants(xdr + "sp")
                .Select(node => (int)node.Descendants(xdr + "cNvPr").Single().Attribute("id")!).ToHashSet();
            var edges = drawing.Descendants(xdr + "cxnSp").ToArray();
            Assert.Equal(4, edges.Length);
            Assert.All(edges, edge =>
            {
                Assert.Empty(edge.Descendants(a + "custGeom"));
                Assert.Single(edge.Descendants(a + "tailEnd"));
                var sites = edge.Descendants(a + "stCxn").Concat(edge.Descendants(a + "endCxn"));
                Assert.NotEmpty(sites);
                Assert.All(sites, site => Assert.Contains((int)site.Attribute("id")!, nodeIds));
            });
            Assert.Contains(edges, edge => (string?)edge.Descendants(a + "prstGeom").Single().Attribute("prst") == "bentConnector5"
                && (bool?)edge.Descendants(a + "xfrm").Single().Attribute("flipH") == true);
        }

        private async Task<(int ExitCode, string Error)> ExportAsync(string source,
            string option = "--svg-output", string output = OutputName)
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, InputName), source);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ZoppaMermaidViewer.exe"))
            {
                WorkingDirectory = directory.FullName,
                ArgumentList = { option, output, InputName },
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
