using System.Globalization;
using System.Net;
using System.Text;
using Tycoon.Charts;
using Tycoon.Screens.Layout;

namespace Tycoon.Cli
{
    /// <summary>
    /// Draws a screen as a web page, so it can be looked at without a phone or Unity. Browsers and Unity follow the same
    /// flexbox rules once the browser's own defaults are turned off.
    /// </summary>
    internal static class HtmlWriter
    {
        /// <summary>Where a finger is on every chart, from 0 at the left to 1 at the right. Below 0 for no finger.</summary>
        public static float Finger = -1;

        /// <summary>How far everything that scrolls is scrolled, in points.</summary>
        public static float Scrolled;

        /// <param name="art">Address of the folder with pictures.</param>
        /// <param name="fonts">Address of the folder with fonts.</param>
        public static string Write(View screen, LayoutOptions options, ColorChoice choice, string art, string fonts)
        {
            var html = new StringBuilder("<!doctype html><meta charset=\"utf-8\"><style>\n");
            foreach ((string name, int weight) in new[] { ("Regular", 400), ("Medium", 500), ("SemiBold", 600) })
                html.Append(CultureInfo.InvariantCulture, $"@font-face{{font-family:Inter;font-weight:{weight};src:url('{fonts}/Inter-{name}.ttf')}}\n");
            html.Append("html,body{margin:0;background:#000}\n");
            html.Append(".v{box-sizing:border-box;display:flex;flex-direction:column;align-content:flex-start;min-width:0;min-height:0;position:relative;flex-shrink:0;border:0 solid}\n");
            html.Append(".t{display:block;white-space:pre-wrap;overflow-wrap:break-word;line-height:1.21}\n");
            html.Append("</style><body>");
            html.Append(CultureInfo.InvariantCulture, $"<div class=\"v\" id=\"phone\" style=\"width:{options.Width}px;height:{options.Height}px;font-family:Inter;overflow:hidden\">");
            Add(html, screen, options, choice, art);
            return html.Append("</div></body>").ToString();
        }

        private static string N(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        private static string Px(float value) => N(value) + "px";

        private static void Add(StringBuilder html, View view, LayoutOptions options, ColorChoice choice, string art)
        {
            var css = new StringBuilder();
            void Set(string name, string value) => css.Append(name).Append(':').Append(value).Append(';');
            if (view.Row) Set("flex-direction", "row");
            if (view.Wraps) Set("flex-wrap", "wrap");
            if (view.Grow > 0) Set("flex-grow", N(view.Grow));
            if (view.Shrink > 0) Set("flex-shrink", N(view.Shrink));
            if (view.WidthShare >= 0) Set("width", N(view.WidthShare * 100) + "%");
            if (view.Width >= 0) Set("width", Px(view.Width));
            if (view.Height >= 0) Set("height", Px(view.Height));
            if (view.MinWidth >= 0) Set("min-width", Px(view.MinWidth));
            if (view.MinHeight >= 0) Set("min-height", Px(view.MinHeight));
            if (view.MaxHeight >= 0) Set("max-height", Px(view.MaxHeight));
            Set("padding", Sides(view.Padding));
            Set("margin", Sides(view.Margin));
            Set("justify-content", view.Along switch { Place.Center => "center", Place.End => "flex-end", Place.Between => "space-between", _ => "flex-start" });
            Set("align-items", view.Across switch { Place.Center => "center", Place.End => "flex-end", Place.Start => "flex-start", _ => "stretch" });
            if (view.Covers) css.Append("position:absolute;left:0;top:0;right:0;bottom:0;");
            if (view.Scrolls || view.Clips || view.Kind == ViewKind.Map) Set("overflow", "hidden");
            if (view.Fill is Ink fill) Set("background", SvgWriter.Color(fill, choice) + ((int)(view.FillStrength * 255)).ToString("x2", CultureInfo.InvariantCulture));
            if (view.FillColor.Length > 0) Set("background", "#" + view.FillColor);
            if (view.FillTop is Ink sky) Set("background", $"linear-gradient({SvgWriter.Color(sky, choice)}, {SvgWriter.Color(view.Fill!.Value, choice)} {View.SkyHeight}px)");
            if (view.Corner > 0) Set("border-radius", view.TopCornersOnly ? Px(view.Corner) + " " + Px(view.Corner) + " 0 0" : Px(view.Corner));
            if (view.Line is Ink line)
            {
                string wide = Px(view.LineWidth);
                Set("border-color", SvgWriter.Color(line, choice));
                Set("border-width", (view.LineTop || view.LineAround ? wide + " " : "0 ") + (view.LineAround ? wide + " " : "0 ") + (view.LineBottom || view.LineAround ? wide + " " : "0 ") + (view.LineAround ? wide : "0"));
            }

            if (view.OnceGone.Length > 0 && Scrolled <= 0 || view.UntilGone.Length > 0 && Scrolled > 0) Set("opacity", "0");

            string words = "";
            if (view.Kind == ViewKind.Text || view.Kind == ViewKind.Field)
            {
                bool hint = view.Kind == ViewKind.Field && view.Words.Length == 0;
                words = WebUtility.HtmlEncode(hint ? view.Name : view.Words);
                Set("font-size", Px(view.Size));
                Set("font-weight", N(view.Weight));
                Set("color", SvgWriter.Color(hint ? Ink.QuietText : view.Ink, choice));
                Set("text-align", view.Align == Place.Center ? "center" : view.Align == Place.End ? "right" : "left");
                if (view.Kind == ViewKind.Field) Set("justify-content", view.Field!.Long ? "flex-start" : "center");
                if (view.OneLine) Set("white-space", "nowrap");
            }
            html.Append(view.Reveal.Length > 0 ? "<div id=\"reveal\" class=\"v" : "<div class=\"v").Append(view.Kind == ViewKind.Text ? " t" : "").Append(view.Tap != null ? " b" : "").Append(view.Scrolls ? " s" : "").Append("\" style=\"").Append(css).Append("\">").Append(words);
            if (view.Kind == ViewKind.Icon)
            {
                html.Append(CultureInfo.InvariantCulture, $"<svg width=\"{N(view.Width)}\" height=\"{N(view.Height)}\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"{SvgWriter.Color(view.Ink, choice)}\" stroke-width=\"{N(view.Size)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"><path{(view.Solid ? " fill=\"" + SvgWriter.Color(view.Ink, choice) + "\"" : "")} d=\"{Icons.Path(view.Name)}\"/></svg>");
            }
            else if (view.Kind == ViewKind.Picture)
            {
                string name = Tycoon.Screens.HomeColors.Bare(view.Name), file = name + (view.Name.StartsWith("moment/", System.StringComparison.Ordinal) ? ".jpg.bytes" : view.Name.StartsWith("photo/", System.StringComparison.Ordinal) ? ".jpg" : ".png");
                html.Append($"<img src=\"{art}/{file}\" style=\"position:absolute;left:0;top:0;width:100%;height:100%;object-fit:{(view.Crops ? "cover" : "contain")};display:block;border-radius:inherit\">");
            }
            else if (view.Kind == ViewKind.Map) html.Append(MapWriter.Write(view.Map!, view.Moves, view.Zoom, options, choice, art));
            else if (view.Kind == ViewKind.Chart)
            {
                // Every chart is as wide as the page's text. One that fills the page gets what is left under the title.
                float height = view.Height >= 0 ? view.Height : view.LikelyHeight >= 0 ? view.LikelyHeight : options.Height - options.Safe.Top - options.Safe.Bottom - (options.Sideways ? 62 : 284);
                Drawing drawing = view.Draw!(view.LikelyWidth >= 0 ? view.LikelyWidth : options.Width - 36 - options.Safe.Left - options.Safe.Right, height);
                html.Append(SvgWriter.Write(drawing, choice).Replace("<svg ", "<svg style=\"display:block\" "));
                if (Finger >= 0 && ChartReader.Read(drawing, drawing.Width * Finger, 400) is Drawing over)
                    html.Append(SvgWriter.Write(over, choice).Replace("<svg ", "<svg style=\"display:block;position:absolute;left:0;top:0;overflow:visible;z-index:1\" "));
            }
            if (view.Scrolls && Scrolled > 0) html.Append(CultureInfo.InvariantCulture, $"<div style=\"margin-top:-{N(Scrolled)}px\"></div>");
            foreach (View child in view.Children) Add(html, child, options, choice, art);
            html.Append("</div>");
        }

        private static string Sides(Edges edges) => Px(edges.Top) + " " + Px(edges.Right) + " " + Px(edges.Bottom) + " " + Px(edges.Left);
    }
}
