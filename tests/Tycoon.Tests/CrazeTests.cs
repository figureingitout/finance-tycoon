using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class CrazeTests
{
    [Fact]
    public void Crazes_come_to_a_few_shares_and_always_end()
    {
        int began = 0, ended = 0, doubled = 0;
        for (ulong seed = 1; seed <= 3; seed++)
        {
            GameWorld world = TestPack.NewWorld(seed, new RunRules { Surprises = false });
            IReadOnlyList<Company> companies = world.Companies.Companies;
            var hot = new Dictionary<int, Fix>();
            while (world.CurrentTick < 4 * 365 * GameClock.TicksPerDay)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents().Where(item => item.Kind == GameEventKind.CompanyNews))
                {
                    int index = item.Company.Listing;
                    if (item.Company.Kind == CompanyNewsKind.CrazeBegan)
                    {
                        began++;
                        Assert.True(world.Companies.At(index)!.Settings.Hype > Fix.Zero);
                        Assert.InRange(item.Company.Size.ToDecimal(), 0.10m, 0.36m);
                        hot.Add(index, world.Companies.At(index)!.Heat);
                    }
                    if (item.Company.Kind != CompanyNewsKind.CrazeEnded) continue;
                    ended++;
                    Assert.InRange(item.Company.Size.ToDecimal(), -0.95m, 0m);
                    Assert.True(hot.Remove(index));
                }
                foreach (int index in hot.Keys.ToArray())
                {
                    Company company = world.Companies.At(index)!;
                    if (company.State != CompanyState.Listed) hot.Remove(index);
                    if (company.State != CompanyState.Listed) continue;
                    Assert.True(company.IsHot);
                    if (company.Heat - hot[index] < Fix.Ratio(69, 100)) continue;
                    doubled++;
                    hot[index] = Fix.FromInt(100);
                }
            }
            Assert.All(companies, c => Assert.InRange(c.Heat.ToDecimal(), -0.5m, 2.6m));
            Assert.All(companies.Where(c => c.Settings.Hype == Fix.Zero), c => Assert.True(c.Heat == Fix.Zero && !c.IsHot));
            Assert.InRange(companies.Concat(world.Companies.Gone).Count(c => c.Settings.Hype > Fix.Zero), 40, 95);
        }
        string all = $"{began} began, {ended} ended, {doubled} doubled";
        Assert.True(began is >= 250 and <= 1_100, all);
        Assert.True(began - ended is >= 0 and <= 110, all);
        Assert.True(doubled is >= 30 and <= 360, all);
    }

    [Fact]
    public async Task A_craze_is_marked_in_the_list_and_survives_a_save()
    {
        var game = new LocalGameService(2, TestPack.Modern);
        while (!game.World.Companies.Companies.Any(c => c.IsHot)) game.World.Tick();
        Company company = game.World.Companies.Companies.First(c => c.IsHot);
        QuoteView quote = (await game.GetMarketAsync()).Quotes.Single(q => q.Id == company.Settings.Id);
        Assert.True(quote.IsHot && quote.IsWild);

        GameWorld again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World;
        TestPack.Run(again, 200);
        TestPack.Run(game.World, 200);
        Assert.Equal(game.World.StateHash(), again.StateHash());
    }
}
