using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class GoodsTests
{
    private readonly GameWorld _world = TestPack.NewBusinessWorld(6);
    private GoodsEngine Goods => _world.Goods;

    private int Find(string id) => Goods.Settings.Find(id);

    [Fact]
    public void There_are_forty_goods_and_every_input_is_one_of_them()
    {
        Assert.Equal(40, Goods.Goods.Count);
        Assert.Equal(12, Goods.Settings.Groups.Count);
        Assert.Equal(4, Goods.Settings.Regions.Count);
        foreach (GoodSettings good in Goods.Settings.Goods)
        {
            Assert.Equal(Fix.One, good.MadeIn.Aggregate(Fix.Zero, (sum, share) => sum + share));
            Assert.All(good.Inputs, input => Assert.InRange(input.Good, 0, 39));
        }
    }

    [Fact]
    public void Nothing_appears_or_vanishes_and_prices_stay_sane()
    {
        TestPack.Run(_world, 1_000);
        foreach (Good good in Goods.Goods)
        {
            Assert.Equal(0, good.Missing);
            Assert.InRange((double)good.RealPrice.ToDecimal(), 0.3, 3.0);
            Assert.All(good.Markets, market => Assert.True(market.Stock >= 0));
        }
    }

    [Fact]
    public void Buying_a_lot_raises_the_price_there_and_the_foreign_seller_caps_it()
    {
        TestPack.Run(_world, 30);
        GameWorld calm = TestPack.NewBusinessWorld(6);
        TestPack.Run(calm, 30);
        int brick = Find("bricks");
        for (int day = 0; day < 40; day++)
        {
            Goods.Buy(brick, 0, Goods.Goods[brick].Markets[0].Stock / 4);
            TestPack.Run(_world, 1);
            TestPack.Run(calm, 1);
        }
        Assert.True(Goods.PriceOf(brick, 0) > calm.Goods.PriceOf(brick, 0) * Fix.Ratio(105, 100));
        Assert.True(Goods.PriceOf(brick, 0) < Goods.ImportPrice(brick) * Fix.Ratio(3, 2));
        Assert.Equal(0, Goods.Goods[brick].Missing);
    }

    [Fact]
    public void A_dear_material_makes_what_is_made_from_it_dearer()
    {
        GameWorld calm = TestPack.NewBusinessWorld(6);
        int ore = Find("copper_ore"), wire = Find("copper_wire");
        for (int day = 0; day < 200; day++)
        {
            for (int r = 0; r < 4; r++) Goods.Buy(ore, r, Goods.Goods[ore].Markets[r].Stock / 6);
            TestPack.Run(_world, 1);
            TestPack.Run(calm, 1);
        }
        Assert.True(Goods.Goods[ore].RealPrice > calm.Goods.Goods[ore].RealPrice);
        Assert.True(Goods.Goods[wire].RealPrice > calm.Goods.Goods[wire].RealPrice);
    }

    [Fact]
    public void Strikes_and_storms_reach_the_news_and_open_the_right_good()
    {
        var game = new LocalGameService(6, TestPack.Modern);
        for (int hour = 0; hour < 400 * 24; hour++) game.Step();
        List<NewsItem> news = game.Record.News(NewsGroup.Economy).Where(item => item.Topic == NoticeTopic.Goods).ToList();
        Assert.NotEmpty(news);
        Assert.All(news, item => Assert.True(game.World.Goods.Settings.Find(item.Company) >= 0));
        Assert.Contains(news, item => item.Text.Contains(" in ") && item.Text.EndsWith("may get scarce"));
        foreach (GoodSettings good in game.World.Goods.Settings.Goods)
        {
            GoodView view = GoodsReader.One(game.World, good.Id)!;
            Assert.Equal(4, view.Regions.Count);
            Assert.NotEmpty(view.Days);
            Assert.True(view.Quote.Price > Money.Zero);
        }
        Assert.Null(GoodsReader.One(game.World, "unicorns"));
        ulong before = game.World.StateHash();
        GoodsReader.All(game.World);
        FirmReader.All(game.World);
        Assert.Equal(before, game.World.StateHash());
    }

    [Theory]
    [InlineData("goods.json", "\"import_markup\": 0.25", "\"import_markup\": -1", "import_markup")]
    [InlineData("businesses.json", "\"coffee_cart\"", "\"coffee_shop\"", "coffee_shop")]
    [InlineData("businesses.json", "\"coffee\": 0.1,", "\"unicorns\": 0.1,", "unicorns")]
    public void Mistakes_in_the_data_are_named(string file, string old, string with, string says)
    {
        var broken = Assert.ThrowsAny<Exception>(() => EraPack.Load(new TestPack().Replace(file, old, with)));
        Assert.Contains(says, broken.Message);
    }
}
