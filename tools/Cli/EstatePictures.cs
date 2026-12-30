using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the map and of everything one can do with land and buildings.</summary>
    internal static class EstatePictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show(place);
                await shoot(name, size);
            }
            async Task Sheet(string place, string name, params string[] presses)
            {
                app.ShowSheet(place);
                foreach (string label in presses) await (await app.BuildAsync()).Sheet!.AllButtons().First(button => button.Label.StartsWith(label, StringComparison.Ordinal)).Run();
                await shoot(name, null);
                await (await app.BuildAsync()).Sheet!.Help!.Run();
            }
            async Task Must(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(command.Kind + ": " + result.Message);
            }
            void Days(int days)
            {
                game.Pass(days * 24);
            }

            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000_000)));
            await Show("property", "property-first");
            await Show("cities", "cities");
            await Show("city:0", "city");
            CityView city = (await game.GetCityAsync(0))!;
            var towns = new List<TownView>();
            foreach (TownQuote quote in city.Towns) towns.Add((await game.GetTownAsync(quote.Index))!);
            LotQuote Find(Func<LotQuote, bool> wanted) => towns.SelectMany(town => town.Lots).Where(lot => !lot.Mine && !lot.HasAuction && lot.Leaseback.Length == 0 && lot.Works < Fix.Zero && wanted(lot)).OrderByDescending(lot => lot.ForSale).ThenByDescending(lot => lot.Size).First();
            LotQuote rental = Find(lot => lot.Building == "apartments"), house = Find(lot => lot.Building == "house"), land = Find(lot => lot.Building.Length == 0), office = Find(lot => lot.Building == "office_small");
            app.Show("city:0");
            async Task Pick(LotQuote lot, string name)
            {
                app.Show("lot:" + lot.Number);
                await shoot(name + "-lot", null);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Show it on the map").Run();
                await shoot(name + "-map", null);
            }
            foreach (TownView town in towns)
            {
                await Show("town:" + town.Quote.Index, "town-" + towns.IndexOf(town));
                await Show("townmap:" + town.Quote.Index, "townmap-" + towns.IndexOf(town));

                // The same neighborhood from its other three sides, and back.
                for (int turn = 1; turn <= 4; turn++)
                {
                    await (await app.BuildAsync()).Page.AllButtons().First(button => button.Spoken.Contains("quarter to the left")).Run();
                    if (turn < 4) await shoot("townmap-" + towns.IndexOf(town) + "-turned-" + turn, null);
                }
            }
            await Pick(rental, "rental");
            await Sheet("layers:" + towns.First(town => town.Quote.Name == rental.Town).Quote.Index, "layers");
            app.Show("town:" + towns.First(town => town.Quote.Name == rental.Town).Quote.Index);
            await shoot("town-long", new LayoutOptions { Height = 2600 });
            await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "All").Run();
            await shoot("town-all", new LayoutOptions { Height = 2600 });
            await Sheet("sortlots:town", "sortlots");
            app.Show("citylots:0");
            await shoot("citylots", new LayoutOptions { Height = 1600 });
            foreach (LotQuote lot in new[] { rental, house, office }) await game.SaveLotAsync(lot.Number, true);
            await Show("savedlots", "savedlots");
            app.Show("lot:" + house.Number);
            await shoot("house-page", new LayoutOptions { Height = 2000 });
            app.Show("lot:" + land.Number);
            await shoot("land-page", new LayoutOptions { Height = 1600 });
            await Sheet("buylot:" + rental.Number, "buylot", "The most");
            await Sheet("buylot:" + house.Number, "buylot-live", "Half");

            async Task Buy(LotQuote lot, bool live)
            {
                LotView view = (await game.GetLotAsync(lot.Number))!;
                await Must(new BuyLot(lot.Number, view.PriceNow, view.PriceNow * Fix.Ratio(1, 2), 30, live));
            }
            await Buy(house, true);
            await Must(new BuyLot(rental.Number, (await game.GetLotAsync(rental.Number))!.PriceNow, Money.Zero, 0, false));
            await Must(new BuyLot(land.Number, (await game.GetLotAsync(land.Number))!.PriceNow, Money.Zero, 0, false));
            await Must(new BuyLot(office.Number, (await game.GetLotAsync(office.Number))!.PriceNow, Money.Zero, 0, false));
            await Must(new SetLetting(rental.Number, true, Fix.One, Tycoon.Sim.Property.Care.Full, true));
            await Sheet("build:" + land.Number, "build");
            LotView ground = (await game.GetLotAsync(land.Number))!;
            await Must(new OrderBuilding(land.Number, ground.Plans[0].Building));
            for (int day = 0; day < 40 && (await game.GetLotAsync(land.Number))!.Works?.State == JobState.Bidding; day++) Days(1);
            await Show("lot:" + land.Number, "choose-builder");
            if ((await game.GetLotAsync(land.Number))!.Works is { State: JobState.Choosing }) await Must(new ChooseBuilder(land.Number, 0));
            Days(150);
            await Pick(land, "building");
            await Must(new SellLot(office.Number, office.Value));
            for (int day = 0; day < 200 && (await game.GetLotAsync(office.Number)) is { Quote: { Mine: true, Offer: { Cents: 0 } } }; day++) Days(1);
            await Show("lot:" + office.Number, "offer-lot");
            await Show("property", "property");
            await Show("lots", "lots");
            await Show("home", "home-own");
            await Show("lot:" + rental.Number, "lot-own");
            foreach (string sheet in new[] { "rentout", "uselot", "mortgage", "selllot" }) await Sheet(sheet + ":" + rental.Number, sheet);
            await Show("lot:" + house.Number, "lot-house");
            await Sheet("upgrade:" + house.Number, "upgrade-house");
            await Sheet("upgrade:" + rental.Number, "upgrade");
            await Sheet("upgrade:" + office.Number, "upgrade-office");
            LotView flats = (await game.GetLotAsync(rental.Number))!;
            await Must(new UpgradeLot(rental.Number, JobWork.Renovation, flats.Finish + 1));
            for (int day = 0; day < 40 && (await game.GetLotAsync(rental.Number))!.Works?.State == JobState.Bidding; day++) Days(1);
            await Show("lot:" + rental.Number, "choose-renovator");
            await Must(new ChooseBuilder(rental.Number, 0));
            Days(30);
            await Show("lot:" + rental.Number, "renovating");
            await Show("lots", "lots-renovating");
            for (int day = 0; day < 400 && (await game.GetLotAsync(rental.Number))!.Works != null; day++) Days(1);
            await Show("lot:" + rental.Number, "renovated");
            foreach (string id in new[] { "side_wing", "pool" })
            {
                int extra = world.Estate.Map.Extras.FindIndex(item => item.Id == id);
                if (!world.Estate.CanAdd(world.Estate.Find(house.Number)!, extra)) continue;
                await Must(new UpgradeLot(house.Number, JobWork.Addition, extra));
                for (int day = 0; day < 40 && (await game.GetLotAsync(house.Number))!.Works?.State == JobState.Bidding; day++) Days(1);
                await Must(new ChooseBuilder(house.Number, 0));
                Days(70);
                await Show("lot:" + house.Number, "adding-" + id);
                for (int day = 0; day < 900 && (await game.GetLotAsync(house.Number))!.Works != null; day++) Days(1);
            }
            await Show("lot:" + house.Number, "house-bigger");
            foreach (UpgradeView plan in (await game.GetLotAsync(house.Number))!.Upgrades.Where(item => item.Name.Length > 0).Take(2).Append(new UpgradeView { Work = JobWork.Renovation, Goal = 4 }))
                await game.SubmitAsync(new UpgradeLot(house.Number, plan.Work, plan.Goal));
            Days(FirmEngine.BiddingDays + 1);
            await Show("lot:" + house.Number, "several-bids", new LayoutOptions { Width = 440, Height = 1900, Safe = new Edges(59, 0, 34, 0) });
            foreach (WorksView job in (await game.GetLotAsync(house.Number))!.Jobs) if (job.State == JobState.Choosing) await Must(new ChooseBuilder(house.Number, 0, job.Number));
            Days(6);
            WorksView first = (await game.GetLotAsync(house.Number))!.Jobs[0];
            await Must(new RushJob(house.Number, first.Number, JobPace.Overtime));
            await Show("lot:" + house.Number, "several-jobs");
            await Sheet("rushjob:" + house.Number + "-" + (await game.GetLotAsync(house.Number))!.Jobs[1].Number, "rushjob");
            await Sheet("upgrade:" + house.Number, "upgrade-more");
            for (int day = 0; day < 400 && ((await game.GetEstateAsync()).Auctions.Count == 0 || (await game.GetEstateAsync()).Leasebacks.Count == 0); day++) Days(1);
            await Show("auctions", "auctions");
            await Show("leasebacks", "leasebacks");
            EstateView estate = await game.GetEstateAsync();
            await Show("lot:" + estate.Leasebacks[0].Number, "leaseback");
            await Show("lot:" + estate.Auctions[0].Number, "auction");
            await Sheet("bidlot:" + estate.Auctions[0].Number, "bidlot");
            await Show("portfolio", "portfolio-estate");

            FirmKind kind = world.Firms.Settings.Kinds.First(item => item.Builds && item.SmallestJob < 3_000);
            await Must(new FoundFirm(kind.Id, "north", "Reed Homes", Money.FromUnits(3_000_000), 0));
            int builder = world.Firms.Firms[world.Firms.Firms.Count - 1].Number;
            Days(200);
            await Show("firm:" + builder, "firm-builder");
            await Show("firmjobs:" + builder, "firmjobs");
            var tall = new LayoutOptions { Width = 440, Height = 1700, Safe = new Edges(59, 0, 34, 0) };
            await Show("portfolio", "portfolio-own", tall);
            await Show("worth", "worth-own", tall);
            JobsView jobs = (await game.GetBuildingJobsAsync(builder))!;
            if (jobs.Open.Count > 0) await Sheet("bidjob:" + builder + "-" + jobs.Open[0].Number, "bidjob");

            for (int day = 0; day < 900 && (await game.GetLotAsync(land.Number))!.Works != null; day++) Days(1);
            await Show("lot:" + land.Number, "before-floors");
            await Sheet("upgrade:" + land.Number, "upgrade-empty");
            LotView empty = (await game.GetLotAsync(land.Number))!;
            await Must(new UpgradeLot(land.Number, JobWork.Floors, empty.Upgrades.Where(item => item.Work == JobWork.Floors).Max(item => item.Goal)));
            for (int day = 0; day < 40 && (await game.GetLotAsync(land.Number))!.Works?.State == JobState.Bidding; day++) Days(1);
            await Must(new ChooseBuilder(land.Number, 0));
            Days(60);
            await Show("lot:" + land.Number, "adding-floors");
            for (int day = 0; day < 900 && (await game.GetLotAsync(land.Number))!.Works != null; day++) Days(1);
            await Pick(land, "taller");
        }
    }
}
