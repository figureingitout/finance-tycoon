using System.Linq;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Short stretches in which everybody trades at once.</summary>
public class BurstTests
{
    private static readonly GameDate Monday = GameDate.Of(2027, 3, 1);

    [Fact]
    public void Bursts_come_only_between_the_bells_and_end_within_three_quarters_of_an_hour()
    {
        int bursts = 0, quarters = 0, longest = 0, up = 0;
        for (int place = 0; place < 200; place++)
        {
            for (int day = 0; day < 5; day++)
            {
                GameDate date = Monday.AddDays(day);
                foreach (int minute in new[] { 0, 5 * 60, 9 * 60 + 29, 16 * 60, 23 * 60 + 59 }) Assert.Equal(Fix.One, Bursts.At(7, place, date, minute));
                int length = 0;
                for (int minute = 570; minute < 960; minute++)
                {
                    Fix now = Bursts.At(7, place, date, minute, out int side);
                    Assert.Equal(now, Bursts.At(7, place, date, minute));
                    if (minute % 15 != 0)
                    {
                        Assert.Equal(now, Bursts.At(7, place, date, minute - 1));
                        continue;
                    }
                    quarters++;
                    if (side == 0)
                    {
                        Assert.Equal(Fix.Ratio(85, 100), now);
                        length = 0;
                        continue;
                    }
                    Assert.True(now >= Fix.FromInt(3) && now <= Fix.FromInt(8));
                    if (++length == 1) bursts++;
                    if (side > 0) up++;
                    longest = System.Math.Max(longest, length);
                }
            }
            Assert.Equal(Fix.One, Bursts.At(7, place, Monday.AddDays(5), 700));
        }
        Assert.InRange(bursts / 1_000.0, 0.9, 1.5); // About one a day in each share.
        Assert.InRange(longest, 3, 9); // One can follow right after another.
        Assert.NotEqual(0, up);
        Assert.NotEqual(Bursts.At(7, 1, Monday, 700), Enumerable.Range(0, 50).Select(seed => Bursts.At((ulong)seed, 1, Monday, 700)).Max());
    }

    /// <summary>Whether an hour goes by at once or minute by minute must not matter, also when a pause begins in the middle of it.</summary>
    [Theory]
    [InlineData(7)]
    [InlineData(12)]
    [InlineData(31)]
    public void Hours_at_once_and_minute_by_minute_give_the_same_world(int seed)
    {
        GameWorld atOnce = TestPack.NewWorld((ulong)seed), slowly = TestPack.NewWorld((ulong)seed);
        GameWorld[] both = { atOnce, slowly };
        foreach (GameWorld world in both)
        {
            var gift = new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000));
            Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, gift).Accepted);
            Do(world, new OpenBrokerage(Money.FromUnits(900_000_000)));
        }
        while (atOnce.Hour != 11 || atOnce.Today.IsWeekend || atOnce.Today.Day < 10) PassHour();

        // Shares pause by themselves only now and then, so somebody buys enough of a small one. Some have so many sellers waiting that the next one is tried.
        foreach (GameWorld world in both) world.PassMinutes(20);
        Company? small = null;
        foreach (Company next in atOnce.Companies.Companies.Where(c => c.State == CompanyState.Listed && !atOnce.Exchange.Listings[c.Listing].IsHalted).OrderBy(c => Exchange.Cost(atOnce.Exchange.Listings[c.Listing].Last, atOnce.Exchange.Listings[c.Listing].Shares).Cents).Take(5).ToList())
        {
            foreach (GameWorld world in both) Do(world, new PlaceOrder(next.Settings.Id, TradeSide.Buy, TradeType.Market, world.Exchange.Listings[next.Listing].Shares / 10, 0, false));
            Assert.Equal(atOnce.Exchange.Listings[next.Listing].Halted, slowly.Exchange.Listings[next.Listing].Halted);
            if (atOnce.Exchange.Listings[next.Listing].Halted != HaltKind.Pause) continue;
            small = next;
            break;
        }
        Assert.NotNull(small);
        atOnce.Tick();
        slowly.PassMinutes(40);
        for (int hour = 0; hour < 2 * GameClock.TicksPerDay; hour++) PassHour();
        Assert.False(atOnce.Exchange.Listings[small!.Listing].IsHalted);
        Assert.Equal(atOnce.StateHash(), slowly.StateHash());

        static void Do(GameWorld world, Command command) => Assert.True(world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted);
        void PassHour()
        {
            atOnce.Tick();
            slowly.PassMinutes(60);
        }
    }
}
