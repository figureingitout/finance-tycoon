using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays the life behind the sample saves in tests/Tycoon.Tests/golden/saves. Each released save format keeps
    /// its file for good, so run this once per format and never overwrite an older one.
    /// </summary>
    internal static class SampleSave
    {
        public static byte[] Make(EraPack pack, ulong firstSeed, ulong step)
        {
            for (ulong seed = firstSeed; ; seed += step)
            {
                LocalGameService game = Play(pack, seed);
                GameWorld world = game.World;
                Firm? firm = FirmOf(world);
                bool Holds(string id) => world.Broker.SharesOf(world.PlayerBroker!, world.Assets.Find(id)) > 0;
                var parts = new (string Name, bool IsThere)[]
                {
                    ("job", world.PlayerPerson.Job == "office_clerk"), ("lots of shares and orders", world.PlayerBroker?.Lots.Count >= 4 && world.PlayerBroker.Orders.Count > 0), ("cards", world.PlayerPerson.Credit.Accounts.Count >= 3),
                    ("fund and bond", world.PlayerBroker != null && Holds("gold_fund") && Holds("peach_bond")), ("business with a deal and a loan", firm != null && firm.Contracts.Count > 0 && firm.Debt > Money.Zero && firm.Reports.Count > 4),
                    ("goods", world.Storage.Rooms.Count > 0 && world.Goods.Sent.Any(load => load.Firm == 0) && world.Goods.Sent.Any(load => load.Firm == firm?.Number)),
                    ("offer", world.Offers.Any(offer => offer.SetAside > Money.Zero)), ("launch", world.Launches.Any(launch => launch.Bids.Count > 0)), ("company to run", world.Companies.Companies.Any(c => c.Boss == world.Player.Value)),
                    ("lots", HasEveryKindOfLot(world)), ("Central Bank", HasBankWork(world)), ("banks", HasBanks(world)), ("contracts", HasContracts(world)), ("coins", HasCoins(world)), ("options", HasOptions(world)), ("story", HasStory(world)), ("family", HasFamily(world)), ("group", HasGroup(world)),
                    ("event", HasEvent(world)), ("rivals", HasRivals(world)), ("choices", HasChoices(world)), ("things", HasThings(world)), ("fund of my own", HasFund(world)), ("asset manager", HasManager(world)), ("casino", HasCasino(world)), ("giant projects", HasGiants(world)), ("giving", HasGiving(world)), ("lot abroad", HasAbroad(world)), ("trade", HasTrade(world)),
                    ("business abroad", world.Firms.Firms.Any(item => item.IsAbroad && item.Owner == world.Player)), ("idea", world.Firms.Firms.Any(item => item.HasIdea)), ("goal", world.Goal.IsDone), ("marks", game.Record.Marks.Earned.Count >= 10),
                };
                string missing = string.Join(", ", parts.Where(part => !part.IsThere).Select(part => part.Name));
                if (missing.Length == 0) return Pack(pack, game);
                System.Console.WriteLine($"seed {seed}: no {missing}");
            }
        }

        /// <summary>People who race the player, one of them with a building and one who was answered, and somebody from an earlier race.</summary>
        private static bool HasRivals(GameWorld world) =>
            world.PastRivals.Count > 0 && world.Rivals.Any(rival => rival.Lots.Count > 0) && world.Rivals.Any(rival => rival.Rich > 0) && world.Rivals.Any(rival => rival.Remarks.Any(item => item.Answer == RivalAnswer.Tease));

        /// <summary>One choice with an end, one that something may still come of, and a picked weekly goal.</summary>
        private static bool HasChoices(GameWorld world) =>
            world.Choices.Any(choice => choice.IsWaiting) && world.Choices.Any(choice => choice.IsOver && choice.End >= 0);

        /// <summary>Two fancy things, one of them given to the spouse.</summary>
        private static bool HasThings(GameWorld world) => world.Things.Count >= 2 && world.Things.Any(thing => thing.GivenTo.Length > 0);

        /// <summary>A hedge fund with clients, shares and something it sold short.</summary>
        private static bool HasFund(GameWorld world) =>
            world.FundOf(world.Player) is OwnFund fund && !fund.IsClosing && fund.Units > fund.Mine && world.Broker.AccountOf(fund.Actor) is BrokerAccount account && account.Lots.Exists(lot => lot.Shares > 0) && account.Lots.Exists(lot => lot.Shares < 0);

        private static void RunFund(GameWorld world)
        {
            if (world.FundOf(world.Player) == null)
            {
                world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, world.FundRules.LeastMoney * Fix.FromInt(2) + world.FundSetup));
                Do(world, new StartFund("Silver Lantern", world.FundRules.LeastMoney * Fix.FromInt(2)));
                foreach (string id in new[] { "growth_20_fund", "big_30_fund", "peach" })
                    if (world.FindListing(id) is int listing && listing >= 0) Do(world, new PlaceOrder(id, id == "peach" ? TradeSide.Short : TradeSide.Buy, TradeType.Market, world.FundRules.LeastMoney.Cents / (id == "peach" ? 10 : 2) / (world.Exchange.Listings[listing].Last / 100), 0, false, GameWorld.FundNumber));
            }
        }

        /// <summary>An asset manager with two ETFs that other people have money in. One of them is about to change what is inside.</summary>
        private static bool HasManager(GameWorld world) =>
            world.ManagerOf(world.Player) is AssetManager manager && manager.MonthlyFees.Count > 4 && world.EtfsOf(manager) is { Count: 2 } etfs && etfs.TrueForAll(etf => world.Assets.OthersIn(etf) > Money.Zero) && etfs.Exists(etf => etf.Made!.Next != null);

        private static void RunManager(GameWorld world)
        {
            if (world.ManagerOf(world.Player) == null && !world.Today.IsWeekend)
            {
                world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, world.ManagerSetup + (world.LaunchCost + world.ManagerRules.LeastSeed) * Fix.FromInt(3)));
                Do(world, new StartManager("Riley Funds"));
                long[] inside = { world.FindListing("peach"), world.FindListing("gold_fund"), world.FindListing("government_bond_fund") };
                Do(world, new LaunchEtf("Riley Calm", "RILEY", world.ManagerRules.UsualFee, MixWay.Own, inside, new long[] { 5_000, 2_000, 3_000 }, world.ManagerRules.LeastSeed));
                Do(world, new LaunchEtf("Riley Twenty", "RILTW", Fix.Ratio(1, 1000), MixWay.BySize, world.Companies.Companies.Where(company => world.Assets.MayHold(company.Listing)).Take(20).Select(company => (long)company.Listing), null, world.ManagerRules.LeastSeed));
            }

            // The last weekend of the year. The exchange does not close again before the game is saved, so the change is still to come.
            if (world.ManagerOf(world.Player) is AssetManager manager && world.Today == GameDate.Of(2028, 12, 30) && world.EtfsOf(manager) is { Count: 2 } etfs)
                Do(world, new ChangeEtf(etfs[0].Settings.Id, MixWay.Equal, etfs[0].Made!.Mix.Listings.ToList(), null));
        }

        /// <summary>A casino of their own with high limits, and a hand of poker waiting at another one, after a few rounds of everything.</summary>
        private static bool HasCasino(GameWorld world) =>
            world.Firms.Firms.Any(firm => firm.Owner == world.Player && firm.Kind.IsCasino && firm.Tables.Limits == TableLimits.High) && world.GuestOf(world.Player) is CasinoGuest { IsPlaying: true, Game: CasinoGame.Holdem } guest && guest.Firm == 0 && guest.Rounds > 3;

        private static void OpenCasino(GameWorld world)
        {
            FirmKind kind = world.Firms.Settings.Kinds.First(item => item.IsCasino);
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, kind.SiteCost * Fix.FromInt(4)));
            Do(world, new FoundFirm(kind.Id, "east", "Riley's Tables", kind.SiteCost * Fix.FromInt(3), 0, city: "new_yarrow"));
            if (world.Firms.Firms.LastOrDefault(firm => firm.Owner == world.Player && firm.Kind.IsCasino) is Firm own) Do(world, new SetTableLimits(own.Number, TableLimits.High));
        }

        private static void PlayAtCasino(GameWorld world)
        {
            CasinoPlace place = world.Settings.Casinos!.Places[0];
            Money bet = world.LowestBet(place);
            Do(world, new VisitCasino(place.Id));
            Do(world, new PullSlots(bet));
            Do(world, new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, bet), new RouletteBet(RouletteSpot.Number, 17, bet)));
            for (int i = 0; i < 20 && world.GuestOf(world.Player)?.IsPlaying != true; i++) Do(world, new DealBlackjack(bet));
            for (int i = 0; i < 20 && world.GuestOf(world.Player) is CasinoGuest guest && (!guest.IsPlaying || guest.Rounds < 4); i++) Do(world, guest.IsPlaying ? new PlayBlackjack(BlackjackMove.Stand) : (Command)new DealBlackjack(bet));
            while (world.GuestOf(world.Player) is { IsPlaying: true }) Do(world, new PlayBlackjack(BlackjackMove.Stand));
            for (int i = 0; i < 20 && world.GuestOf(world.Player)?.IsPlaying != true; i++) Do(world, new DealHoldem(bet));
        }

        /// <summary>A team whose stadium goes up, and an island that is still under water.</summary>
        private static bool HasGiants(GameWorld world) => world.Giants.Count == 2 && world.Giants.All(giant => giant.IsBuilding) && world.Stadiums.Count == 1;

        private static void BeginGiants(GameWorld world)
        {
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(28_000_000_000)));
            Do(world, new BeginGiant("team", "Riley's Team", "new_yarrow", 0, "football", 3, 7));
            if (world.Giants.Count > 0) Do(world, new BuildGiant(world.Giants[0].Number, 0));
            Do(world, new BeginGiant("island", "Riley Island", "new_yarrow", 1));
        }

        private static void BuyThings(GameWorld world)
        {
            ThingKind watch = world.Settings.Things!.Kinds.Find(kind => kind.Group == ThingGroup.Watch)!, jewel = world.Settings.Things.Kinds.Find(kind => kind.Present > 0 && kind.Group == ThingGroup.Jewel)!;
            Do(world, new BuyThing(watch.Id));
            Do(world, new BuyThing(jewel.Id));
            Thing? present = world.Things.FirstOrDefault(thing => thing.Kind == jewel.Id);
            if (present != null) Do(world, new GiveThing(present.Number));
        }

        /// <summary>A building with tenants in another country, and an office there.</summary>
        private static bool HasAbroad(GameWorld world) =>
            world.Estate.Holdings.Any(lot => lot.Owner == world.Player && lot.Let > 0 && world.Estate.Map.IsAbroad(world.Estate.CityOf(lot.Lot))) && world.OfficeIn(world.PlayerPerson, world.Estate.Map.Cities[world.Estate.Map.FindCity("munich")].State) != null;

        /// <summary>Loads from another country, to one, and for a business.</summary>
        private static bool HasTrade(GameWorld world) =>
            world.Trade!.Loads.Any(load => load.IsExport) && world.Trade.Loads.Any(load => !load.IsExport && load.Firm == 0) && world.Trade.Loads.Any(load => load.Firm != 0);

        private static void GoAbroad(GameWorld world)
        {
            MapSettings map = world.Estate.Map;
            Do(world, new OpenOffice("munich", -1));
            Do(world, new FoundFirm("bakery", "DEU", "Riley Brot", Money.FromUnits(900_000), 0));
            Do(world, new StaffOffice(map.StateOf(map.FindCity("munich")).Id, OfficeJob.DealMaker, 1));
            City city = map.Cities[map.FindCity("munich")];
            for (int town = city.First; town < city.First + MapSettings.PerCity; town++)
            {
                foreach (var lot in world.Estate.Lots.In(town))
                {
                    Holding holding = world.Estate.Of(lot);
                    if (holding.Owner != null || world.Estate.KindOf(holding)?.Use != 0 || !world.Estate.ListingOf(holding).ForSale) continue;
                    Do(world, new BuyLot(lot.Number, world.Estate.PriceNow(world.Estate.ListingOf(holding)), Money.Zero, 0, false));
                    if (world.Estate.Find(lot.Number)?.Owner != world.Player) continue;
                    Do(world, new SetLetting(lot.Number, true, Fix.Ratio(95, 100), Care.Full, true));
                    return;
                }
            }
        }

        /// <summary>A name that is up, a building that is promised and not paid, and people who remember things.</summary>
        private static bool HasGiving(GameWorld world) =>
            world.NamedGifts.Any(gift => gift.IsOpen && gift.Owed == Money.Zero) && world.NamedGifts.Any(gift => !gift.IsOpen && gift.Owed > Money.Zero && gift.Block >= 0) && world.FindName(world.Player) is GoodName name && name.Deeds.Count > 3;

        private static void GiveAway(GameWorld world)
        {
            string city = world.Estate.Map.Cities[world.PlayerPerson.City].Id;
            GiftKind books = world.Giving.Find("school")!.Gifts[0], shelter = world.Giving.Find("shelter")!.Gifts.First(gift => gift.IsBuilding);
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, world.PriceOf(books) + world.PartOf(world.PriceOf(shelter)) + Money.FromUnits(5_000)));
            Do(world, new GiveNamed("school", books.Id, city, "Riley", false));
            Do(world, new GiveNamed("shelter", shelter.Id, city, "Riley", true));
            Do(world, new GiveToCause("hospital", city, Money.FromUnits(5_000)));
        }

        private static LocalGameService Play(EraPack pack, ulong seed)
        {
            var game = new LocalGameService(seed, pack, new RunRules { Start = "graduate", PlayerName = "Riley", Mode = GameMode.WealthTarget, Target = Money.FromUnits(1_000_000_000), HoldDays = 20, Aging = true });
            GameWorld world = game.World;
            GameDate end = GameDate.Of(2029, 1, 1);
            while (world.Today < end)
            {
                game.Step();
                Act(world);
                if (world.Hour == 12 && world.Today.Day == 5) game.NoteNewestOrderAsync(TradeReason.TryingItOut, "Sample note").AsTask().Wait();
            }
            return game;
        }

        private static byte[] Pack(EraPack pack, LocalGameService game)
        {
            GameWorld world = game.World;
            game.AddPriceAlertAsync("peach", 9_990_000).AsTask().Wait();
            game.AddPriceAlertAsync("good:structural_steel", 10_000).AsTask().Wait();
            foreach (Holding mine in world.Estate.Holdings.Where(item => item.Owner == world.Player).Take(2)) game.PutSignAsync(mine.Lot, "Riley & Co.").AsTask().Wait();
            foreach (int lot in new[] { 12, 345 }) game.SaveLotAsync(lot, true).AsTask().Wait();
            WeeklyView week = game.GetWeeklyAsync().AsTask().Result;
            if (week.Offers.Count > 0) game.PickWeeklyAsync(week.Offers[0].Id).AsTask().Wait();
            var header = new SaveHeader
            {
                RunId = "sample", PlayerName = "Riley", Mode = world.Rules.Mode, EraId = pack.Id, EraName = pack.Name, Seed = world.Seed,
                GameDate = world.Today, NetWorth = world.NetWorthOf(world.PlayerPerson), PlayMilliseconds = 7_200_000,
            };
            header.Devices["phone"] = 1;
            return SaveFile.Create(header, world, game.Record, true).ToBytes();
        }

        /// <summary>The example pack, with one company that takes bids at the end of 2028 and one that comes later.</summary>
        private sealed class ExampleFile : IPackFiles
        {
            public string? Read(string name) => LaunchPack.Example.Replace("2027-06-01", "2029-01-05").Replace("2027-09-01", "2030-09-02");
        }

        private static bool HasEvent(GameWorld world) => world.WorldEvents.Any(item => !item.IsOver && item.HasStruck && item.Lines.Count > 1);

        private static bool HasFamily(GameWorld world)
        {
            Family family = world.FamilyOf(world.Player);
            return family.Partner?.Tie == FamilyTie.Married && family.Children().Count > 0 && family.IsExpecting && family.HasLivingTrust && family.Trusts.Any(trust => trust.PaysForChildren && world.TrustWorth(trust) > Money.Zero);
        }

        private static void StartFamily(GameWorld world)
        {
            Family family = world.FamilyOf(world.Player);
            if (family.Partner == null && family.Candidates.Count > 0) Do(world, new AskOut(family.Candidates[0].Number));
            if (family.Partner == null) return;
            Do(world, new SetFamilyHours(world.HoursNeeded(family)));
            Do(world, new GoOut("walk"));
            if (world.WhyNotMarry(family).Length == 0) Do(world, new Marry("town_hall"));
            if (!family.IsExpecting) Do(world, new PlanChild(family.Children().Count == 0, ""));
            if (family.Children().Count == 0 || world.Today < GameDate.Of(2028, 6, 10)) return;
            Do(world, new MakeLivingTrust());
            if (family.Trusts.Count > 0) return;
            Do(world, new OpenTrust("For later", "mix", Money.FromUnits(50_000)));
            if (family.Trusts.Count > 0) Do(world, new SetTrust(family.Trusts[0].Number, "mix", true));
        }

        // Touches every part of a life, so that the save has something in every field.
        private static void Act(GameWorld world)
        {
            if (world.Hour != 12) return;
            if (world.Today.Day % 7 == 0) StartFamily(world);
            if (world.Today.Year == 2028 && world.Today.Month == 12 && world.Things.Count == 0) BuyThings(world);
            if (world.Today >= GameDate.Of(2028, 3, 1) && world.Hour == 12 && !world.Today.IsWeekend) RunFund(world);
            if (world.Today >= GameDate.Of(2028, 6, 1) && world.Hour == 12) RunManager(world);
            if (world.Today == GameDate.Of(2028, 11, 1)) BeginGiants(world);
            if (world.Today.Day % 9 == 0 && world.OpenChoice is Choice open)
            {
                int ways = world.StoryOf(open).Options.Count;
                for (int option = 0; option < ways && open.IsOpen; option++) Do(world, new Decide(open.Number, option));
            }
            foreach (Rival rival in world.Rivals)
                if (world.Today.Day % 5 == 0 && rival.Open(world.Today) != null) Do(world, new AnswerRival(rival.Number, RivalAnswer.Tease));
            if (world.Today.Year == 2028 && world.Today.Month == 12 && world.Today.Day == 30) KeepGoods(world);
            if (world.Today == GameDate.Of(2028, 6, 6) || world.Today == GameDate.Of(2028, 12, 28)) MakeDeals(world);
            if (world.Today == GameDate.Of(2028, 11, 1))
            {
                LaunchPack more = LaunchPack.Read(new ExampleFile(), "example.csv", world.Goods.Settings, new List<PackProblem>())!;
                Do(world, new AddLaunches(more.Name, more.Entries));
            }
            if (world.Today.Year == 2028 && world.Launches.Count > 0 && world.Launches[0].Bids.Count == 0) Do(world, new BidForLaunch(world.Launches[0].Number, 5, world.Launches[0].High));
            if (world.Today == GameDate.Of(2028, 6, 8)) BuyLots(world);
            if (world.Today == GameDate.Of(2028, 6, 9)) GoAbroad(world);
            if (world.Today > GameDate.Of(2028, 6, 8)) MindLots(world);
            if (world.Today.Year == 2028 && world.Today.Month == 10 && !world.Today.IsWeekend) BuildGroup(world);
            if (world.Today.Year == 2028 && world.Today.Month == 12) RunTheBank(world);
            if (world.Today.Year == 2028 && world.Today.Month == 12) TradeContracts(world);
            if (world.Today == GameDate.Of(2028, 3, 12)) OpenCasino(world);
            if (world.Today == GameDate.Of(2028, 12, 31)) PlayAtCasino(world);
            if (world.Today.Year == 2028 && world.Today.Month == 12) KeepCoins(world);
            if (world.Today.Year == 2028 && world.Today.Month == 12) KeepOptions(world);
            if (world.Today == GameDate.Of(2028, 12, 8)) GiveAway(world);
            if (world.Today.Year == 2028 && world.Today.Month >= 7) RunBanks(world);
            if (world.Today.Day != 5) return;
            if (world.PlayerPerson.Job != "office_clerk" && world.PlayerPerson.Applications.Count == 0) Do(world, new ApplyForJob("office_clerk"));
            Do(world, new WorkShift("delivery"));
            Do(world, new PlanSideWork("delivery", 8));
            Do(world, new SetRetirementShare(Fix.Ratio(5, 100)));
            Do(world, new SetTaxSaving(true));
            Do(world, new OpenBrokerage(Money.FromUnits(1_000)));
            Do(world, new StartCourse("money_basics", 4));
            Do(world, new MoveBrokerageCash(Money.FromUnits(100), true));
            Do(world, new SetMargin(true));
            Do(world, new OpenCard("secured_card", Money.FromUnits(300)));
            Do(world, new TakeLoan("starter_loan", Money.FromUnits(500), 12));
            if (world.Today.Year == 2027 && world.Today.Month == 6)
                world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000)));
            RunFirm(world);
            Do(world, new PlaceOrder("gold_fund", TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder("peach_bond", TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 5), TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 6), TradeSide.Short, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 7), TradeSide.Buy, TradeType.Limit, 1, 10_000, true));
        }

        private static void TradeContracts(GameWorld world)
        {
            if (world.PlayerBroker == null) return;
            foreach ((string id, TradeSide side) in new[] { ("yen", TradeSide.Buy), ("turkish_lira", TradeSide.Short), ("crude_oil_future_2", TradeSide.Buy), ("base_rate_future_3", TradeSide.Short) })
            {
                if (world.Broker.SharesOf(world.PlayerBroker, world.FindListing(id)) == 0) Do(world, new PlaceOrder(id, side, TradeType.Market, 1, 0, false));
            }
        }

        private static bool HasCoins(GameWorld world)
        {
            WalletCoins? mine = Broker.WalletOf(world.PlayerBroker!, world.FindListing("vaporloom"));
            return mine != null && mine.Locked > 0 && mine.Units > mine.Locked && mine.Leaving > 0 && world.PlayerBroker!.Orders.Any(order => world.Exchange.Listings[order.Listing].NeverCloses) && world.Coins.Coins.Any(coin => coin.State == CoinState.Dead);
        }

        /// <summary>Coins at the broker and in a wallet, some locked up, some on their way out of both, and an order that waits.</summary>
        private static void KeepCoins(GameWorld world)
        {
            int day = world.Today.Day;
            if (day == 1)
            {
                Do(world, new PlaceOrder("vaporloom", TradeSide.Buy, TradeType.Market, 5_000, 0, false));
                Do(world, new PlaceOrder("bytenugget", TradeSide.Buy, TradeType.Market, 700, 0, false));
                Do(world, new MoveCoins("vaporloom", CoinMove.ToWallet, 4_000));
                Do(world, new MoveCoins("vaporloom", CoinMove.Lock, 3_000));
            }
            if (day == 29)
            {
                Do(world, new PlaceOrder("wobblegoose", TradeSide.Buy, TradeType.Limit, 100, 500, true));
                Do(world, new MoveCoins("vaporloom", CoinMove.Unlock, 500));
            }
        }

        private static bool HasOptions(GameWorld world)
        {
            BrokerAccount account = world.PlayerBroker!;
            return account.Options.Exists(item => item.Contracts > 0) && account.Options.Exists(item => item.Contracts < 0) && account.OptionOrders.Count > 0 && account.OptionHistory.Exists(item => item.Act == OptionAct.Expired || item.Act == OptionAct.Used);
        }

        /// <summary>Options that ended, some held, some sold, and an order for two at once that waits.</summary>
        private static void KeepOptions(GameWorld world)
        {
            const string id = "financials_fund";
            int day = world.Today.Day, listing = world.FindListing(id);
            if (day != 6 && day != 27) return;
            List<GameDate> days = world.OptionDays(listing);
            GameDate last = day == 6 ? days[0] : days[^3];
            List<long> strikes = world.OptionStrikes(listing, last);
            long price = world.Exchange.Listings[listing].Last, near = strikes.OrderBy(strike => System.Math.Abs(strike - price)).First(), above = strikes.OrderBy(strike => System.Math.Abs(strike - price * 11 / 10)).First();
            Do(world, new TradeOptions(id, 1, null, false).Add(true, near, last, 1));
            if (day == 6) return;
            Do(world, new TradeOptions(id, 1, null, false).Add(false, near, last, -1));
            Do(world, new TradeOptions(id, 2, Money.FromUnits(1), true).Add(true, near, last, 1).Add(true, above, last, -1));
        }

        private static bool HasStory(GameWorld world) => world.Companies.Companies.Any(c => c.Story is { IsOver: false } story && story.Lines.Count > 1);

        private static bool HasContracts(GameWorld world) => world.PlayerBroker!.Contracts.Count >= 3 && world.PlayerBroker.Contracts.Exists(item => item.Interest != Money.Zero);

        private static Firm? FirmOf(GameWorld world)
        {
            foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player && firm.IsHeldDirectly && !firm.Kind.Builds && !firm.IsAbroad) return firm;
            return null;
        }

        private static bool HasGroup(GameWorld world)
        {
            List<Firm> mine = world.Firms.OwnersFirms(world.Player);
            return mine.Exists(world.Firms.HasShares) && mine.Exists(firm => firm.Parent != 0) && mine.Exists(firm => firm.Trust >= 0);
        }

        /// <summary>A business that owns shares and another business, and one that belongs to the children's trust.</summary>
        private static void BuildGroup(GameWorld world)
        {
            if (!(FirmOf(world) is Firm mine)) return;
            Firm? Cheapest() => world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.LastYear(q => q.Profit) > Money.Zero && firm.TalksFrom <= world.Today).OrderBy(firm => firm.Asking).FirstOrDefault();
            List<Firm> owned = world.Firms.OwnersFirms(world.Player);
            if (!world.Firms.HasShares(mine))
            {
                Do(world, new MoveFirmMoney(mine.Number, Money.FromUnits(3_000_000), true));
                Do(world, new PlaceOrder("gold_fund", TradeSide.Buy, TradeType.Market, 100, 0, false, mine.Number));
                Do(world, new PlaceOrder(Company(world, 5), TradeSide.Buy, TradeType.Market, 50, 0, false, mine.Number));
            }
            if (!owned.Exists(firm => firm.Parent != 0) && Cheapest() is Firm child) Do(world, new BuyFirm(child.Number, child.Asking, mine.Number));
            List<Trust> trusts = world.FamilyOf(world.Player).Trusts;
            if (trusts.Count == 0 || owned.Exists(firm => firm.Trust >= 0) || !(Cheapest() is Firm gift)) return;
            Do(world, new BuyFirm(gift.Number, gift.Asking));
            Do(world, new MoveFirm(gift.Number, -trusts[0].Number));
        }

        private static void RunFirm(GameWorld world)
        {
            Firm? mine = FirmOf(world);
            if (mine == null)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (!firm.IsForSale || firm.IsAbroad || firm.Sites > 3 || firm.LastYear(q => q.OperatingProfit) < firm.Asking * Fix.Ratio(1, 5) || firm.Asking > world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(8, 10)) continue;
                    Do(world, new BuyFirm(firm.Number, firm.Asking));
                    return;
                }
                return;
            }
            if (mine.Contracts.Count == 0 && mine.Kind.Inputs.Count > 0) Do(world, new SignContract(mine.Number, world.Goods.Settings.Goods[mine.Kind.Inputs[0].Good].Id, 24, Fix.Ratio(1, 2)));
            if (mine.Debt == Money.Zero) Do(world, new BorrowForFirm(mine.Number, Money.FromUnits(10_000), true));
            if (mine.Control != PlanControl.Asks) Do(world, new SetFirmControl(mine.Number, PlanControl.Asks));
        }

        /// <summary>Takes over one small company in the summer, and has an offer for another open at the end.</summary>
        private static void MakeDeals(GameWorld world)
        {
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(4_000_000_000)));
            Do(world, new MoveBrokerageCash(Money.FromUnits(3_900_000_000), true));
            foreach (Company company in world.Companies.Companies)
            {
                if (company.State != CompanyState.Listed || !world.Companies.IsSmall(company) || company.Boss >= 0) continue;
                Do(world, new MakeOffer(company.Settings.Id, System.Math.Max(world.BoardPrice(company), world.Exchange.Listings[company.Listing].Last), Fix.Ratio(80, 100)));
                if (world.OfferFor(company.Listing) != null) return;
            }
        }

        /// <summary>Something in store, something on the way, and materials on the way for the business.</summary>
        private static void KeepGoods(GameWorld world)
        {
            Do(world, new BuyGoods("copper_wire", "south", 2_000));
            Do(world, new SendGoods("copper_wire", "south", "west", "sea", 1_000));
            Do(world, new SendAbroad("copper_wire", "south", "FRA", "ship", 500));
            Do(world, new BuyAbroad("coffee", "east", "BRA", "ship", 1_000));
            if (!(FirmOf(world) is Firm mine)) return;
            Do(world, new MoveFirmMoney(mine.Number, Money.FromUnits(5_000), true));
            foreach (GoodShare input in mine.Kind.Inputs)
            {
                for (int region = 0; region < world.Goods.Settings.Regions.Count; region++)
                    Do(world, new OrderMaterials(mine.Number, world.Goods.Settings.Goods[input.Good].Id, world.Goods.Settings.Regions[region].Id, "sea", 5));
                Do(world, new OrderMaterials(mine.Number, world.Goods.Settings.Goods[input.Good].Id, "CAN", "truck", 3));
                Do(world, new OrderMaterials(mine.Number, world.Goods.Settings.Goods[input.Good].Id, "DEU", "ship", 3));
            }
        }

        private static bool HasEveryKindOfLot(GameWorld world)
        {
            List<Holding> mine = world.Estate.Holdings.Where(lot => lot.Owner == world.Player).ToList();
            return mine.Exists(lot => lot.IsHome) && mine.Exists(lot => !lot.Paint.IsOriginal) && mine.Exists(lot => lot.Loan != 0 && lot.Let > 0) && mine.Exists(lot => lot.Tenant >= 0) && mine.Exists(lot => lot.UsedBy == Estate.ForStorage)
                && mine.Exists(lot => world.JobOn(lot.Lot) is { State: JobState.Building, Work: JobWork.New })
                && mine.Exists(lot => world.JobOn(lot.Lot) is { State: JobState.Building, Work: JobWork.Floors }) && mine.Exists(lot => lot.Extras != 0) && mine.Exists(lot => world.JobsOn(lot.Lot).Count > 1 && world.JobsOn(lot.Lot).Exists(job => job.Pace != JobPace.Usual)) && mine.Exists(lot => lot.Renovating && world.JobOn(lot.Lot)?.Work == JobWork.Renovation) && mine.Exists(lot => world.Estate.AuctionOf(lot.Lot) != null)
                && world.Firms.Firms.Any(firm => firm.Owner == world.Player && firm.Kind.Builds);
        }

        /// <summary>A home, a house to let with a mortgage, a warehouse for goods, land to build on, something for sale, and a building business.</summary>
        private static void BuyLots(GameWorld world)
        {
            Holding? Buy(System.Func<Holding, bool> wanted, bool borrow, bool live)
            {
                for (int town = 0; town < world.Estate.Map.Neighborhoods.Count; town++)
                {
                    foreach (var lot in world.Estate.Lots.In(town))
                    {
                        Holding holding = world.Estate.Of(lot);
                        var listing = world.Estate.ListingOf(holding);
                        if (!listing.ForSale || holding.Owner != null || !wanted(holding) || world.Estate.LeasebackOf(lot.Number) != null || world.JobOn(lot.Number) != null) continue;
                        Money price = world.Estate.PriceNow(listing);
                        Do(world, new BuyLot(lot.Number, price, borrow ? price * Fix.Ratio(2, 10) : Money.Zero, 30, live));
                        if (world.Estate.Find(lot.Number)?.Owner == world.Player) return world.Estate.Find(lot.Number);
                    }
                }
                return null;
            }
            bool Is(Holding lot, string id) => world.Estate.KindOf(lot)?.Id == id;
            if (Buy(lot => Is(lot, "house"), false, true) is Holding house) Do(world, new UpgradeLot(house.Lot, JobWork.Addition, world.Estate.Map.Extras.FindIndex(extra => extra.Id == "pool")));
            if (Buy(lot => Is(lot, "townhouse"), true, false) is Holding let)
            {
                Do(world, new SetLetting(let.Lot, true, Fix.Ratio(95, 100), Care.Basic, true));
                Do(world, new PaintLot(let.Lot, new HomePaint(3, 4, 5)));
            }
            if (Buy(lot => Is(lot, "warehouse"), false, false) is Holding hall) Do(world, new UseLot(hall.Lot, Estate.ForStorage));
            if (Buy(lot => Is(lot, "shop"), false, false) is Holding shop) Do(world, new SellLot(shop.Lot, world.Estate.ValueOf(shop) * Fix.Ratio(3, 2)));
            if (Buy(lot => Is(lot, "shop") && lot.Let == 0 && lot.Tenant < 0, false, false) is Holding taller) Do(world, new SetLetting(taller.Lot, false, Fix.One, Care.Basic, true));
            Buy(lot => lot.Building < 0, false, false);
            if (Buy(lot => world.Estate.IsRange(world.Estate.GroundOf(lot)) && world.Estate.RoomFor(world.Estate.GroundOf(lot)) >= Fix.FromInt(12), false, false) is Holding ranch)
            {
                Do(world, new BuyAnimals(ranch.Lot, "cattle", 10));
                Do(world, new SetHerd(ranch.Lot, "cattle", true));
            }
            Do(world, new FoundFirm(world.Firms.Settings.Kinds.First(kind => kind.Builds).Id, "north", "Riley Homes", Money.FromUnits(3_000_000), 0));
        }

        private static void MindLots(GameWorld world)
        {
            foreach (Holding lot in world.Estate.Holdings.ToList())
            {
                if (lot.Owner == world.Player && world.JobOn(lot.Lot) != null) MindJobs(world, lot);
            }
            if (world.Today == GameDate.Of(2028, 11, 22)) StartBuilding(world);
            if (!world.Estate.Holdings.Any(lot => lot.Owner == world.Player && lot.Tenant >= 0) && world.Estate.Leasebacks.Count > 0)
                Do(world, new BuyLot(world.Estate.Leasebacks[0].Lot, world.Estate.Leasebacks[0].Price, Money.Zero, 0, false));
            Holding? rented = world.Estate.Holdings.FirstOrDefault(lot => lot.Owner == world.Player && lot.Loan != 0 && lot.Let > 0);
            if (world.Today == GameDate.Of(2028, 12, 14) && rented != null) Do(world, new UpgradeLot(rented.Lot, JobWork.Renovation, Estate.FinishOf(rented) + 1));
            Holding? sold = world.Estate.Holdings.FirstOrDefault(lot => lot.Owner == world.Player && lot.Asking > Money.Zero);
            if (world.Today == GameDate.Of(2028, 12, 20) && sold != null) Do(world, new CloseSale(sold.Lot, QuickSale.Auction));
        }

        private static void MindJobs(GameWorld world, Holding lot)
        {
            List<Job> jobs = world.JobsOn(lot.Lot);
            foreach (Job job in jobs)
            {
                if (job.State == JobState.Choosing && job.Bids.Count > 0) Do(world, new ChooseBuilder(lot.Lot, 0, job.Number));
            }
            if (jobs.Count > 1 && jobs[0].State == JobState.Building && jobs[0].Pace == JobPace.Usual) Do(world, new RushJob(lot.Lot, jobs[0].Number, JobPace.Overtime));
        }

        /// <summary>Late in the last year, so that everything is still being built on the day of the save.</summary>
        private static void StartBuilding(GameWorld world)
        {
            int Extra(string id) => world.Estate.Map.Extras.FindIndex(extra => extra.Id == id);
            List<Holding> mine = world.Estate.Holdings.Where(lot => lot.Owner == world.Player && world.JobOn(lot.Lot) == null).ToList();
            if (mine.Find(lot => lot.IsHome) is Holding home)
            {
                Do(world, new UpgradeLot(home.Lot, JobWork.Addition, Extra("side_wing")));
                Do(world, new UpgradeLot(home.Lot, JobWork.Addition, Extra("guest_house")));
            }
            foreach (Holding shop in mine.Where(lot => world.Estate.KindOf(lot)?.Id == "shop" && lot.Tenant < 0 && lot.Asking == Money.Zero)) Do(world, new UpgradeLot(shop.Lot, JobWork.Floors, 1));
            if (!(mine.Find(lot => lot.Building < 0) is Holding land)) return;
            var ground = world.Estate.GroundOf(land);
            for (int kind = 0; kind < world.Estate.Map.Buildings.Count && world.JobOn(land.Lot) == null; kind++)
            {
                if (world.Estate.MayBuild(ground, kind)) Do(world, new OrderBuilding(land.Lot, kind));
            }
        }

        /// <summary>A rescue that is over, a bankruptcy that is not, a business that owes the Central Bank, and a few marks of the owner.</summary>
        private static void RunTheBank(GameWorld world)
        {
            void Owner(Command command) =>
                world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, command));
            int day = world.Today.Day;
            if (day == 2)
            {
                foreach (Company company in world.Companies.Companies.ToList())
                {
                    if (world.Reserve.Cases.Any(item => item.Kind == CaseKind.Rescue)) break;
                    if (company.Boss != world.Player.Value) Owner(new DecideCompany(company.Settings.Id, CompanyStep.Rescue));
                }
            }
            if (day == 22) Owner(new DecideCompany(world.Companies.Companies.First(company => company.State == CompanyState.Listed && !company.InCourt && company.Boss < 0 && company.Rating >= CreditRating.BBB).Settings.Id, CompanyStep.Reorganize));
            if (day == 23)
            {
                foreach (Firm firm in world.Firms.Firms.Where(firm => firm.Owner == world.Player).ToList())
                    Owner(new LendByHand(BorrowerKind.Firm, firm.Number, Money.Min(Money.FromUnits(20_000), world.Firms.EmergencyOffer(firm).Most), Fix.Ratio(12, 100)));
            }
            if (day == 24) Owner(new CorrectScore(world.Player, 15));
            if (day == 12) Owner(new StartEvent("cyberattack", "", true));
            if (day == 26) Owner(new StopMakers(world.Goods.Goods[3].Settings.Id, "south", Fix.Ratio(1, 2), 60));
        }

        private static bool HasBankWork(GameWorld world) =>
            world.Reserve.OwnerActed && world.Reserve.Stakes.Count > 0 && world.Companies.Companies.Any(company => company.InCourt) && world.Reserve.Loans.Any(loan => loan.Kind == BorrowerKind.Firm);

        /// <summary>Buys a bank in the summer, borrows from it, waits for a charter, and sees another one fail.</summary>
        private static void RunBanks(GameWorld world)
        {
            void Give(Money amount) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, amount));
            void Owner(Command command) => world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, command));
            Bank? mine = world.Banks.Banks.FirstOrDefault(bank => bank.Owner == world.Player);
            if (mine == null && world.Banks.Applications.Count == 0 && world.Today.Month < 10)
            {
                Bank? small = world.Banks.Banks.Where(bank => world.Banks.WantedFor(bank) > Money.Zero && bank.TalksFrom <= world.Today).OrderBy(bank => world.Banks.WantedFor(bank)).FirstOrDefault();
                if (small == null) return;
                Give(world.Banks.WantedFor(small) * Fix.FromInt(2));
                Do(world, new ApplyToBuyBank(small.Number, world.Banks.WantedFor(small)));
            }
            if (mine == null) return;
            if (mine.ManagerLevel != 3) Do(world, new SetBankBoss(mine.Number, 3));
            if (mine.Style != BankStyle.Aggressive) Do(world, new SetBankStyle(mine.Number, BankStyle.Aggressive));
            if (mine.OwnerLoans == Money.Zero && world.Today.Month >= 11) Do(world, new BorrowFromBank(mine.Number, world.Banks.MostToOwner(mine) * Fix.Ratio(1, 4), 60));
            if (world.Today == GameDate.Of(2028, 12, 15))
            {
                BankSize size = world.Banks.Settings.Sizes[0];
                Give((world.Banks.CapitalFor(size, 8) + world.Banks.SetupFor(size) + world.Banks.FeeFor(size)) * Fix.FromInt(2));
                Do(world, new ApplyForBank(size.Id, world.Banks.Settings.RegionIds[0], "Riley Bank", world.Banks.CapitalFor(size, 8)));
            }
            if (world.Today == GameDate.Of(2028, 12, 27)) Owner(new DecideBank(world.Banks.Banks.Last(bank => bank.Owner == null && !bank.IsListed).Number, BankStep.Close));
        }

        private static bool HasBanks(GameWorld world) => world.Banks.OwnerLoans.Count > 0 && world.Banks.Failures.Count > 0 && world.Banks.Applications.Any(item => item.Person == world.Player) && world.Banks.Banks.Any(bank => bank.Owner == world.Player && bank.Reports.Count > 4 && bank.Style == BankStyle.Aggressive);

        private static string Company(GameWorld world, int index) => world.Companies.At(index)!.Settings.Id;

        private static void Do(GameWorld world, Command command) =>
            world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
    }
}
