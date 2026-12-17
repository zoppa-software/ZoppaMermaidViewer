using System.Globalization;
using System.Xml.Linq;

namespace MermaidSvgWpf;

internal static class SvgExport
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private const string BorderColor = "#28253D";
    private const string FillColor = "#ffffff";
    private const double HalfBorderWidth = 1;

    public static string PrepareForOffice(string source)
    {
        var document = XDocument.Parse(source, LoadOptions.PreserveWhitespace);
        if (document.Root is not { } root || root.Name != Svg + "svg")
            return source;

        string selector = "#" + (string?)root.Attribute("id") + " .node";
        string defaultRule = $"{selector} rect,{selector} circle,{selector} ellipse," +
            $"{selector} polygon,{selector} path{{fill:{FillColor};stroke:{BorderColor};stroke-width:2px;}}";
        if (!root.Elements(Svg + "style").Any(style => style.Value.IndexOf(defaultRule, StringComparison.Ordinal) >= 0))
            return source;

        bool changed = false;
        foreach (var shape in root.Descendants().ToList())
        {
            if (shape.Parent is not { } node || node.Name != Svg + "g" ||
                (string?)node.Attribute("class") is not ("node default" or "node default default") ||
                (string?)node.Attribute("data-look") != "neo" ||
                node.Attribute("data-color-id") is not null ||
                !string.IsNullOrWhiteSpace((string?)shape.Attribute("style")))
                continue;

            if (shape.Name == Svg + "rect")
                changed |= ConvertRectangle(shape);
            else if (shape.Name == Svg + "polygon")
                changed |= ConvertDiamond(shape);
        }

        return changed ? document.ToString(SaveOptions.DisableFormatting) : source;
    }

    private static bool ConvertRectangle(XElement rect)
    {
        if ((string?)rect.Attribute("class") != "basic label-container" ||
            rect.Attribute("rx") is not null || rect.Attribute("ry") is not null ||
            !TryReadNumber(rect, "x", out double x) ||
            !TryReadNumber(rect, "y", out double y) ||
            !TryReadNumber(rect, "width", out double width) ||
            !TryReadNumber(rect, "height", out double height) ||
            width <= 2 * HalfBorderWidth || height <= 2 * HalfBorderWidth)
            return false;

        var outer = new XElement(Svg + "rect");
        SetRectangle(outer, x, y, width, height, HalfBorderWidth);
        SetRectangle(rect, x, y, width, height, -HalfBorderWidth);
        AddFilledBorder(rect, outer);
        return true;
    }

    private static bool ConvertDiamond(XElement polygon)
    {
        if ((string?)polygon.Attribute("class") != "label-container")
            return false;

        string[] values = ((string?)polygon.Attribute("points") ?? "")
            .Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != 8)
            return false;

        var points = new (double X, double Y)[4];
        for (int i = 0; i < points.Length; i++)
        {
            if (!TryReadNumber(values[2 * i], out double x) ||
                !TryReadNumber(values[2 * i + 1], out double y))
                return false;
            points[i] = (x, y);
        }

        double left = points.Min(p => p.X);
        double right = points.Max(p => p.X);
        double top = points.Min(p => p.Y);
        double bottom = points.Max(p => p.Y);
        double halfWidth = (right - left) / 2;
        double halfHeight = (bottom - top) / 2;
        double centerX = left + halfWidth;
        double centerY = top + halfHeight;
        var vertices = new HashSet<(double, double)>
        {
            (left, centerY), (centerX, top), (right, centerY), (centerX, bottom)
        };
        if (halfWidth <= 0 || halfHeight <= 0 || !vertices.SetEquals(points) ||
            (points[0].X == centerX) != (points[2].X == centerX))
            return false;

        // 内接円の半径を基準に拡縮し、各辺を同じ距離だけ平行移動する。
        double radius = halfWidth * halfHeight /
            Math.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight);
        if (double.IsNaN(radius) || double.IsInfinity(radius) || radius <= HalfBorderWidth)
            return false;

        var outer = new XElement(Svg + "polygon", polygon.Attribute("transform"));
        string ScalePoints(double scale) => string.Join(" ", points.Select(p =>
            FormattableString.Invariant(
                $"{centerX + (p.X - centerX) * scale},{centerY + (p.Y - centerY) * scale}")));

        double offset = HalfBorderWidth / radius;
        outer.SetAttributeValue("points", ScalePoints(1 + offset));
        polygon.SetAttributeValue("points", ScalePoints(1 - offset));
        AddFilledBorder(polygon, outer);
        return true;
    }

    private static bool TryReadNumber(XElement element, string name, out double value) =>
        TryReadNumber((string?)element.Attribute(name), out value);

    private static bool TryReadNumber(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        !double.IsNaN(value) && !double.IsInfinity(value);

    private static void SetRectangle(XElement rect, double x, double y,
        double width, double height, double outset)
    {
        rect.SetAttributeValue("x", (x - outset).ToString(CultureInfo.InvariantCulture));
        rect.SetAttributeValue("y", (y - outset).ToString(CultureInfo.InvariantCulture));
        rect.SetAttributeValue("width", (width + 2 * outset).ToString(CultureInfo.InvariantCulture));
        rect.SetAttributeValue("height", (height + 2 * outset).ToString(CultureInfo.InvariantCulture));
    }

    private static void AddFilledBorder(XElement inner, XElement outer)
    {
        SetFill(outer, BorderColor);
        SetFill(inner, FillColor);
        inner.AddBeforeSelf(outer);
    }

    private static void SetFill(XElement shape, string fill)
    {
        shape.SetAttributeValue("fill", fill);
        shape.SetAttributeValue("stroke", "none");
        shape.SetAttributeValue("style", $"fill:{fill};stroke:none;stroke-width:0;filter:none");
    }
}
