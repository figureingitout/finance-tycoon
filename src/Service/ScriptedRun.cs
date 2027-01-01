using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// Plays a game with a fixed script of player and Central Bank actions, some of them deliberately refused.
    /// Replay tests, the command-line tool and the phone's self-test all use it.
    /// </summary>
    public static class ScriptedRun
    {
        public static GameWorld Play(ulong seed, WorldSettings settings, int years, DriftLog? drift = null, RunRules? rules = null)
        {
            var world = new GameWorld(seed, settings, rules);
            Rng choices = Rng.ForStream(seed, "script");
            long end = (GameDate.Of(world.Today.Year + years, world.Today.Month, 1).DayNumber - world.Today.DayNumber) * GameClock.TicksPerDay;
            long playerNumber = 0, bankNumber = 0;
            while (world.CurrentTick < end)
            {
                world.Tick();
                drift?.Observe(world);
                if (choices.NextBelow(60) != 0) continue;
                switch (choices.NextBelow(30))
                {
                    case 0:
                        world.Submit(world.Player, ++playerNumber, new TransferMoney(world.PlayerCash, world.MoneyIssuer, Money.FromCents(choices.NextBelow(5_000))));
                        break;
                    case 1:
                        world.Submit(world.CentralBank, ++bankNumber, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromCents(1 + choices.NextBelow(4_000_000))));
                        break;
                    case 2:
                        world.Submit(world.CentralBank, ++bankNumber, new SetBaseRate(Fix.BasisPoints(25 * choices.NextBelow(40))));
                        break;
                    case 3:
                        world.Submit(world.CentralBank, ++bankNumber, new SetRatePolicy(true));
                        break;
                    case 4:
                        world.Submit(world.CentralBank, ++bankNumber, new TriggerMacroShock(
                            choices.NextBelow(2) == 0 ? MacroShockKind.Demand : MacroShockKind.Supply, Fix.BasisPoints(choices.NextBelow(801) - 400)));
                        break;
                    case 5:
                        world.Submit(world.Player, ++playerNumber, new SetBaseRate(Fix.Zero));
                        break;
                    case 6:
                        world.Submit(world.CentralBank, ++bankNumber, new SetTaxRate((TaxRateKind)(1 + choices.NextBelow(10)), (int)choices.NextBelow(3), Fix.BasisPoints(choices.NextBelow(4_000))));
                        break;
                    case 7:
                    case 8:
                    case 9:
                    case 10:
                    case 11:
                    case 12:
                        if (world.HasMarket) world.Submit(world.Player, ++playerNumber, MarketAction(world, choices));
                        break;
                    case 13:
                    case 14:
                    case 15:
                        if (world.HasFirms) world.Submit(world.Player, ++playerNumber, FirmAction(world, choices));
                        break;
                    case 16:
                    case 17:
                    case 18:
                        if (world.HasGoods) world.Submit(world.Player, ++playerNumber, StorageAction(world, choices));
                        break;
                    case 19:
                    case 20:
                        if (world.HasMarket && world.HasFirms) world.Submit(world.Player, ++playerNumber, DealAction(world, choices));
                        break;
                    case 21:
                    case 22:
                        if (!world.HasBanks) break;
                        Bank? mine = OwnBank(world), cheapest = mine == null && world.Banks.Applications.Count == 0 ? CheapestBank(world) : null;
                        if (cheapest != null) world.Submit(world.CentralBank, ++bankNumber, new TransferMoney(world.MoneyIssuer, world.PlayerCash, world.Banks.WantedFor(cheapest) * Fix.Ratio(3, 2)));
                        world.Submit(world.Player, ++playerNumber, mine != null ? BankAction(world, mine, choices) : cheapest != null ? new ApplyToBuyBank(cheapest.Number, world.Banks.WantedFor(cheapest)) : (Command)new WithdrawBankApplication());
                        break;
                    case 24:
                        if (world.HasInvestors) world.Submit(world.Player, ++playerNumber, FundAction(world, choices));
                        break;
                    case 23:
                        if (world.HasThings) world.Submit(world.Player, ++playerNumber, world.HasGiants && choices.NextBelow(3) == 0 ? GiantAction(world, choices) : ThingAction(world, choices));
                        break;
                    case 25:
                        if (!world.HasCasinos) break;
                        for (int i = 0; i < 12; i++) world.Submit(world.Player, ++playerNumber, CasinoAction(world, choices));
                        break;
                    case 26:
                        if (world.HasGiving) world.Submit(world.Player, ++playerNumber, GivingAction(world, choices));
                        break;
                    default:
                        world.Submit(world.Player, ++playerNumber, LifeAction(settings.Life, choices));
                        break;
                }
                world.TakeEvents();
            }
            return world;
        }

        /// <summary>Any everyday action, chosen without checking whether it makes sense.</summary>
        private static Command LifeAction(LifeSettings life, Rng choices)
        {
            switch (choices.NextBelow(21))
            {
                case 0:
                case 1:
                case 2: return new ApplyForJob(Pick(life.Jobs, choices).Id);
                case 3: return choices.NextBelow(8) == 0 ? (Command)new QuitJob() : new ApplyForJob("no_such_job");
                case 4:
                case 5: return new WorkShift(Pick(life.SideWork, choices).Id);
                case 6: return new PlanSideWork(Pick(life.SideWork, choices).Id, (int)choices.NextBelow(35));
                case 7: return new StartCourse(Pick(life.Courses, choices).Id, (int)choices.NextBelow(25));
                case 8: return new SetStudyHours((int)choices.NextBelow(30));
                case 9: return choices.NextBelow(8) == 0 ? (Command)new DropCourse() : new PayTaxes();
                case 10:
                    LivingKind kind = Pick(life.Living, choices);
                    return new ChooseLiving(kind.Id, Pick(kind.Options, choices).Id);
                case 11: return new SetRetirementShare(Fix.Ratio(choices.NextBelow(60), 100));
                case 12: return new WithdrawRetirement(Money.FromCents(choices.NextBelow(500_000)));
                case 13: return new SetAccountant(choices.NextBelow(2) == 0);
                case 14: return new SetTaxSaving(choices.NextBelow(2) == 0);
                case 15: return new TakeLoan(Pick(life.Credit.Loans, choices).Id, Money.FromUnits(300 + choices.NextBelow(3_000)), 12);
                case 16: return new OpenCard(Pick(life.Credit.Cards, choices).Id, Money.FromUnits(choices.NextBelow(1_000)));
                case 17: return new SetCard((int)choices.NextBelow(8), (CardUse)choices.NextBelow(4), choices.NextBelow(2) == 0);
                case 18: return new TakeCardCash((int)choices.NextBelow(8), Money.FromUnits(choices.NextBelow(600)));
                case 19: return choices.NextBelow(3) == 0 ? (Command)new FileBankruptcy() : new CloseCard((int)choices.NextBelow(8));
                default: return choices.NextBelow(2) == 0 ? (Command)new PayDebt((int)choices.NextBelow(8), Money.FromCents(choices.NextBelow(100_000)))
                    : new OpenBrokerage(Money.FromCents(choices.NextBelow(500_000)));
            }
        }

        private static Command FundAction(GameWorld world, Rng choices)
        {
            switch (choices.NextBelow(8))
            {
                case 0: return new StartFund("Silver Lantern", Money.FromUnits(250_000 + choices.NextBelow(5_000_000)));
                case 1: return new MoveFundMoney(Money.FromUnits(choices.NextBelow(400_000)), true);
                case 2: return new MoveFundMoney(Money.FromUnits(choices.NextBelow(400_000)), false);
                case 3: return new SetFundClients(choices.NextBelow(4) != 0);
                case 4: return choices.NextBelow(10) == 0 ? new CloseFund() : (Command)new SetFundClients(true);
                default:
                    int listing = (int)choices.NextBelow(8);
                    return new PlaceOrder(world.IdOf(listing), (TradeSide)(1 + choices.NextBelow(4)), TradeType.Market, 1 + choices.NextBelow(400), 0, false, GameWorld.FundNumber);
            }
        }

        private static Command GivingAction(GameWorld world, Rng choices)
        {
            CauseKind cause = Pick(world.Giving.Causes, choices);
            string city = Pick(world.Settings.Map!.Cities, choices).Id;
            switch (choices.NextBelow(5))
            {
                case 0: return new GiveToCause(cause.Id, city, Money.FromUnits(choices.NextBelow(5_000)));
                case 1: return new PayPledge((int)choices.NextBelow(6));
                default: return new GiveNamed(cause.Id, Pick(cause.Gifts, choices).Id, city, Pick(world.NamesFor(world.PlayerPerson), choices), choices.NextBelow(2) == 0);
            }
        }

        private static Command ThingAction(GameWorld world, Rng choices)
        {
            int number = world.Things.Count == 0 ? 0 : world.Things[(int)choices.NextBelow(world.Things.Count)].Number;
            switch (choices.NextBelow(6))
            {
                case 0: return new SellThing(number);
                case 1: return new RestOnBoard(number);
                case 2: return new ThrowParty(number);
                case 3: return new GiveThing(number);
                default: return new BuyThing(Pick(world.Settings.Things!.Kinds, choices).Id);
            }
        }

        private static Command GiantAction(GameWorld world, Rng choices)
        {
            int number = world.Giants.Count == 0 ? 0 : world.Giants[(int)choices.NextBelow(world.Giants.Count)].Number, pick = (int)choices.NextBelow(4);
            switch (choices.NextBelow(9))
            {
                case 0: return new BuildGiant(number, pick);
                case 1: return new PauseGiant(number, pick < 2);
                case 2: return new AnswerGiant(number, pick);
                case 3: return new RunTeam(number, pick, pick);
                case 4: return new RenameGiant(number, pick < 1 ? "" : "Name " + pick);
                case 5: return new VisitGiant(number, pick < 2);
                case 6: return new SellGiant(number);
                default: return new BeginGiant(Pick(world.Settings.Giants!.Kinds, choices).Id, "Far Corner", Pick(world.Estate.Map.Cities, choices).Id, pick, Pick(world.Settings.Giants.League.Sports, choices).Id, pick, pick + 1);
            }
        }

        /// <summary>An evening at a casino, chosen without looking at the cards.</summary>
        private static Command CasinoAction(GameWorld world, Rng choices)
        {
            CasinoGuest? guest = world.GuestOf(world.Player);
            if (guest == null || !guest.IsThere)
            {
                Firm? own = null;
                if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player && firm.Kind.IsCasino) own = firm;
                if (own != null && choices.NextBelow(4) == 0) return new SetTableLimits(own.Number, (TableLimits)choices.NextBelow(5));
                return own != null && choices.NextBelow(2) == 0 ? new VisitCasino("", own.Number) : new VisitCasino(Pick(world.Settings.Casinos!.Places, choices).Id);
            }
            if (guest.Poker is PokerTable poker && guest.IsPlaying)
            {
                // Mostly what does the least, and a raise now and then.
                long least = poker.RaiseOf(0).Least;
                switch (choices.NextBelow(6))
                {
                    case 0: return new PlayHoldem(PokerMove.Fold);
                    case 1: return new PlayHoldem(PokerMove.Raise, Money.FromUnits(least));
                    default: return new PlayHoldem(PokerMove.Call);
                }
            }
            if (guest.IsPlaying) return new PlayBlackjack((BlackjackMove)(1 + choices.NextBelow(4)));
            Money stake = world.BetsFor(guest).Lowest;
            switch (choices.NextBelow(10))
            {
                case 0: return new LeaveCasino();
                case 8:
                case 9: return new DealHoldem(stake);
                case 1:
                case 2: return new SpinRoulette(new RouletteBet((RouletteSpot)(2 + choices.NextBelow(6)), 0, stake), new RouletteBet(RouletteSpot.Number, (int)choices.NextBelow(38), stake));
                case 3:
                case 4: return new PullSlots(stake);
                default: return new DealBlackjack(stake);
            }
        }

        private static Command MarketAction(GameWorld world, Rng choices)
        {
            switch (choices.NextBelow(15))
            {
                case 12:
                case 13:
                case 14: return OptionAction(world, choices);
                case 0: return new SetMargin(choices.NextBelow(4) != 0);
                case 1: return new CancelOrder(choices.NextBelow(100));
                case 2: return new MoveBrokerageCash(Money.FromCents(choices.NextBelow(300_000)), false);
                case 3:
                case 4: return new MoveBrokerageCash(Money.FromCents(choices.NextBelow(1_000_000)), true);
                case 5 when world.HasContracts: return new RollFuture(choices.NextBelow(2) == 0 ? "copper_ore_future_1" : "base_rate_future_2", (RollChoice)choices.NextBelow(3));
                default:
                    // Few companies, so that positions are closed as well as opened.
                    int listing = (int)choices.NextBelow(11);
                    if (listing >= 8 && world.HasContracts) listing = world.Contracts.Find(listing == 8 ? "yen" : listing == 9 ? "copper_ore_future_1" : "base_rate_future_2");
                    else if (listing >= 5 && listing < 8 && world.HasAssets) listing = world.Assets.Find(listing == 5 ? "growth_20_triple" : listing == 6 ? "big_30_fund" : "government_2_a");
                    long price = world.Exchange.Listings[listing].Last, grain = world.Exchange.StepOf(listing);
                    price = Exchange.RoundTo(grain, price / 100 * (90 + choices.NextBelow(21)));
                    var side = (TradeSide)(1 + choices.NextBelow(4));
                    var type = (TradeType)(1 + choices.NextBelow(4));
                    long lower = Exchange.RoundTo(grain, price * 9 / 10), higher = Exchange.RoundTo(grain, price * 11 / 10), count = 1 + choices.NextBelow(40);
                    bool exits = type == TradeType.Exit || choices.NextBelow(4) == 0, rises = side == TradeSide.Buy || side == TradeSide.Sell;
                    return new PlaceOrder(world.IdOf(listing), side, type, count, price, choices.NextBelow(2) == 0, 0, !exits ? 0 : rises ? lower : higher, !exits ? 0 : rises ? higher : lower);
            }
        }

        /// <summary>Opens options on a share or a fund, or does something with the ones there are.</summary>
        private static Command OptionAction(GameWorld world, Rng choices)
        {
            BrokerAccount? account = world.PlayerBroker;
            if (account != null && account.OptionOrders.Count > 0 && choices.NextBelow(6) == 0) return new CancelOptionOrder(account.OptionOrders[0].Number);
            if (account != null && account.Options.Count > 0 && choices.NextBelow(3) == 0)
            {
                OptionPosition held = Pick(account.Options, choices);
                OptionSeries series = held.Series;
                string id = world.IdOf(series.Listing);
                return held.Contracts > 0 && choices.NextBelow(3) == 0 ? (Command)new UseOptions(id, series.Call, series.Strike, series.LastDay, 1)
                    : new TradeOptions(id, 1, null, false).Add(series.Call, series.Strike, series.LastDay, held.Contracts > 0 ? -1 : 1);
            }
            int listing = choices.NextBelow(3) == 0 && world.HasAssets ? world.Assets.Find("big_30_fund") : (int)choices.NextBelow(5);
            GameDate last = Pick(world.OptionDays(listing), choices);
            List<long> strikes = world.OptionStrikes(listing, last);
            Money? limit = choices.NextBelow(3) == 0 ? Money.FromUnits(choices.NextBelow(600) - 200) : (Money?)null;
            var order = new TradeOptions(world.IdOf(listing), 1 + choices.NextBelow(3), limit, choices.NextBelow(2) == 0);
            for (long parts = 1 + choices.NextBelow(3) / 2; parts > 0; parts--) order.Add(choices.NextBelow(2) == 0, Pick(strikes, choices), last, choices.NextBelow(3) == 0 ? -1 : 1);
            return order;
        }

        /// <summary>Buys the cheapest business when there is none, and then does something with it.</summary>
        private static Command FirmAction(GameWorld world, Rng choices)
        {
            Firm? mine = null, other = null, cheapest = null;
            foreach (Firm firm in world.Firms.Firms)
            {
                if (firm.Owner == world.Player)
                {
                    other = mine;
                    mine = firm;
                }
                else if (firm.Owner == null && firm.IsForSale && (cheapest == null || firm.Asking < cheapest.Asking)) cheapest = firm;
            }
            if (mine == null) return new BuyFirm(cheapest == null ? 0 : cheapest.Number, cheapest == null ? Money.Zero : cheapest.Asking * Fix.Ratio(85 + choices.NextBelow(16), 100));
            int number = mine.Number;
            string good = mine.Kind.Inputs.Count == 0 ? "grain" : world.Goods.Settings.Goods[mine.Kind.Inputs[(int)choices.NextBelow(mine.Kind.Inputs.Count)].Good].Id;
            if (mine.HasIdea && choices.NextBelow(4) == 0) return new AnswerFirmIdea(number, choices.NextBelow(3) > 0);
            switch (choices.NextBelow(25))
            {
                case 0:
                case 1:
                case 2:
                    FirmPlan plan = mine.NextPlan;
                    plan.Price = Fix.Ratio(85 + choices.NextBelow(31), 100);
                    plan.Pay = Fix.Ratio(85 + choices.NextBelow(31), 100);
                    plan.Marketing = Fix.Ratio(choices.NextBelow(6), 100);
                    plan.StockDays = 10 + (int)choices.NextBelow(60);
                    return new SetFirmPlan(number, plan, choices.NextBelow(2) == 0);
                case 3: return new SetFirmBoss(number, (int)choices.NextBelow(4), (int)choices.NextBelow(40));
                case 4:
                case 5: return new MoveFirmMoney(number, Money.FromUnits(choices.NextBelow(8_000)), true);
                case 6: return new MoveFirmMoney(number, Money.FromUnits(choices.NextBelow(4_000)), false);
                case 7: return new BorrowForFirm(number, Money.FromUnits(choices.NextBelow(10_000)), choices.NextBelow(2) == 0);
                case 8: return new RepayFirmLoan(number, Money.FromUnits(choices.NextBelow(5_000)));
                case 9: return new SignContract(number, good, choices.NextBelow(2) == 0 ? 6 : 12, Fix.Ratio(1 + choices.NextBelow(10), 10));
                case 10: return new StockUp(number, good, 1 + (int)choices.NextBelow(60));
                case 11: return choices.NextBelow(3) == 0 ? (Command)new CloseFirmSite(number) : new OpenFirmSites(number, 1);
                case 12: return new OfferFirm(number, choices.NextBelow(2) == 0 ? Money.Zero : world.Firms.ValueOf(mine));
                case 13: return new SetFirmTax(number, choices.NextBelow(2) == 0);
                case 15:
                case 16: return new OrderMaterials(number, good, Pick(world.Goods.Settings.Regions, choices).Id, Pick(world.Goods.Settings.Freight.Ways, choices).Id, 1 + (int)choices.NextBelow(60));
                case 17: return new SetFirmControl(number, (PlanControl)(1 + (int)choices.NextBelow(3)));
                case 19:
                case 20: return new PlaceOrder(choices.NextBelow(3) == 0 ? "gold_fund" : "peach", choices.NextBelow(3) == 0 ? TradeSide.Sell : TradeSide.Buy, TradeType.Market, 1 + choices.NextBelow(20), 0, false, number);
                case 21: return new BuyFirm(cheapest == null ? 0 : cheapest.Number, cheapest == null ? Money.Zero : cheapest.Asking, number);
                case 22:
                case 23: return new MoveFirm(number, other == null || choices.NextBelow(2) == 0 ? 0 : other.Number);
                case 14: return new RenameFirm(number, "Business " + choices.NextBelow(1_000));
                default: return choices.NextBelow(3) == 0 ? (Command)new CloseFirm(number) : new SellFirm(number);
            }
        }

        private static Bank? OwnBank(GameWorld world)
        {
            foreach (Bank bank in world.Banks.Banks) if (bank.Owner == world.Player) return bank;
            return null;
        }

        private static Bank? CheapestBank(GameWorld world)
        {
            Bank? best = null;
            foreach (Bank bank in world.Banks.Banks)
            {
                Money wanted = world.Banks.WantedFor(bank);
                if (wanted > Money.Zero && bank.TalksFrom <= world.Today && (best == null || wanted < world.Banks.WantedFor(best))) best = bank;
            }
            return best;
        }

        private static Command BankAction(GameWorld world, Bank bank, Rng choices)
        {
            int number = bank.Number;
            if (bank.HasIdea && choices.NextBelow(4) == 0) return new AnswerBankIdea(number, choices.NextBelow(3) > 0);
            switch (choices.NextBelow(17))
            {
                case 16: return new SetBankStyle(number, (BankStyle)(1 + (int)choices.NextBelow(3)));
                case 3: return new SetBankControl(number, (PlanControl)(1 + (int)choices.NextBelow(3)));
                case 0:
                case 1:
                case 2:
                    BankPlan plan = bank.Plan;
                    plan.DepositExtra = Fix.BasisPoints(choices.NextBelow(200) - 100);
                    plan.BusinessExtra = Fix.BasisPoints(choices.NextBelow(300) - 100);
                    plan.LowestBand = 1 + (int)choices.NextBelow(5);
                    plan.Lend = Fix.Ratio(50 + choices.NextBelow(45), 100);
                    plan.Payout = Fix.Ratio(choices.NextBelow(101), 100);
                    return new SetBankPlan(number, plan, choices.NextBelow(3) == 0);
                case 4: return new SetBankBoss(number, (int)choices.NextBelow(4));
                case 5:
                case 6: return new MoveBankMoney(number, world.Banks.MostOut(bank) * Fix.Ratio(choices.NextBelow(110), 100), false);
                case 7: return new MoveBankMoney(number, world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(choices.NextBelow(50), 100), true);
                case 8: return new ChangeBranches(number, (int)choices.NextBelow(6) - 2);
                case 9: return new SellBankBonds(number, bank.Bonds * Fix.Ratio(choices.NextBelow(60), 100));
                case 10:
                case 11: return new BorrowFromBank(number, world.Banks.MostToOwner(bank) * Fix.Ratio(choices.NextBelow(105), 100), 6 + (int)choices.NextBelow(60));
                case 12: return new AskReserveForBank(number, world.Banks.WindowRoom(bank) * Fix.Ratio(choices.NextBelow(40), 100));
                case 13: return new ApplyForBankSize(number);
                case 14: return new OfferBank(number, choices.NextBelow(2) == 0 ? Money.Zero : world.Banks.ValueOf(bank));
                default: return choices.NextBelow(4) == 0 ? (Command)new SellBank(number) : new RenameBank(number, "Bank " + choices.NextBelow(1_000));
            }
        }

        /// <summary>Bids for new shares, starts a business, or tries for a small company.</summary>
        private static Command DealAction(GameWorld world, Rng choices)
        {
            Company company = world.Companies.Companies[world.Companies.Companies.Count - 1 - (int)choices.NextBelow(10)];
            string id = company.Settings.Id;
            switch (choices.NextBelow(9))
            {
                case 0:
                case 1:
                case 2:
                    if (world.Launches.Count == 0) return new BidForLaunch(1, 1, 100);
                    Launch launch = world.Launches[(int)choices.NextBelow(world.Launches.Count)];
                    return new BidForLaunch(launch.Number, choices.NextBelow(40), launch.High);
                case 3: return new FoundFirm(Pick(world.Firms.Settings.Kinds, choices).Id, Pick(world.Goods.Settings.Regions, choices).Id, "Started " + choices.NextBelow(1_000), world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(7, 10), 0);
                case 4: return new MakeOffer(id, Exchange.RoundPrice(world.Exchange.Listings[company.Listing].Last * (100 + choices.NextBelow(40)) / 100), Fix.Ratio(51 + choices.NextBelow(50), 100));
                case 5: return new WithdrawOffer(id);
                case 6: return new IssueShares(id, Fix.Ratio(1 + choices.NextBelow(20), 100));
                case 7: return new SplitShares(id, GameWorld.SplitParts[(int)choices.NextBelow(GameWorld.SplitParts.Count)], choices.NextBelow(2) == 0);
                default: return new SetCompanyPlan(id, company.NextPlan, choices.NextBelow(2) == 0);
            }
        }

        /// <summary>Buys something to keep, or sells or sends what there is.</summary>
        private static Command StorageAction(GameWorld world, Rng choices)
        {
            GoodsSettings goods = world.Goods.Settings;
            StorageRoom? room = null;
            foreach (StorageRoom item in world.Storage.Rooms) if (item.Owner == world.Player && item.Goods.Count > 0) room = item;
            if (room == null || choices.NextBelow(3) == 0)
            {
                GoodSettings good = Pick(goods.Goods, choices);
                return new BuyGoods(good.Id, Pick(goods.Regions, choices).Id, WideMath.MulDiv(choices.NextBelow(300_000), 1_000, System.Math.Max(1, good.Price.Cents)));
            }
            KeptGood kept = Pick(room.Goods, choices);
            string id = goods.Goods[kept.Good].Id, region = goods.Regions[room.Region].Id;
            long amount = choices.NextBelow(2) == 0 ? kept.Amount : choices.NextBelow(kept.Amount + 10);
            return choices.NextBelow(2) == 0 ? (Command)new SellGoods(id, region, amount) : new SendGoods(id, region, Pick(goods.Regions, choices).Id, Pick(goods.Freight.Ways, choices).Id, amount);
        }

        private static T Pick<T>(List<T> from, Rng choices) => from[(int)choices.NextBelow(from.Count)];
    }
}
