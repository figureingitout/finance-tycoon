using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Styles of villas, mansions and estates, and painted houses.</summary>
public class PaintTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static readonly string[] Styled = { "villa", "mansion", "estate" };
    private static long _number;

    private static GameWorld World(ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(500_000_000), Surprises = false });
    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static void Must(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
    }

    private static List<string> Days(GameWorld world, int days)
    {
        var heard = new List<string>();
        for (int i = 0; i < days * 24; i++)
        {
            world.Tick();
            heard.AddRange(world.TakeEvents().Where(item => item.Kind == GameEventKind.Personal).Select(item => item.Message));
        }
        Assert.Equal(Money.Zero, world.LedgerSum());
        return heard;
    }

    private static IEnumerable<Holding> All(GameWorld world) => Enumerable.Range(0, Map.Neighborhoods.Count).SelectMany(n => world.Estate.Lots.In(n)).Select(world.Estate.Of);

    private static Holding Buy(GameWorld world, string id, Predicate<Holding>? such = null)
    {
        Estate estate = world.Estate;
        Holding lot = All(world).First(item => estate.KindOf(item)?.Id == id && item.Owner == null && estate.AuctionOf(item.Lot) == null && estate.LeasebackOf(item.Lot) == null && (such == null || such(item)));
        Must(world, new BuyLot(lot.Lot, estate.ListingOf(lot).Asking * Fix.Ratio(12, 10), Money.Zero, 0, false));
        return estate.Find(lot.Lot)!;
    }

    private static LotQuote Quote(GameWorld world, Holding lot) => EstateReader.QuoteOf(world, lot.Lot);
    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    [Fact]
    public void Every_style_stands_somewhere_and_the_first_look_is_the_most_common()
    {
        List<Holding> all = All(World()).Where(lot => lot.Building >= 0).ToList();
        foreach (BuildingKind kind in Map.Buildings)
        {
            List<Holding> own = all.Where(lot => Map.Buildings[lot.Building] == kind).ToList();
            Assert.Equal(Styled.Contains(kind.Id), kind.Styles.Count > 0);
            Assert.All(own, lot => Assert.InRange(lot.Style, 0, kind.Styles.Count));
            for (int style = 1; style <= kind.Styles.Count; style++) Assert.InRange(own.Count(lot => lot.Style == style), 2, own.Count(lot => lot.Style == 0));
        }
        Assert.Equal(16, Map.Buildings.Sum(kind => kind.Styles.Count));

        // Another game has other homes in other places, and the same game always the same ones.
        Assert.Equal(all.Select(lot => lot.Style), All(World()).Where(lot => lot.Building >= 0).Select(lot => lot.Style));
        Assert.NotEqual(all.Take(4_000).Select(lot => lot.Style), All(World(2)).Where(lot => lot.Building >= 0).Take(4_000).Select(lot => lot.Style));
    }

    [Fact]
    public void Painters_come_for_a_few_days_and_the_house_is_worth_the_same()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "house");
        var paint = new HomePaint(1, 2, 3);
        Money before = Cash(world), cost = world.Estate.PaintPrice(lot, paint), paid = lot.Paid, value = world.Estate.ValueOf(lot);
        Assert.InRange((double)cost.Cents / 100 / lot.Area, 3.9, 4.3);
        Must(world, new PaintLot(lot.Lot, paint));
        Assert.Equal(cost, before - Cash(world));
        Assert.Equal(paid + cost, lot.Paid);
        Assert.Equal(value, world.Estate.ValueOf(lot));
        Assert.True(lot.Painting && lot.Paint.IsOriginal);
        Assert.Contains("Painters are at work", Do(world, new PaintLot(lot.Lot, default)).Message);
        Assert.Equal("", Quote(world, lot).WallColor);

        Assert.DoesNotContain(Days(world, Map.Paints.Days - 1), text => text.Contains("painters"));
        Assert.Contains(Days(world, 2), text => text.StartsWith("The painters are done. ", StringComparison.Ordinal));
        Assert.Equal(paint, lot.Paint);
        LotQuote quote = Quote(world, lot);
        Assert.Equal((Map.Paints.Walls[0].Color, Map.Paints.Roofs[1].Color, Map.Paints.Doors[2].Color), (quote.WallColor, quote.RoofColor, quote.DoorColor));
        Assert.EndsWith("#" + quote.WallColor + "," + quote.RoofColor + "," + quote.DoorColor, CityMap.PictureOf(quote));

        // Only what changes is paid for.
        Assert.Contains("already has those colors", Do(world, new PaintLot(lot.Lot, paint)).Message);
        Money door = world.Estate.PaintPrice(lot, new HomePaint(1, 2, 4)), back = world.Estate.PaintPrice(lot, default);
        Assert.InRange((double)back.Cents / door.Cents, 15, 25);
        Must(world, new PaintLot(lot.Lot, default));
        Days(world, Map.Paints.Days + 1);
        Assert.True(lot.Paint.IsOriginal);
        Assert.DoesNotContain("#", CityMap.PictureOf(Quote(world, lot)));
    }

    [Fact]
    public void Painters_refuse_what_they_cannot_do()
    {
        GameWorld world = World();
        Holding house = Buy(world, "cottage"), shop = Buy(world, "shop");
        Assert.Contains("only work on houses", Do(world, new PaintLot(shop.Lot, new HomePaint(1, 0, 0))).Message);
        Assert.Contains("do not have that color", Do(world, new PaintLot(house.Lot, new HomePaint(Map.Paints.Walls.Count + 1, 0, 0))).Message);
        Holding other = All(world).First(lot => lot.Owner == null && world.Estate.KindOf(lot)?.Id == "house");
        Assert.False(Do(world, new PaintLot(other.Lot, new HomePaint(1, 0, 0))).Accepted);
        Must(world, new TransferMoney(world.PlayerCash, world.MoneyIssuer, Cash(world)));
        Assert.False(Do(world, new PaintLot(house.Lot, new HomePaint(1, 0, 0))).Accepted);
    }

    [Fact]
    public void A_mansion_goes_up_in_the_style_that_was_ordered()
    {
        GameWorld world = World();
        int kind = Map.FindBuilding("mansion"), style = Map.Buildings[kind].Styles.FindIndex(item => item.Id == "tudor") + 1;
        Holding lot = All(world).First(item => item.Building < 0 && item.Owner == null && world.Estate.MayBuild(world.Estate.GroundOf(item), kind) && world.Estate.AuctionOf(item.Lot) == null);
        Must(world, new BuyLot(lot.Lot, world.Estate.ListingOf(lot).Asking * Fix.Ratio(12, 10), Money.Zero, 0, false));
        lot = world.Estate.Find(lot.Lot)!;
        Assert.Contains("do not know that style", Do(world, new OrderBuilding(lot.Lot, kind, 7)).Message);
        Must(world, new OrderBuilding(lot.Lot, kind, style));
        Assert.StartsWith("Tudor manor at ", world.JobOn(lot.Lot)!.Name);
        Days(world, FirmEngine.BiddingDays + 1);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        for (int days = 0; world.JobOn(lot.Lot) != null && days < 1_500; days++) Days(world, 1);
        Assert.Equal((kind, style), (lot.Building, lot.Style));
        LotQuote quote = Quote(world, lot);
        Assert.Equal(("tudor", "Tudor manor", "mansion_tudor-0"), (quote.Style, quote.StyleName, CityMap.PictureOf(quote)));

        // Its garden already has a pool.
        int pool = Map.Extras.FindIndex(extra => extra.Id == Estate.PoolId);
        Assert.False(world.Estate.CanAdd(lot, pool));
        Assert.True(world.Estate.CanAdd(new Holding { Lot = lot.Lot, Building = kind, Area = 16_000 }, pool));
    }

    [Fact]
    public void Paint_and_style_are_in_the_save()
    {
        GameWorld world = World();
        Holding villa = Buy(world, "villa", lot => lot.Style > 0);
        Must(world, new PaintLot(villa.Lot, new HomePaint(5, 6, 7)));
        var root = new JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld again = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), again.StateHash());
        Holding same = again.Estate.Find(villa.Lot)!;
        Assert.Equal((villa.Style, true, new HomePaint(5, 6, 7)), (same.Style, same.Painting, same.NextPaint));
        Days(world, 8);
        Days(again, 8);
        Assert.Equal(world.StateHash(), again.StateHash());
        Assert.Equal(new HomePaint(5, 6, 7), same.Paint);
    }

    // ---- Pictures --------------------------------------------------------------------------------------------

    private static string Art(string name) => Path.Combine(AppContext.BaseDirectory, "art", name);

    [Fact]
    public void Every_home_that_takes_paint_has_a_mark_from_every_side()
    {
        var missing = new List<string>();
        foreach (string name in CitySprites.Names)
        {
            string kind = name.Substring(0, name.IndexOf('-'));
            bool takes = Map.Buildings.Exists(item => item.TakesPaint && (kind == item.Id || kind.StartsWith(item.Id + "_", StringComparison.Ordinal)) && !(item.Id == "ranch" && kind.StartsWith("ranch_house", StringComparison.Ordinal)));
            Assert.True(takes == HomeColors.Original(name, 0).Length > 0, name);
            if (!takes) continue;
            for (int side = 0; side < 4; side++)
            {
                PaintJob job = HomeColors.JobOf(HomeColors.Paint("city" + (side == 0 ? "" : side.ToString()) + "/" + name, "ffffff", "000000", "ff0000"))!;
                if (!File.Exists(Art(job.Picture + ".png"))) missing.Add(job.Picture);
                if (!File.Exists(Art(job.Mark + ".png"))) missing.Add(job.Mark);
            }
        }
        foreach (string file in Directory.GetFiles(Art("photo")).Select(path => "photo/" + Path.GetFileNameWithoutExtension(path)))
        {
            if (HomeColors.JobOf(HomeColors.Paint(file, "ffffff", "", "")) is PaintJob job && !File.Exists(Art(job.Mark + ".png"))) missing.Add(job.Mark);
        }
        Assert.True(missing.Count == 0, missing.Count + " missing: " + string.Join(", ", missing.Take(20)));
    }

    [Fact]
    public void A_painted_picture_says_what_to_do_in_its_name()
    {
        string name = HomeColors.Paint("city2/villa_tuscan_tall_worn-0", "f1efe9", "", "a52a2a");
        Assert.Equal("city2/villa_tuscan_tall_worn-0#f1efe9,,a52a2a", name);
        PaintJob job = HomeColors.JobOf(name)!;
        Assert.Equal(("city2/villa_tuscan_tall_worn-0", "mark2/villa_tuscan_tall-0"), (job.Picture, job.Mark));
        Assert.Equal((0xd8 / 255f, 0xab / 255f, 0x6b / 255f), job.Old[0]);
        Assert.Equal((0xf1 / 255f, 0xef / 255f, 0xe9 / 255f), job.New[0]);
        Assert.Null(job.New[1]);
        Assert.Equal("markphoto/house-1-b", HomeColors.JobOf("photo/house_worn-1-b#f1efe9,,")!.Mark);
        Assert.Null(HomeColors.JobOf("city/house-1"));

        // Nobody sees the roof of a row house, and both houses get the same walls.
        Assert.Equal("townhouse-0", HomeColors.Paint("townhouse-0", "", "000000", ""));
        PaintJob row = HomeColors.JobOf("city/townhouse-0#f1efe9,,")!;
        Assert.True(row.New[0] != null && row.New[0] == row.New[1] && row.Old[0] != row.Old[1]);
        Assert.Equal("office_block-0", HomeColors.Paint("office_block-0", "ffffff", "ffffff", "ffffff"));
    }
}
