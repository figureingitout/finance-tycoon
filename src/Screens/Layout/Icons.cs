using System;
using System.Collections.Generic;

namespace Tycoon.Screens.Layout
{
    /// <summary>
    /// Line icons on a 24 by 24 grid. Each is a list of strokes, made only of moves (M), lines (L), curves (C) and
    /// closing (Z), which every drawer can follow.
    /// </summary>
    public static class Icons
    {
        private static readonly SortedDictionary<string, string> Paths = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["market"] = "M 4 19 L 4 9 M 9 19 L 9 5 M 14 19 L 14 11 M 19 19 L 19 7",
            ["portfolio"] = "M 12 3 C 7 3 3 7 3 12 C 3 17 7 21 12 21 C 17 21 21 17 21 12 L 12 12 Z M 15.5 3.6 C 17.9 4.4 19.7 6.2 20.5 8.6 L 15.5 8.6 Z",
            ["property"] = "M 4 20 L 4 9 L 12 4 L 20 9 L 20 20 Z M 10 20 L 10 14 L 14 14 L 14 20",
            ["companies"] = "M 4 20 L 4 7 L 13 7 L 13 20 M 13 11 L 20 11 L 20 20 M 3 20 L 21 20 M 7 11 L 10 11 M 7 15 L 10 15",
            ["news"] = "M 4 5 L 17 5 L 17 19 L 6 19 C 4.9 19 4 18.1 4 17 Z M 17 9 L 20 9 L 20 17 C 20 18.1 19.1 19 18 19 L 17 19 M 8 9 L 13 9 M 8 13 L 13 13",
            ["profile"] = "M 12 12 C 14.2 12 16 10.2 16 8 C 16 5.8 14.2 4 12 4 C 9.8 4 8 5.8 8 8 C 8 10.2 9.8 12 12 12 Z M 4.5 20 C 5.5 16 8.5 14.5 12 14.5 C 15.5 14.5 18.5 16 19.5 20",
            ["desk"] = "M 3 5 L 21 5 L 21 16 L 3 16 Z M 12 16 L 12 20 M 8 20 L 16 20 M 7 12 L 10 9 L 13 11.5 L 17 8",
            ["back"] = "M 15 5 L 8 12 L 15 19",
            ["next"] = "M 9 5 L 16 12 L 9 19",
            ["pause"] = "M 8 5 L 8 19 M 16 5 L 16 19",
            ["skip"] = "M 5 5 L 13 12 L 5 19 Z M 18 5 L 18 19",
            ["close"] = "M 6 6 L 18 18 M 18 6 L 6 18",
            ["check"] = "M 5 13 L 10 18 L 19 7",
            ["help"] = "M 12 21 C 17 21 21 17 21 12 C 21 7 17 3 12 3 C 7 3 3 7 3 12 C 3 17 7 21 12 21 Z M 9.3 9.4 C 9.5 7.9 10.6 7 12.1 7 C 13.6 7 14.7 8 14.7 9.4 C 14.7 11.4 12 11.5 12 13.6 M 12 16.8 L 12 17",
            ["info"] = "M 12 20 C 16.4 20 20 16.4 20 12 C 20 7.6 16.4 4 12 4 C 7.6 4 4 7.6 4 12 C 4 16.4 7.6 20 12 20 Z M 12 11 L 12 16 M 12 7.9 L 12 8.1",
            ["alert"] = "M 12 4 L 21 20 L 3 20 Z M 12 10 L 12 14.5 M 12 17 L 12 17.2",
            ["work"] = "M 4 8 L 20 8 L 20 19 L 4 19 Z M 9 8 L 9 5 L 15 5 L 15 8 M 4 13 L 20 13",
            ["study"] = "M 12 5 L 22 10 L 12 15 L 2 10 Z M 6 12.5 L 6 17 C 9 19.5 15 19.5 18 17 L 18 12.5",
            ["living"] = "M 6 4 L 6 10 C 6 11.7 7.3 13 9 13 L 9 20 M 9 4 L 9 13 M 12 4 L 12 10 C 12 11.7 10.7 13 9 13 M 18 20 L 18 4 C 16 5 15 8 15 12 L 18 12",
            ["savings"] = "M 3 9 L 12 4 L 21 9 Z M 5 9 L 5 17 M 10 9 L 10 17 M 14 9 L 14 17 M 19 9 L 19 17 M 3 20 L 21 20",
            ["score"] = "M 3 17 C 3 11 7 7 12 7 C 17 7 21 11 21 17 M 12 17 L 16 11.5 M 3 17 L 5.5 17 M 18.5 17 L 21 17",
            ["taxes"] = "M 6 3 L 18 3 L 18 21 L 15 19 L 12 21 L 9 19 L 6 21 Z M 9 8 L 15 8 M 9 12 L 15 12",
            ["settings"] = "M 4 7 L 20 7 M 4 17 L 20 17 M 9 4.5 L 9 9.5 M 15 14.5 L 15 19.5",
            ["book"] = "M 5 4 L 17 4 C 18.1 4 19 4.9 19 6 L 19 20 L 7 20 C 5.9 20 5 19.1 5 18 Z M 5 17 C 5 16.2 5.9 16 7 16 L 19 16",
            ["runs"] = "M 4 6 L 20 6 L 20 10 L 4 10 Z M 5 10 L 5 19 L 19 19 L 19 10 M 10 13.5 L 14 13.5",
            ["journal"] = "M 6 4 L 18 4 L 18 20 L 6 20 Z M 9 9 L 15 9 M 9 13 L 15 13 M 9 17 L 12 17",
            ["orders"] = "M 12 21 C 17 21 21 17 21 12 C 21 7 17 3 12 3 C 7 3 3 7 3 12 C 3 17 7 21 12 21 Z M 12 7 L 12 12 L 15.5 14",
            ["move"] = "M 4 8 L 18 8 M 14 4 L 18 8 L 14 12 M 20 16 L 6 16 M 10 12.5 L 6 16 L 10 20",
            ["economy"] = "M 3 17 L 9 11 L 13 14 L 21 6 M 16 6 L 21 6 L 21 11",
            ["fall"] = "M 3 7 L 9 13 L 13 10 L 21 18 M 16 18 L 21 18 L 21 13",
            ["goods"] = "M 12 3 L 20 7.5 L 20 16.5 L 12 21 L 4 16.5 L 4 7.5 Z M 4 7.5 L 12 12 L 20 7.5 M 12 12 L 12 21",
            ["freight"] = "M 2 6 L 14 6 L 14 17 L 2 17 Z M 14 10 L 18.5 10 L 22 13.5 L 22 17 L 14 17 M 5 18.5 C 5 15.8 9 15.8 9 18.5 C 9 21.2 5 21.2 5 18.5 Z M 15.5 18.5 C 15.5 15.8 19.5 15.8 19.5 18.5 C 19.5 21.2 15.5 21.2 15.5 18.5 Z",
            ["ship"] = "M 3 14 L 21 14 L 18.5 19 L 6 19 Z M 6 14 L 6 9.5 L 11 9.5 L 11 14 M 11 14 L 11 9.5 L 16 9.5 L 16 14 M 8.5 9.5 L 8.5 5 L 13.5 5 L 13.5 9.5",
            ["plane"] = "M 12 3 C 13 3 13.5 4.5 13.5 6 L 13.5 9.5 L 21 14 L 21 16 L 13.5 13.8 L 13.5 18 L 16 20 L 16 21 L 12 20 L 8 21 L 8 20 L 10.5 18 L 10.5 13.8 L 3 16 L 3 14 L 10.5 9.5 L 10.5 6 C 10.5 4.5 11 3 12 3 Z",
            ["layers"] = "M 12 4 L 21 9 L 12 14 L 3 9 Z M 3 13 L 12 18 L 21 13",
            ["goal"] = "M 6 21 L 6 4 M 6 5 L 18 5 L 15 9 L 18 13 L 6 13",
            ["world"] = "M 12 3 C 17 3 21 7 21 12 C 21 17 17 21 12 21 C 7 21 3 17 3 12 C 3 7 7 3 12 3 Z M 3.5 9.5 L 20.5 9.5 M 3.5 14.5 L 20.5 14.5 M 12 3 C 8.7 5.5 7.5 8.5 7.5 12 C 7.5 15.5 8.7 18.5 12 21 M 12 3 C 15.3 5.5 16.5 8.5 16.5 12 C 16.5 15.5 15.3 18.5 12 21",
            ["medal"] = "M 12 21 C 15.3 21 18 18.3 18 15 C 18 11.7 15.3 9 12 9 C 8.7 9 6 11.7 6 15 C 6 18.3 8.7 21 12 21 Z M 9.5 9.6 L 6 3 M 14.5 9.6 L 18 3 M 12 13 L 12 17",
            ["family"] = "M 8 11 C 9.7 11 11 9.7 11 8 C 11 6.3 9.7 5 8 5 C 6.3 5 5 6.3 5 8 C 5 9.7 6.3 11 8 11 Z M 17 13 C 18.2 13 19 12.2 19 11 C 19 9.8 18.2 9 17 9 C 15.8 9 15 9.8 15 11 C 15 12.2 15.8 13 17 13 Z M 2.5 19 C 3 15.5 5.5 14 8 14 C 10.5 14 13 15.5 13.5 19 M 14.5 16.4 C 15.2 15.9 16 15.7 17 15.7 C 19 15.7 20.7 17 21.3 19",
            ["rivals"] = "M 3 20 L 3 14 L 9 14 L 9 20 M 9 20 L 9 9 L 15 9 L 15 20 M 15 20 L 15 16 L 21 16 L 21 20 M 2 20 L 22 20 M 12 3 L 12 5.5 M 10.5 5.5 L 13.5 5.5",
            ["choice"] = "M 12 21 L 12 14 L 5 7 M 12 14 L 19 7 M 5 12 L 5 7 L 10 7 M 14 7 L 19 7 L 19 12",
            ["weekly"] = "M 4 6 L 20 6 L 20 20 L 4 20 Z M 8 3.5 L 8 7 M 16 3.5 L 16 7 M 8.5 13.5 L 11 16 L 15.5 11",
            ["investors"] = "M 8 4.6 C 9.77 4.6 11.2 6.03 11.2 7.8 C 11.2 9.57 9.77 11 8 11 C 6.23 11 4.8 9.57 4.8 7.8 C 4.8 6.03 6.23 4.6 8 4.6 M 2 20 C 2 15.5 5 13.5 8 13.5 C 11 13.5 14 15.5 14 20 M 16 5.6 C 17.6 5.6 18.8 6.8 18.8 8.3 C 18.8 9.8 17.6 11 16 11 M 16.5 13.6 C 19.5 13.8 22 15.8 22 20",
            ["hedgefund"] = "M 3 20 L 21 20 M 5 16 L 9.5 10.5 L 13 13.5 L 19.5 5 M 14.5 5 L 19.5 5 L 19.5 10",
            ["etf"] = "M 3 10 L 21 10 L 18.5 20 L 5.5 20 Z M 7.5 10 L 11 4 M 16.5 10 L 13 4 M 9 13 L 9.5 17 M 12 13 L 12 17 M 15 13 L 14.5 17",
            ["swap"] = "M 4 8.5 L 19 8.5 L 15 4.5 M 20 15.5 L 5 15.5 L 9 19.5",
            ["casino"] = "M 4 4 L 14 4 L 14 14 L 4 14 Z M 10 17 L 20 17 L 20 8 L 16.5 8 M 6.8 6.8 L 7.2 7.2 M 10.8 10.8 L 11.2 11.2 M 8.8 8.8 L 9.2 9.2 M 15 13 L 15.4 13.4 M 17 11 L 17.4 11.4",
            ["giants"] = "M 3 20.5 L 21 20.5 M 5 20.5 L 5 11 L 10 11 L 10 20.5 M 14 20.5 L 14 8 L 17 3 L 20 8 L 20 20.5 M 10 14.5 L 14 14.5",
            ["giving"] = "M 3 21 L 21 21 M 5 21 L 5 10 M 9.7 21 L 9.7 10 M 14.3 21 L 14.3 10 M 19 21 L 19 10 M 3 10 L 21 10 L 12 4 Z",
            ["handshake"] = "M 2.5 7 L 6 7 L 10 5.5 L 14 7 L 18 7 L 21.5 7 M 2.5 15 L 5 15 L 10.5 19.5 C 11.5 20.2 12.7 20.2 13.6 19.5 L 19 15 L 21.5 15 M 14 7 L 9.5 11 C 10.6 12.6 12.6 12.6 14 11.4 L 19 15",
            ["things"] = "M 3 16 L 21 16 L 18 20.5 L 6 20.5 Z M 12 16 L 12 3 L 19 13 L 12 13 M 9.5 7.5 L 5 13 L 9.5 13 Z",
            ["list"] = "M 8 7 L 20 7 M 8 12 L 20 12 M 8 17 L 20 17 M 4 7 L 4.2 7 M 4 12 L 4.2 12 M 4 17 L 4.2 17",
            ["bell"] = "M 5 17 L 19 17 C 17.5 15.5 17 14 17 10.5 C 17 7 15 5 12 5 C 9 5 7 7 7 10.5 C 7 14 6.5 15.5 5 17 Z M 12 5 L 12 3 M 10 20 L 14 20",
            ["turn"] = "M 19.5 9.2 C 18.4 6 15.4 4 12 4 C 7.6 4 4 7.6 4 12 C 4 16.4 7.6 20 12 20 C 15.4 20 18.3 17.9 19.5 14.9 M 20 4.5 L 19.5 9.2 L 14.9 8.6",
            ["heart"] = "M 12 20 C 7 16.5 3.5 13.3 3.5 9.3 C 3.5 6.7 5.5 4.8 7.9 4.8 C 9.6 4.8 11.1 5.7 12 7.2 C 12.9 5.7 14.4 4.8 16.1 4.8 C 18.5 4.8 20.5 6.7 20.5 9.3 C 20.5 13.3 17 16.5 12 20 Z",
            ["phone"] = "M 7 3 L 17 3 L 17 21 L 7 21 Z M 11 18 L 13 18",
            ["calendar"] = "M 4 6 L 20 6 L 20 20 L 4 20 Z M 4 10 L 20 10 M 8 3.5 L 8 7 M 16 3.5 L 16 7",
        };

        public static IEnumerable<string> Names => Paths.Keys;

        public static string Path(string name) => Paths[name];

        /// <summary>The same strokes as numbers, for a drawer that cannot read the text form.</summary>
        public static List<IconStep> Steps(string name)
        {
            var steps = new List<IconStep>();
            string[] parts = Paths[name].Split(' ');
            for (int i = 0; i < parts.Length;)
            {
                char kind = parts[i++][0];
                int count = kind == 'C' ? 6 : kind == 'Z' ? 0 : 2;
                var numbers = new float[6];
                for (int n = 0; n < count; n++) numbers[n] = float.Parse(parts[i++], System.Globalization.CultureInfo.InvariantCulture);
                steps.Add(new IconStep(kind, numbers));
            }
            return steps;
        }
    }

    public readonly struct IconStep
    {
        public readonly char Kind;

        /// <summary>One point for a move or a line, three for a curve.</summary>
        public readonly float[] Numbers;

        public IconStep(char kind, float[] numbers)
        {
            Kind = kind;
            Numbers = numbers;
        }
    }
}
