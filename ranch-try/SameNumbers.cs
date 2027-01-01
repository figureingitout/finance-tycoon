// Writes down numbers that must be the same on a phone as on a computer. See RanchTry.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.App
{
    public static class SameNumbers
    {
        private static readonly Fix Times = Fix.Ratio(24, 10);

        public static void Write(EraPack pack, Action<string> log)
        {
            Old(log);
            var game = new LocalGameService(1, pack, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            var world = (GameWorld)typeof(LocalGameService).GetProperty("World", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.GetValue(game)!;
            foreach (int place in new[] { 480, 500, 539 })
                log("ranches " + place + ": " + string.Join(" ", world.Estate.Lots.In(place).Select(lot => lot.Wide + "x" + lot.Deep + "=" + lot.Acres + "/" + lot.Grass + "/" + lot.Area)));
            log("all acres " + Enumerable.Range(480, 60).Sum(place => world.Estate.Lots.In(place).Sum(lot => (long)lot.Acres)));
            foreach (int hours in new[] { 0, 24 })
            {
                for (int i = 0; i < hours; i++) world.Tick();
                log("after " + hours + " hours " + string.Join(" ", world.ModuleHashes().Select(part => part.Module + "=" + part.Hash.ToString("x16").Substring(0, 6))));
            }
        }

        /// <summary>The line that went wrong, in the same shape as it was, and its parts.</summary>
        private static void Old(Action<string> log)
        {
            Rng rng = Rng.ForStream(1, "country:480");
            Fix scale = Fix.Clamp(Fix.FromInt(15) * Fix.Ratio(1, 10), Fix.Ratio(20, 100), Fix.FromInt(3));
            int count = 0;
            var made = new List<string>();
            Settle(2, 2);
            Settle(1, 2);
            Settle(2, 1);
            for (int i = 0; i < 2; i++) Settle(1, 1);
            log("old line: " + count + ", " + string.Join("; ", made));

            void Settle(int wide, int deep)
            {
                int fields = wide * deep;
                count++;
                Fix acres = Fix.FromInt(fields == 4 ? 6_000 : fields == 2 ? 1_200 : 160) * FixMath.Exp(Fix.Ratio(rng.NextBelow(1_000), 1_000) * Times * Fix.Ratio(fields == 1 ? 85 : 75, 100)) * scale;
                long step = acres < Fix.FromInt(1_000) ? 5 : 50;
                made.Add(fields + " " + acres + " scale " + scale + " step " + step + " cut " + (int)(acres.Raw / Fix.Scale / step * step) + " first " + Fix.FromInt(fields == 4 ? 6_000 : fields == 2 ? 1_200 : 160) + " exp " + FixMath.Exp(Fix.Ratio(500, 1_000) * Times * Fix.Ratio(fields == 1 ? 85 : 75, 100)));
            }
        }
    }
}
// Second look after the repair of large numbers on iPhones.
