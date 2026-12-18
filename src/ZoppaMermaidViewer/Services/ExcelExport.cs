using Microsoft.Web.WebView2.Core;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace ZoppaMermaidViewer
{
    internal static class ExcelExport
    {
        private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
        private static readonly XNamespace Art = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        private sealed record Shape(string Kind, double X, double Y, double Width, double Height,
            string? Fill, string? Stroke, double Weight, bool Dashed, bool ArrowStart, bool ArrowEnd,
            string? Text, string? Ink, double Size, bool Bold, string? Path, double[]? Matrix, int[]?[]? Connections,
            bool FlipH, bool FlipV, int[]? Adjustments);

        public static async Task SaveAsync(CoreWebView2 core, string path)
        {
            var json = await core.ExecuteScriptAsync("window.excelShapes()");
            var shapes = JsonSerializer.Deserialize<Shape[]>(json, JsonSerializerOptions.Web);
            if (shapes == null || shapes.Length == 0)
            {
                throw new InvalidDataException("出力できる図形がありません。");
            }
            var bytes = await Task.Run(() => CreateWorkbook(shapes));
            await File.WriteAllBytesAsync(path, bytes);
        }

        private static byte[] CreateWorkbook(Shape[] shapes)
        {
            using var stream = new MemoryStream();
            using (var package = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                const string book = "xl/workbook.xml";
                const string sheet = "xl/worksheets/sheet1.xml";
                const string drawing = "xl/drawings/drawing1.xml";
                XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
                XElement ContentType(string path, string type) => new(types + "Override",
                    new XAttribute("PartName", "/" + path),
                    new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.{type}+xml"));
                Write("[Content_Types].xml", new XElement(types + "Types",
                    new XElement(types + "Default", new XAttribute("Extension", "rels"),
                        new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(types + "Default", new XAttribute("Extension", "xml"),
                        new XAttribute("ContentType", "application/xml")),
                    ContentType(book, "spreadsheetml.sheet.main"),
                    ContentType(sheet, "spreadsheetml.worksheet"), ContentType(drawing, "drawing")));
                Relationship("_rels/.rels", "officeDocument", book);
                Relationship("xl/_rels/workbook.xml.rels", "worksheet", "worksheets/sheet1.xml");
                Relationship("xl/worksheets/_rels/sheet1.xml.rels", "drawing", "../drawings/drawing1.xml");
                Write(book, new XElement(Sheet + "workbook", new XAttribute(XNamespace.Xmlns + "r", Rel),
                    new XElement(Sheet + "bookViews", new XElement(Sheet + "workbookView", new XAttribute("activeTab", 0))),
                    new XElement(Sheet + "sheets", new XElement(Sheet + "sheet",
                        new XAttribute("name", "Mermaid"), new XAttribute("sheetId", 1), new XAttribute(Rel + "id", "rId1")))));
                Write(sheet, new XElement(Sheet + "worksheet", new XAttribute(XNamespace.Xmlns + "r", Rel),
                    new XElement(Sheet + "sheetViews", new XElement(Sheet + "sheetView",
                        new XAttribute("showGridLines", 0), new XAttribute("workbookViewId", 0))),
                    new XElement(Sheet + "sheetFormatPr", new XAttribute("defaultRowHeight", 15)),
                    new XElement(Sheet + "cols", new XElement(Sheet + "col", new XAttribute("min", 1),
                        new XAttribute("max", 16384), new XAttribute("width", 9.140625), new XAttribute("customWidth", 1))),
                    new XElement(Sheet + "sheetData"),
                    new XElement(Sheet + "drawing", new XAttribute(Rel + "id", "rId1"))));
                double left = shapes.Min(s => s.X) - 20;
                double top = shapes.Min(s => s.Y) - 20;
                Write(drawing, new XElement(Drawing + "wsDr",
                    new XAttribute(XNamespace.Xmlns + "xdr", Drawing),
                    new XAttribute(XNamespace.Xmlns + "a", Art),
                    shapes.Select((s, index) => Anchor(s, index + 2, left, top))));

                void Relationship(string path, string type, string target)
                {
                    XNamespace ns = "http://schemas.openxmlformats.org/package/2006/relationships";
                    Write(path, new XElement(ns + "Relationships", new XElement(ns + "Relationship",
                        new XAttribute("Id", "rId1"), new XAttribute("Type", Rel.NamespaceName + "/" + type),
                        new XAttribute("Target", target))));
                }

                void Write(string path, XElement xml)
                {
                    using var entry = package.CreateEntry(path).Open();
                    xml.Save(entry, SaveOptions.DisableFormatting);
                }
            }
            return stream.ToArray();
        }

        // CSS の 1 px は 96 dpi で 9,525 EMU。
        private static long Emu(double pixels) => checked((long)Math.Round(pixels * 9525));

        private static XElement Paint(string? rgb) => rgb == null ? new XElement(Art + "noFill")
            : new XElement(Art + "solidFill", new XElement(Art + "srgbClr", new XAttribute("val", rgb)));

        private static XElement Anchor(Shape s, int id, double left, double top)
        {
            long x = Emu(s.X - left), y = Emu(s.Y - top);
            long width = Emu(s.Width), height = Emu(s.Height);
            bool connector = s.Kind is "straightConnector1" or "bentConnector3" or "bentConnector5";
            string tag = connector ? "CxnSp" : "Sp";
            var properties = new XElement(Drawing + "spPr",
                new XElement(Art + "xfrm",
                    s.FlipH ? new XAttribute("flipH", 1) : null, s.FlipV ? new XAttribute("flipV", 1) : null,
                    new XElement(Art + "off", new XAttribute("x", x), new XAttribute("y", y)),
                    new XElement(Art + "ext", new XAttribute("cx", width), new XAttribute("cy", height))),
                s.Kind == "custom" ? GeometryFor(s) : new XElement(Art + "prstGeom",
                    new XAttribute("prst", s.Kind == "text" ? "rect" : s.Kind),
                    new XElement(Art + "avLst", s.Adjustments?.Select((value, i) => new XElement(Art + "gd",
                        new XAttribute("name", $"adj{i + 1}"), new XAttribute("fmla", $"val {value}"))))),
                Paint(s.Fill),
                new XElement(Art + "ln", new XAttribute("w", Emu(s.Weight)), Paint(s.Stroke),
                    s.Dashed ? new XElement(Art + "prstDash", new XAttribute("val", "dash")) : null,
                    s.ArrowStart ? new XElement(Art + "headEnd", new XAttribute("type", "triangle")) : null,
                    s.ArrowEnd ? new XElement(Art + "tailEnd", new XAttribute("type", "triangle")) : null));
            var shape = new XElement(Drawing + (connector ? "cxnSp" : "sp"),
                new XElement(Drawing + ("nv" + tag + "Pr"),
                    new XElement(Drawing + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"Mermaid {id}")),
                    new XElement(Drawing + ("cNv" + tag + "Pr"), s.Kind == "text" ? new XAttribute("txBox", 1) : null,
                        s.Connections?.Select((site, i) => site == null ? null :
                            new XElement(Art + (i == 0 ? "stCxn" : "endCxn"),
                                new XAttribute("id", site[0]), new XAttribute("idx", site[1]))))),
                properties, !connector && s.Text != null ? TextBody(s) : null);
            // 既定フォントの列幅 64 px、行高 15 pt (20 px) を基準にセル内の位置を求める。
            long columnWidth = Emu(64), rowHeight = Emu(20);
            XElement Marker(string name, long px, long py) => new(Drawing + name,
                new XElement(Drawing + "col", px / columnWidth), new XElement(Drawing + "colOff", px % columnWidth),
                new XElement(Drawing + "row", py / rowHeight), new XElement(Drawing + "rowOff", py % rowHeight));
            return new XElement(Drawing + "twoCellAnchor", new XAttribute("editAs", "oneCell"),
                Marker("from", x, y), Marker("to", x + width, y + height), shape, new XElement(Drawing + "clientData"));
        }

        private static XElement TextBody(Shape s) => new XElement(Drawing + "txBody",
            new XElement(Art + "bodyPr", new XAttribute("anchor", "ctr"), new XAttribute("wrap", "none"),
                new[] { "lIns", "rIns", "tIns", "bIns" }.Select(name => new XAttribute(name, 0))),
            new XElement(Art + "lstStyle"),
            s.Text!.Split('\n').Select(line => new XElement(Art + "p",
                new XElement(Art + "pPr", new XAttribute("algn", "ctr")),
                new XElement(Art + "r", new XElement(Art + "rPr",
                    new XAttribute("sz", Math.Clamp((int)Math.Round(s.Size * 75), 100, 400000)),
                    new XAttribute("b", s.Bold), Paint(s.Ink),
                    new XElement(Art + "latin", new XAttribute("typeface", "Yu Gothic UI")),
                    new XElement(Art + "ea", new XAttribute("typeface", "Yu Gothic UI"))),
                    new XElement(Art + "t", line)))));

        private static XElement GeometryFor(Shape s)
        {
            var m = s.Matrix!;
            var transform = new Matrix(m[0], m[1], m[2], m[3], m[4] - s.X, m[5] - s.Y);
            var geometry = Geometry.Parse(s.Path!).GetFlattenedPathGeometry(0.25, ToleranceType.Absolute);
            var path = new XElement(Art + "path", new XAttribute("w", Math.Max(1, Emu(s.Width))),
                new XAttribute("h", Math.Max(1, Emu(s.Height))));
            void Add(string command, Point point)
            {
                var p = transform.Transform(point);
                path.Add(new XElement(Art + command, new XElement(Art + "pt",
                    new XAttribute("x", Emu(p.X)), new XAttribute("y", Emu(p.Y)))));
            }
            foreach (var figure in geometry.Figures)
            {
                Add("moveTo", figure.StartPoint);
                foreach (var segment in figure.Segments)
                {
                    if (segment is LineSegment line) Add("lnTo", line.Point);
                    if (segment is PolyLineSegment poly)
                    {
                        foreach (var point in poly.Points) Add("lnTo", point);
                    }
                }
                if (figure.IsClosed) path.Add(new XElement(Art + "close"));
            }
            return new XElement(Art + "custGeom", new XElement(Art + "avLst"),
                new XElement(Art + "gdLst"), new XElement(Art + "ahLst"), new XElement(Art + "cxnLst"),
                new XElement(Art + "rect", new XAttribute("l", "l"), new XAttribute("t", "t"),
                    new XAttribute("r", "r"), new XAttribute("b", "b")), new XElement(Art + "pathLst", path));
        }
    }
}
