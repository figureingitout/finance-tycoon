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
            foreach (MapSprite sprite in scene.Sprites)
            {
                string place = $"position:absolute;left:{N(sprite.X * zoom)}px;top:{N(sprite.Y * zoom)}px;width:{N(sprite.Width * zoom)}px;height:{N(sprite.Height * zoom)}px";
                string file = art + "/" + sprite.Name + ".png";
                if (sprite.Tint is Ink ink) html.Append($"<div style=\"{place};background:{SvgWriter.Color(ink, choice)};-webkit-mask:url('{file}') 0 0/100% 100% no-repeat\"></div>");
                else html.Append($"<img src=\"{file}\" style=\"{place}\">");
            }
            foreach (MapPin pin in scene.Pins)
            {
                string text = WebUtility.HtmlEncode(pin.Text), x = N(pin.X * zoom), y = N(pin.Y * zoom);
                if (pin.Style == PinStyle.Label)
                {
                    html.Append($"<div style=\"position:absolute;left:{x}px;top:{y}px;transform:translate(-50%,-50%);font-size:9px;font-weight:500;color:{SvgWriter.Color(Ink.QuietText, choice)}\">{text}</div>");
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
    }
}
