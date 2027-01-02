using System;
using System.Collections.Generic;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>Draws a new part of a city as it grows: on a map of its own, and in a corner of its city's map.</summary>
    internal static class GiantMap
    {
        private const int Side = 5;
        private const float Block = CityMap.Block, Pitch = CityMap.Pitch, Street = CityMap.Street;

        /// <summary>One block: where it lies, which step builds it, and what stands there in the end, the one behind first.</summary>
        private readonly struct Plot
        {
            public readonly int Column, Row, Step;
            public readonly string[] Pictures;

            public Plot(int column, int row, int step, params string[] pictures) => (Column, Row, Step, Pictures) = (column, row, step, pictures);
        }

        /// <summary>The steps of a district in the order of their list.</summary>
        private const int Land = 0, Towers = 1, Center = 2, Landmark = 3;

        // Row 0 lies in front on the left, and the last row behind on the right. Low buildings stand in front of high ones.
        private static readonly Plot[] Large =
        {
            new Plot(2, 2, Landmark, "landmark-0"),
            new Plot(4, 1, Land, "park-0"), new Plot(3, 1, Land, "park-1"), new Plot(3, 0, Land, "park-0"), new Plot(0, 4, Land, "park-1"),
            new Plot(0, 3, Towers, "A"), new Plot(1, 4, Towers, "B"), new Plot(2, 4, Towers, "A"), new Plot(3, 4, Towers, "B"), new Plot(4, 4, Towers, "A"),
            new Plot(4, 3, Towers, "B"), new Plot(0, 2, Towers, "B"), new Plot(0, 1, Towers, "A"), new Plot(4, 2, Towers, "A"),
            new Plot(1, 3, Center, "luxury_tower-0"), new Plot(3, 3, Center, "skyscraper-0"), new Plot(2, 3, Center, "grand_hotel-1"), new Plot(1, 2, Center, "grand_hotel-0"), new Plot(3, 2, Center, "residence-0", "office_block-1"),
            new Plot(2, 1, Center, "grand_mall-0"), new Plot(1, 1, Center, "shop_row-1", "shop_row-0"), new Plot(0, 0, Center, "shop_row-2", "shop_row-1"), new Plot(1, 0, Center, "gallery-0"), new Plot(2, 0, Center, "gallery-1"), new Plot(4, 0, Center, "shop_row-0", "shop_row-2"),
        };

        private static readonly Plot[] Small = { new Plot(1, 0, Land, "park-0"), new Plot(0, 1, Towers, "A"), new Plot(0, 0, Center, "grand_hotel-0"), new Plot(1, 1, Landmark, "landmark-0") };

        private static readonly string[] MixOne = { "home_tower-0", "home_tower-1" }, MixTwo = { "office_tower-0", "office_tower-1" }, HomesOne = { "home_tower_tall-0", "residence-1" }, HomesTwo = { "home_tower-2", "home_tower-0" }, OfficesOne = { "office_tower_tall-0", "office_block-0" }, OfficesTwo = { "office_tower-2", "office_tower-1" };

        /// <summary>What stands on a plot, by what the owner wanted most: homes, offices, or both.</summary>
        private static string[] PicturesOf(Plot plot, string wish)
        {
            if (plot.Pictures[0] == "A") return wish == "homes" ? HomesOne : wish == "offices" ? OfficesOne : MixOne;
            return plot.Pictures[0] == "B" ? wish == "homes" ? HomesTwo : wish == "offices" ? OfficesTwo : MixTwo : plot.Pictures;
        }

        /// <summary>Everything that is there now, block after block from the back to the front, with the pictures of each.</summary>
        private static List<(Plot Plot, bool HasStreet, string[] Pictures)> Now(GiantView own, Plot[] plots)
        {
            string wish = own.Steps[0].PlanId;
            var all = new List<(Plot, bool, string[])>();
            var of = new int[own.Steps.Count];
            foreach (Plot plot in plots) of[plot.Step]++;
            var at = new int[own.Steps.Count];
            for (int i = 0; i < plots.Length; i++)
            {
                Plot plot = plots[i];
                double done = plot.Step < own.Finished ? 1 : plot.Step > own.Finished || !own.IsBuilding ? -1 : PartOf((double)own.Done.ToDecimal(), at[plot.Step], of[plot.Step]);
                at[plot.Step]++;
                // The streets come with the land, one block after the other.
                bool street = own.Finished > 0 || own.IsBuilding && own.Done.ToDecimal() * plots.Length > i;
                all.Add((plot, street, done >= 1 ? PicturesOf(plot, wish) : plot.Step == Land || done <= 0 ? Empty : done < 0.35 ? Dug : Rising));
            }
            all.Sort((a, b) => a.Item1.Column - a.Item1.Row != b.Item1.Column - b.Item1.Row ? (a.Item1.Column - a.Item1.Row).CompareTo(b.Item1.Column - b.Item1.Row) : b.Item1.Column.CompareTo(a.Item1.Column));
            return all;
        }

        private static readonly string[] Empty = { "land-4" }, Dug = { "site0-4" }, Rising = { "site1-4" };

        /// <summary>How far one building is when the whole step is done to a part. They begin one after the other, and all end with the step.</summary>
        private static double PartOf(double done, int number, int count) => (done * (count + 1) - number) / 2;

        private static void Draw(CityMap.Drawer draw, GiantView own, Plot[] plots, float left, float near, StringBuilder key)
        {
            List<(Plot Plot, bool HasStreet, string[] Pictures)> all = Now(own, plots);
            foreach ((Plot plot, bool hasStreet, _) in all)
                if (hasStreet) draw.PutDressed(CitySprites.Pick("street", plot.Column * 7 + plot.Row), left + plot.Column * Pitch, near + plot.Row * Pitch, plot.Column);
            foreach ((Plot plot, bool hasStreet, string[] pictures) in all)
            {
                float x = left + plot.Column * Pitch, y = near + plot.Row * Pitch;
                int number = plot.Column * 5 + plot.Row;
                for (int i = 0; i < pictures.Length; i++)
                {
                    draw.PutTurned(pictures[i], x, y + (pictures.Length == 2 && i == 0 ? CityMap.Lot : 0), pictures.Length == 2 ? 2 : 4, 0, number + i);
                    key.Append(pictures[i]);
                }
                if (hasStreet) draw.PutDressed(CitySprites.Pick("front", number), x, y, number);
                key.Append(hasStreet ? '1' : '0');
            }
        }

        /// <summary>How far a building would stick out above a point that lies behind everything, in pixels of the pictures.</summary>
        /// <param name="back">How far that point lies behind the corner of the first block, in meters.</param>
        private static float Over(GiantView own, Plot[] plots, float back)
        {
            float most = 0;
            foreach ((Plot plot, _, string[] pictures) in Now(own, plots))
            {
                for (int i = 0; i < pictures.Length; i++)
                {
                    float x = plot.Column * Pitch, y = plot.Row * Pitch + (pictures.Length == 2 && i == 0 ? CityMap.Lot : 0);
                    most = Math.Max(most, CitySprites.Of(pictures[i]).Y - (back + x - y) * CityMap.Down);
                }
            }
            return most;
        }

        // ---- On its own -------------------------------------------------------------------------------------

        public static MapScene District(GiantView own, Sky sky)
        {
            const float scale = 0.09f, margin = 13, wide = Side * Pitch;
            float top = Math.Max(30, Over(own, Large, wide) * scale + 12);
            var scene = new MapScene { Width = 2 * wide * CityMap.Across * scale + 2 * margin, Height = 2 * wide * CityMap.Down * scale + top + 2 * margin, Area = "district:" + own.Number, Sky = sky };
            var draw = new CityMap.Drawer(scene, scale, margin + Street * CityMap.Across * scale, top + margin + wide * CityMap.Down * scale);
            var key = new StringBuilder(scene.Area).Append(sky.Shown);
            Draw(draw, own, Large, 0, 0, key);
            scene.LookX = scene.Width / 2;
            scene.LookY = scene.MiddleY = top + (scene.Height - top) / 2;
            scene.Key = key.ToString();
            scene.Words = own.Name + " from above. " + GiantScreens.StateOf(own) + ".";
            return scene;
        }

        // ---- In the corner of its city ----------------------------------------------------------------------

        /// <summary>How much room the city's map needs above it, in pixels of the pictures.</summary>
        /// <param name="back">How far the corner behind everything lies behind the corner of the first block, in meters.</param>
        internal static float RoomInCity(GiantView own, float back) => Over(own, Small, back);

        internal static void AddToCity(MapScene scene, CityMap.Drawer draw, GiantView own, float left, float near, PageButton? tap, StringBuilder key)
        {
            Draw(draw, own, Small, left, near, key);
            float half = Pitch - Street / 2;
            scene.Pins.Add(new MapPin(own.Name, draw.X(left + half, near + half), draw.Y(left + half, near + half) - 20, PinStyle.Light));
            if (tap != null) scene.Spots.Add(new MapSpot(draw.Outline(left, near, 2 * Pitch - Street, 2 * Pitch - Street, 12), tap));
            key.Append(own.Name);
        }
    }
}
