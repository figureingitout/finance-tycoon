using System.Globalization;
using System.Net;
using System.Text;
using Tycoon.Charts;

namespace Tycoon.Cli
{
    /// <summary>Draws a chart as SVG, so charts can be checked without a phone or Unity.</summary>
    internal static class SvgWriter
    {
        /// <summary>Placeholder colors until the visual style is chosen. Blue is up and orange is down, which stays
        /// readable with common color blindness.</summary>
        private static string Color(Ink ink) => ink switch
        {
            Ink.Background => "#0b0f14",
            Ink.Panel => "#121821",
            Ink.Grid => "#26303c",
            Ink.Text => "#f2f5f8",
            Ink.QuietText => "#9aa7b5",
            Ink.Up => "#4da3ff",
            Ink.Down => "#ff9f43",
            Ink.FastAverage => "#e8d36b",
            Ink.SlowAverage => "#c792ea",
            Ink.Level => "#8fb8a8",
            Ink.LineA => "#4da3ff",
            Ink.LineB => "#ff9f43",
            _ => "#c792ea",
        };

        public static string Write(Drawing drawing)
        {
            var svg = new StringBuilder();
            svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{drawing.Width}\" height=\"{drawing.Height}\" viewBox=\"0 0 {drawing.Width} {drawing.Height}\" role=\"img\" font-family=\"Inter, Helvetica, Arial, sans-serif\">\n");
            svg.Append("<title>").Append(WebUtility.HtmlEncode(drawing.Summary)).Append("</title>\n");
            foreach (BoxShape b in drawing.Boxes)
            {
                string paint = b.Hollow ? $"fill=\"{Color(Ink.Panel)}\" stroke=\"{Color(b.Ink)}\" stroke-width=\"1.25\"" : $"fill=\"{Color(b.Ink)}\"";
                svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{b.X:0.##}\" y=\"{b.Y:0.##}\" width=\"{b.Width:0.##}\" height=\"{b.Height:0.##}\" {paint}/>\n");
            }
            foreach (LineShape l in drawing.Lines)
            {
                string dash = l.Dashed ? " stroke-dasharray=\"4 4\"" : "";
                svg.Append(CultureInfo.InvariantCulture, $"<line x1=\"{l.X1:0.##}\" y1=\"{l.Y1:0.##}\" x2=\"{l.X2:0.##}\" y2=\"{l.Y2:0.##}\" stroke=\"{Color(l.Ink)}\" stroke-width=\"{l.Thickness}\" stroke-linecap=\"round\"{dash}/>\n");
            }
            foreach (LabelShape t in drawing.Labels)
            {
                string anchor = t.Align == TextAlign.Left ? "start" : t.Align == TextAlign.Center ? "middle" : "end";
                if (t.Backed)
                {
                    // SVG cannot measure text, so the patch uses a typical letter width.
                    float wide = t.Text.Length * t.Size * 0.56f;
                    float start = t.Align == TextAlign.Left ? t.X : t.Align == TextAlign.Center ? t.X - wide / 2 : t.X - wide;
                    svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{start - 2:0.##}\" y=\"{t.Y - t.Size * 0.6f:0.##}\" width=\"{wide + 4:0.##}\" height=\"{t.Size * 1.2f:0.##}\" fill=\"{Color(Ink.Panel)}\" fill-opacity=\"0.85\"/>\n");
                }
                svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{t.X:0.##}\" y=\"{t.Y:0.##}\" font-size=\"{t.Size:0.##}\" fill=\"{Color(t.Ink)}\" text-anchor=\"{anchor}\" dominant-baseline=\"central\">{WebUtility.HtmlEncode(t.Text)}</text>\n");
            }
            return svg.Append("</svg>\n").ToString();
        }
    }
}
