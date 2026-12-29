using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Coins in the player's own wallet: moving, locking up, thieves, tax and loans.</summary>
public class CoinWalletTests
{
    private const string Pays = "vaporloom";

    private static GameWorld World(long cash = 2_000_000, bool surprises = false)
    {
        var world = TestPack.NewWorld(3, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = surprises });
        Ok(world, new OpenBrokerage(Money.FromUnits(cash / 2)));
        return world;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static void Ok(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
    }

    private static void No(GameWorld world, Command command, string says)
    {
        CommandResult result = Do(world, command);
        Assert.False(result.Accepted, result.Message);
        Assert.Contains(says, result.Message);
    }

    private static void Buy(GameWorld world, string id, long units) => Ok(world, new PlaceOrder(id, TradeSide.Buy, TradeType.Market, units, 0, false));
    private static CommandResult Sell(GameWorld world, string id, long units) => Do(world, new PlaceOrder(id, TradeSide.Sell, TradeType.Market, units, 0, false));
    private static void Pass(GameWorld world, int hours) { for (int i = 0; i < hours; i++) world.Tick(); }
    private static long At(GameWorld world, string id) => world.Broker.AtBroker(world.PlayerBroker!, world.Coins.Find(id)!.Listing);
    private static long Held(GameWorld world, string id) => world.Broker.SharesOf(world.PlayerBroker!, world.Coins.Find(id)!.Listing);
    private static WalletCoins? Wallet(GameWorld world, string id) => Broker.WalletOf(world.PlayerBroker!, world.Coins.Find(id)!.Listing);

    [Fact]
    public void Coins_go_out_at_once_and_come_back_within_an_hour()
    {
        GameWorld world = World();
        Buy(world, Pays, 1_000);
        Money worth = world.NetWorthOf(world.PlayerPerson);
        Ok(world, new MoveCoins(Pays, CoinMove.ToWallet, 600));
        Assert.Equal(400, At(world, Pays));
        Assert.Equal(1_000, Held(world, Pays));
        Assert.Equal(worth, world.NetWorthOf(world.PlayerPerson));
        Assert.False(Sell(world, Pays, 500).Accepted);
        No(world, new MoveCoins(Pays, CoinMove.ToWallet, 500), "Your broker does not hold that many");
        No(world, new MoveCoins(Pays, CoinMove.ToBroker, 700), "Your wallet does not hold that many");
        No(world, new MoveCoins(Pays, CoinMove.ToBroker, 0), "above zero");
        Ok(world, new MoveCoins(Pays, CoinMove.ToBroker, 100));
        No(world, new MoveCoins(Pays, CoinMove.ToBroker, 100), "already on their way");
        Assert.Equal(400, At(world, Pays));
        Pass(world, 2);
        Assert.Equal(500, At(world, Pays));
        Assert.True(Sell(world, Pays, 500).Accepted);
        Assert.Equal(500, Held(world, Pays));
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Locked_coins_earn_new_ones_that_count_as_income()
    {
        GameWorld world = World();
        Buy(world, Pays, 100_000);
        No(world, new MoveCoins("bytenugget", CoinMove.Lock, 1), "pays nothing");
        Ok(world, new MoveCoins(Pays, CoinMove.ToWallet, 100_000));
        Ok(world, new MoveCoins(Pays, CoinMove.Lock, 100_000));
        No(world, new MoveCoins(Pays, CoinMove.ToBroker, 1), "Your wallet does not hold that many");
        Money income = world.Taxes.FileOf(world.Player).Year.Interest;
        Coin coin = world.Coins.Find(Pays)!;
        Pass(world, 24 * 7 * 20);
        WalletCoins wallet = Wallet(world, Pays)!;
        double part = wallet.Locked / 100_000.0 - 1, usual = (double)coin.Settings.Reward.ToDecimal() * 20 / 52;
        Assert.InRange(part, usual * 0.9, usual * 1.1);
        Assert.Equal(wallet.Units, wallet.Locked);
        Assert.Equal(wallet.Units, Held(world, Pays));
        Assert.True(world.Taxes.FileOf(world.Player).Year.Interest - income >= wallet.Earned);
        Assert.Equal(wallet.Units, world.PlayerBroker!.Lots.Where(lot => lot.Listing == coin.Listing).Sum(lot => lot.Shares));
        Assert.Equal(world.Exchange.Listings[coin.Listing].Shares, world.Exchange.CountShares(coin.Listing));

        Ok(world, new MoveCoins(Pays, CoinMove.Unlock, wallet.Locked));
        long units = wallet.Units;
        Pass(world, 24 * (coin.Settings.DaysToLeave - 1));
        Assert.Equal(0, wallet.Free);
        Pass(world, 48);
        Assert.Equal(units, wallet.Free);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Thieves_take_from_the_broker_and_never_from_a_wallet()
    {
        GameWorld world = World();
        Buy(world, Pays, 1_000);
        Buy(world, "bytenugget", 1_000);
        Ok(world, new MoveCoins(Pays, CoinMove.ToWallet, 1_000));
        world.RobVault(Fix.Ratio(25, 100));
        Assert.Equal(1_000, Held(world, Pays));
        Assert.Equal(750, Held(world, "bytenugget"));
        Assert.Equal(750, At(world, "bytenugget"));
        foreach (Coin coin in world.Coins.Coins) Assert.Equal(world.Exchange.Listings[coin.Listing].Shares, world.Exchange.CountShares(coin.Listing));
        Pass(world, 30);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Nothing_is_stolen_in_a_calm_run()
    {
        GameWorld world = World();
        Buy(world, "bytenugget", 1_000);
        Pass(world, 24 * 365 * 3);
        Assert.Equal(1_000, Held(world, "bytenugget"));
    }

    [Fact]
    public void Coins_behind_a_loan_have_to_stay_at_the_broker()
    {
        GameWorld world = World(400_000);
        Ok(world, new SetMargin(true));
        Coin coin = world.Coins.Find("bytenugget")!;
        long units = Exchange.Affordable(Money.FromUnits(150_000), world.Exchange.Listings[coin.Listing].Last);
        Buy(world, "bytenugget", units);
        Listing peach = world.Exchange.Listings[world.Companies.Find("peach")!.Listing];
        Buy(world, "peach", Exchange.Affordable(Money.FromUnits(88_000), peach.Last));
        Assert.True(world.PlayerBroker!.Loan > Money.Zero);
        // Once the shares have lost some of their worth, the coins are part of what stands behind the loan.
        long paid = peach.Last;
        for (int hour = 0; hour < 24 * 365 && peach.Last > paid * 90 / 100; hour++) Pass(world, 1);
        Assert.True(peach.Last <= paid * 90 / 100);
        No(world, new MoveCoins("bytenugget", CoinMove.ToWallet, units), "stand behind what you borrowed");
        Assert.Null(Wallet(world, "bytenugget"));
    }

    [Fact]
    public void A_saved_wallet_goes_on_exactly_as_before()
    {
        GameWorld world = World(surprises: true);
        Buy(world, Pays, 5_000);
        Ok(world, new MoveCoins(Pays, CoinMove.ToWallet, 4_000));
        Ok(world, new MoveCoins(Pays, CoinMove.Lock, 3_000));
        Pass(world, 24 * 9 + 5);
        Ok(world, new MoveCoins(Pays, CoinMove.Unlock, 500));
        Ok(world, new MoveCoins(Pays, CoinMove.ToBroker, 300));
        GameWorld copy = SaveFile.Create(new SaveHeader { EraId = TestPack.Modern.Id }, world, new RunRecord(), false).Restore(TestPack.Modern);
        Assert.Equal(world.StateHash(), copy.StateHash());
        Pass(world, 24 * 30);
        Pass(copy, 24 * 30);
        Assert.Equal(world.StateHash(), copy.StateHash());
    }

    [Fact]
    public void A_split_of_the_units_splits_the_wallet_too()
    {
        GameWorld world = World(20_000_000);
        string[] ids = { "zipplebolt", "wobblegoose", "wirewiggle", "plugwhistle" };
        foreach (string id in ids)
        {
            Buy(world, id, 20_000);
            Ok(world, new MoveCoins(id, CoinMove.ToWallet, 15_000));
        }
        var powers = ids.ToDictionary(id => id, id => world.Coins.Find(id)!.UnitPower);
        for (int day = 0; day < 365 * 6 && ids.All(id => world.Coins.Find(id)!.UnitPower == powers[id]); day++) Pass(world, 24);
        string changed = ids.First(id => world.Coins.Find(id)!.UnitPower != powers[id]);
        long parts = Held(world, changed);
        Assert.NotEqual(20_000, parts);
        Assert.Equal(parts * 3 / 4, Wallet(world, changed)!.Units);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }
}
