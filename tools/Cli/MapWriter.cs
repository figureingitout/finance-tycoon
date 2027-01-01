using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Screens.Layout;

namespace Tycoon.Cli
{
    /// <summary>Draws a map as web page elements, the way the phone shows it when it opens.</summary>
    internal static class MapWriter
    {
        /// <summary>At which second what moves over a map is shown, and how many pictures follow it for a film, 30 a second. The page then has a function show(number).</summary>
        public static double Second = 20;
        public static int Film;

        public static string Write(MapScene scene, bool moves, float still, LayoutOptions options, ColorChoice choice, string art)
        {
            var html = new StringBuilder();
            float zoom = moves ? 1 : still > 0 ? still : options.Width / scene.Width;
            string N(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

            // A map that moves opens with its place in the middle, which only the browser knows.
            string at = moves || still > 0 ? $"left:calc(50% - {N(scene.LookX * zoom)}px);top:calc(50% - {N(scene.LookY * zoom)}px)" : "left:0;top:0";
            html.Append($"<div style=\"position:absolute;{at}\">");
            if (scene.Shapes.Count > 0)
            {
                html.Append($"<svg width=\"{N(scene.Width * zoom)}\" height=\"{N(scene.Height * zoom)}\" viewBox=\"0 0 {N(scene.Width)} {N(scene.Height)}\" style=\"position:absolute;left:0;top:0\" stroke=\"{SvgWriter.Color(Ink.Background, choice)}\" stroke-width=\"0.8\" stroke-linejoin=\"round\">");
                foreach (MapShape shape in scene.Shapes)
                {
                    html.Append($"<polygon fill=\"{SvgWriter.Color(shape.Fill, choice)}\" points=\"");
                    for (int i = 0; i < shape.Corners.Length; i += 2) html.Append(N(shape.Corners[i])).Append(',').Append(N(shape.Corners[i + 1])).Append(' ');
                    html.Append("\"/>");
                }
                html.Append("</svg>");
            }
            var lights = new List<(float, float, float)>();
            var filters = new StringBuilder();
            var drawing = new StringBuilder();
            foreach (MapSprite sprite in scene.Sprites)
            {
                string place = $"position:absolute;left:{N(sprite.X * zoom)}px;top:{N(sprite.Y * zoom)}px;width:{N(sprite.Width * zoom)}px;height:{N(sprite.Height * zoom)}px";
                string file = art + "/" + sprite.Name + ".png";
                if (sprite.Tint is Ink ink) drawing.Append($"<div style=\"{place};background:{SvgWriter.Color(ink, choice)};-webkit-mask:url('{file}') 0 0/100% 100% no-repeat\"></div>");
                else
                {
                    (float r, float g, float b, float a) = scene.Sky.Of(sprite.Coat, sprite.Hue);
                    if (a <= 0) continue;
                    string light = "";
                    if (r < 0.999f || g < 0.999f || b < 0.999f)
                    {
                        int known = lights.IndexOf((r, g, b));
                        if (known < 0)
                        {
                            known = lights.Count;
                            lights.Add((r, g, b));
                            string Part(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
                            filters.Append($"<filter id=\"light{known}\" color-interpolation-filters=\"sRGB\"><feColorMatrix values=\"{Part(r)} 0 0 0 0 0 {Part(g)} 0 0 0 0 0 {Part(b)} 0 0 0 0 0 1 0\"/></filter>");
                        }
                        light = ";filter:url(#light" + known + ")";
                    }
                    if (a < 0.999f) light += ";opacity:" + N(a);
                    drawing.Append($"<img src=\"{file}\" style=\"{place}{light}\">");
                }
            }
            if (filters.Length > 0) html.Append("<svg width=\"0\" height=\"0\" style=\"position:absolute\">").Append(filters).Append("</svg>");
            html.Append(drawing);
            if (scene.Movers != null) html.Append(Moving(scene, scene.Movers, zoom, art));
            html.Append(Falling(scene.Sky, scene.Width * zoom, scene.Height * zoom));
            foreach (MapPin pin in scene.Pins)
            {
                string text = WebUtility.HtmlEncode(pin.Text), x = N(pin.X * zoom), y = N(pin.Y * zoom);
                if (pin.Style == PinStyle.Label)
                {
                    html.Append($"<div style=\"position:absolute;left:{x}px;top:{y}px;transform:translate(-50%,-50%);white-space:nowrap;font-size:9px;font-weight:500;color:{SvgWriter.Color(Ink.QuietText, choice)}\">{text}</div>");
                    continue;
                }
                if (pin.Style == PinStyle.Dot)
                {
                    html.Append($"<div style=\"position:absolute;left:{x}px;top:{y}px;width:{N(pin.Dot)}px;height:{N(pin.Dot)}px;border-radius:50%;background:{SvgWriter.Color(pin.Ink, choice)};transform:translate(-50%,-50%)\"></div>");
                    html.Append($"<div style=\"position:absolute;left:{x}px;top:{N(pin.Y * zoom + pin.Dot / 2 + 1)}px;transform:translateX(-50%);white-space:nowrap;font-size:11px;font-weight:500;color:{SvgWriter.Color(Ink.Text, choice)}\">{text}</div>");
                    continue;
                }
                bool light = pin.Style == PinStyle.Light;
                string plate = SvgWriter.Color(light ? Ink.MainButton : Ink.Background, choice), words = SvgWriter.Color(light ? Ink.MainButtonText : Ink.Text, choice);
                html.Append($"<div style=\"position:absolute;left:{x}px;top:{y}px;transform:translate(-50%,-100%)\"><div style=\"background:{plate};color:{words};font-size:12px;font-weight:600;padding:5px 9px;border-radius:7px;white-space:nowrap\">{text}</div><div style=\"width:0;height:0;margin:0 auto;border:5px solid transparent;border-top-color:{plate};border-bottom:0\"></div></div>");
            }
            return html.Append("</div>").ToString();
        }

        /// <summary>Animals and other things that move, at one moment or for a film.</summary>
        private static string Moving(MapScene scene, MapMovers movers, float zoom, string art)
        {
            string N(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
            (float r, float g, float b, _) = scene.Sky.Of(Coat.None, 0);
            var html = new StringBuilder(FormattableString.Invariant($"<svg width=\"0\" height=\"0\" style=\"position:absolute\"><filter id=\"roam\" color-interpolation-filters=\"sRGB\"><feColorMatrix values=\"{r:0.###} 0 0 0 0 0 {g:0.###} 0 0 0 0 0 {b:0.###} 0 0 0 0 0 1 0\"/></filter></svg><div style=\"position:absolute;left:0;top:0;filter:url(#roam);width:{scene.Width * zoom:0}px;height:{scene.Height * zoom:0}px\">"));
            var now = new List<MapMover>();
            string Look(MapMover mover) => $"left:{N(mover.X * zoom)}px;top:{N(mover.Y * zoom)}px;width:{N(mover.Width * zoom)}px;height:{N(mover.Height * zoom)}px;background:url('{art}/{mover.Sheet}.png') {N(100f * mover.Column / (movers.Columns - 1))}% {N(100f * mover.Row / (movers.Rows - 1))}%/{movers.Columns * 100}% {movers.Rows * 100}%";
            movers.At(Second, now);
            foreach (MapMover mover in now) html.Append("<div class=\"roams\" style=\"position:absolute;").Append(Look(mover)).Append("\"></div>");
            html.Append("</div>");
            if (Film == 0) return html.ToString();
            html.Append("<script>const roams=[");
            for (int i = 0; i < Film; i++)
            {
                now.Clear();
                movers.At(Second + i / 30.0, now);
                html.Append('[');
                foreach (MapMover mover in now) html.Append('"').Append(Look(mover).Replace(art, "")).Append("\",");
                html.Append("],");
            }
            return html.Append("];window.show=n=>document.querySelectorAll('.roams').forEach((e,i)=>e.style.cssText='position:absolute;'+roams[n][i].replace(\"url('\",\"url('" + art + "\"))</script>").ToString();
        }

        /// <summary>Rain or snow at one moment. The phone lets it fall.</summary>
        private static string Falling(Sky sky, float width, float height)
        {
            if (sky.Weather != Weather.Rain && sky.Weather != Weather.Snow) return "";
            bool snow = sky.Weather == Weather.Snow;
            var html = new StringBuilder($"<svg width=\"{(int)width}\" height=\"{(int)height}\" style=\"position:absolute;left:0;top:0\" stroke=\"#dfe8f5\" fill=\"#ffffff\" stroke-width=\"1\" stroke-linecap=\"round\">");
            var random = new Random(5);
            int count = (int)(width * height / 390 / 500 * SkyFall.Most(snow) * sky.Strength);
            for (int i = 0; i < count; i++)
            {
                double x = random.NextDouble() * width, y = random.NextDouble() * height, near = random.NextDouble();
                html.Append(FormattableString.Invariant(snow ? (FormattableString)$"<circle cx=\"{x:0}\" cy=\"{y:0}\" r=\"{0.8 + near * 1.3:0.0}\" stroke=\"none\" opacity=\"{0.4 + near * 0.5:0.00}\"/>" : $"<path d=\"M{x:0} {y:0}l{-(4 + near * 5) * 0.22:0.0} {8 + near * 10:0.0}\" opacity=\"{0.16 + near * 0.24:0.00}\"/>"));
            }
            return html.Append("</svg>").ToString();
        }
    }
}
