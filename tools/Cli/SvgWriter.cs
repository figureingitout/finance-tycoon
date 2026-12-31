using System.Globalization;
using System.Net;
using System.Text;
using Tycoon.Charts;

namespace Tycoon.Cli
{
    /// <summary>Draws a chart as SVG, so charts can be checked without a phone or Unity.</summary>
    internal static class SvgWriter
    {
        internal static string Color(Ink ink, ColorChoice choice) => "#" + Theme.Color(ink, choice).ToString("x6", CultureInfo.InvariantCulture);

        public static string Write(Drawing drawing, ColorChoice choice = ColorChoice.BlueOrange)
        {
            var svg = new StringBuilder();
            svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{drawing.Width}\" height=\"{drawing.Height}\" viewBox=\"0 0 {drawing.Width} {drawing.Height}\" role=\"img\" font-family=\"Inter, Helvetica, Arial, sans-serif\">\n");
            svg.Append("<title>").Append(WebUtility.HtmlEncode(drawing.Summary)).Append("</title>\n");
            foreach (BoxShape b in drawing.Boxes)
            {
                string paint = $"fill=\"{Color(b.Ink, choice)}\"";
                svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{b.X:0.##}\" y=\"{b.Y:0.##}\" width=\"{b.Width:0.##}\" height=\"{b.Height:0.##}\"{(b.Corner > 0 ? $" rx=\"{b.Corner:0.##}\"" : "")} {paint}/>\n");
            }
            foreach (LineShape l in drawing.Lines)
            {
                string dash = l.Dashed ? " stroke-dasharray=\"4 4\"" : "";
                svg.Append(CultureInfo.InvariantCulture, $"<line x1=\"{l.X1:0.##}\" y1=\"{l.Y1:0.##}\" x2=\"{l.X2:0.##}\" y2=\"{l.Y2:0.##}\" stroke=\"{Color(l.Ink, choice)}\" stroke-width=\"{l.Thickness}\" stroke-linecap=\"{(l.Thickness > 4 ? "butt" : "round")}\"{dash}/>\n");
            }
            foreach (LabelShape t in drawing.Labels)
            {
                string anchor = t.Align == TextAlign.Left ? "start" : t.Align == TextAlign.Center ? "middle" : "end";
                if (t.Backed)
                {
                    // SVG cannot measure text, so the patch uses a typical letter width.
                    float wide = t.Text.Length * t.Size * 0.56f;
                    float start = t.Align == TextAlign.Left ? t.X : t.Align == TextAlign.Center ? t.X - wide / 2 : t.X - wide;
                    svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{start - 2:0.##}\" y=\"{t.Y - t.Size * 0.6f:0.##}\" width=\"{wide + 4:0.##}\" height=\"{t.Size * 1.2f:0.##}\" fill=\"{Color(Ink.Panel, choice)}\" fill-opacity=\"0.85\"/>\n");
                }
                svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{t.X:0.##}\" y=\"{t.Y:0.##}\" font-size=\"{t.Size:0.##}\" fill=\"{Color(t.Ink, choice)}\" text-anchor=\"{anchor}\" dominant-baseline=\"central\">{WebUtility.HtmlEncode(t.Text)}</text>\n");
            }
            return svg.Append("</svg>\n").ToString();
        }
    }
}
