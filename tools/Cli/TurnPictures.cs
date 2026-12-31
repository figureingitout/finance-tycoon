using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Writes how a neighborhood turns from each side to the next, moment by moment. tools/shoot-turning.js makes pictures of it.</summary>
    internal static class TurnPictures
    {
        private const int Steps = 45;

        public static async Task<int> WriteAsync(EraPack pack, GuideBook guide, string file, ulong seed, int town, bool inWinter)
        {
            var shapes = new SpriteShapes(await File.ReadAllBytesAsync("app/Unity/Assets/Resources/Art/city-shapes.bytes"), await File.ReadAllBytesAsync("app/Unity/Assets/Resources/Art/city-coats.bytes"));
            string folder = Path.Combine(Path.GetTempPath(), "tycoon-turning-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var session = new GameSession(pack, new SaveStore(Path.Combine(folder, "saves")), "turning", () => 1_798_200_000_000, folder);
            var app = new AppScreens(session, new DeviceSettings { Tips = false }, guide, new AppTools { NewSeed = () => seed, Version = "turning", SelfTest = () => "" });
            session.Start(seed, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            await app.BuildAsync(); // A new game starts on its first page.
            if (inWinter) town = await WinterAsync(session.Game!, 0);
            app.Show("townmap:" + (town - 1));
            var text = new StringBuilder("[");
            string N(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
            for (int side = 0; side < 4; side++)
            {
                MapScene scene = (await app.BuildAsync()).Page.Items.OfType<MapItem>().First().Scene;
                var watch = Stopwatch.StartNew();
                MapScene next = scene.Side!((scene.Turn + 1) % 4);
                double laid = watch.Elapsed.TotalMilliseconds;
                var turning = new TurningMap(scene, next, shapes);
                double read = watch.Elapsed.TotalMilliseconds;
                (float x, float y) = scene.Ground(scene.LookX, scene.LookY);
                turning.Turn(0.5f, x, y, 220 / 0.6f, 440 / 0.6f);
                Console.WriteLine($"Zoomed out: {turning.Count} pieces.");
                for (int i = 0; i < 200; i++) turning.Turn(i / 200f, x, y, 220, 330);
                Console.WriteLine($"Side {side}: {scene.Sprites.Count} pictures. The next side takes {laid:0.0} ms, its pieces {read - laid:0.0} ms, and each moment {(watch.Elapsed.TotalMilliseconds - read) / 200:0.00} ms.");
                text.Append(side > 0 ? "," : "").Append("{\"pictures\":[").AppendJoin(',', turning.Pictures.Select(one => "[\"" + one.Name + "\"," + ColorOf(scene.Sky, one) + "]")).Append("],\"moments\":[");
                int most = 0, changes = 0;
                for (int step = 0; step <= Steps; step++)
                {
                    turning.Turn(step / (float)Steps, x, y, 220, 330);
                    most = Math.Max(most, turning.Count);
                    changes = Math.Max(changes, Enumerable.Range(1, turning.Count - 1).Count(i => turning.Pieces[i].Picture != turning.Pieces[i - 1].Picture));
                    text.Append(step > 0 ? ",[" : "[");
                    for (int i = 0; i < turning.Count; i++)
                    {
                        TurnedPiece p = turning.Pieces[i];
                        text.Append(i > 0 ? "," : "").Append(p.Picture).Append(',').AppendJoin(',', new[] { p.X0, p.Y0, p.X1, p.Y1, p.X2, p.Y2, p.X3, p.Y3, p.U0, p.V0, p.U1, p.V1, p.U2, p.V2, p.U3, p.V3, p.Strength }.Select(N));
                    }
                    text.Append(']');
                }
                Console.WriteLine($"At most {most} pieces at one moment, and {changes} times another picture.");
                text.Append("]}");
                await app.BuildAsync();
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Spoken.Contains("quarter to the left")).Run();
            }
            Directory.Delete(folder, true);
            await File.WriteAllTextAsync(file, text.Append(']').ToString());
            return 0;
        }

        private static string ColorOf(Sky sky, MapSprite sprite)
        {
            if (sprite.Tint != null) return "\"" + sprite.Tint + "\"";
            (float r, float g, float b, float a) = sky.Of(sprite.Coat, sprite.Hue);
            return "[" + string.Join(",", new[] { r, g, b, a }.Select(value => value.ToString("0.###", CultureInfo.InvariantCulture))) + "]";
        }

        /// <summary>Puts names on some buildings of a neighborhood and waits there for a clear night with snow on the roofs.</summary>
        private static async Task<int> WinterAsync(LocalGameService game, int place)
        {
            GameWorld world = game.World;
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000_000)));
            game.Pass(1);
            int city = world.Estate.Map.Cities.FindIndex(item => item.State >= 0 && world.Estate.Map.States[item.State].Id == "NY");
            TownView town = (await game.GetTownAsync((await game.GetCityAsync(city))!.Towns[place].Index))!;
            foreach (string kind in new[] { "skyscraper", "office_tower", "hotel", "apartments", "office_block", "home_tower", "shop_row" })
            {
                LotQuote? lot = town.Lots.Find(item => item.Building == kind && !item.Mine);
                if (lot == null) continue;
                await game.SubmitAsync(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false));
                Console.WriteLine(lot.Address + ": " + await game.PutSignAsync(lot.Number, "MILLER TOWER"));
            }
            for (int i = 0; i < 24 * 420; i++)
            {
                Sky sky = Sky.Over(town.Quote.Sky, world.Today, world.Hour, 0);
                if (sky.Snow > 0.6f && sky.Night == 1) break;
                game.Pass(1);
            }
            return town.Quote.Index + 1;
        }
    }
}
