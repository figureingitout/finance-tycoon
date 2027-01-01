using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>One private investor among thousands.</summary>
    public sealed class InvestorQuote
    {
        public int Number;
        public string Name = "";
        public string Kind = "";
        public Money Worth;

        /// <summary>What they brought in all, and how far what they have is above or below it.</summary>
        public Money PutIn;
        public Fix Gain;
        public GameDate Since;
    }

    /// <summary>Something that an investor or a hedge fund has. Below zero shares for a bet on a fall.</summary>
    public sealed class HeldView
    {
        public QuoteView Quote = null!;
        public long Shares;
        public Money Value;
        public Money Gain;

        /// <summary>The part of all shares of the company.</summary>
        public Fix Part;

        /// <summary>True for what a hedge fund is getting out of.</summary>
        public bool IsLeaving;
    }

    public sealed class InvestorView
    {
        public InvestorQuote Quote = new InvestorQuote();
        public string About = "";
        public Money Cash;

        /// <summary>The largest first.</summary>
        public List<HeldView> Held { get; } = new List<HeldView>();

        /// <summary>Homes and buildings, the most valuable first. They are not part of what the account is worth.</summary>
        public List<HeldLotView> Lots { get; } = new List<HeldLotView>();
    }

    /// <summary>How everyone of one kind does.</summary>
    public sealed class InvestorKindView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public int People;

        /// <summary>The part of them who have more than they put in.</summary>
        public Fix Ahead;
        public Money Worth;

        /// <summary>What they made together since New Year, and since the game began. Savings that come in do not count.</summary>
        public Fix ThisYear, InAll;
    }

    /// <summary>One of the hedge funds.</summary>
    public sealed class HedgeFundQuote
    {
        public int Number;
        public string Name = "";
        public string Founder = "";
        public string Kind = "";
        public Money Worth;

        /// <summary>What a dollar in it gained or lost since New Year, and since it began.</summary>
        public Fix ThisYear, InAll;
        public GameDate Since;

        /// <summary>False after it had to close, until its founder starts another one.</summary>
        public bool IsOpen;
        public bool IsClosing;
    }

    public sealed class HedgeFundView
    {
        public HedgeFundQuote Quote = new HedgeFundQuote();
        public string About = "";

        /// <summary>What it has in shares, and what it would cost to buy back what it sold short.</summary>
        public Money Owns, Shorts;

        /// <summary>The largest bets first.</summary>
        public List<HeldView> Bets { get; } = new List<HeldView>();

        /// <summary>Its buildings, the most valuable first. They are not part of what the fund is worth.</summary>
        public List<HeldLotView> Lots { get; } = new List<HeldLotView>();
    }

    /// <summary>A trade of a private investor.</summary>
    public sealed class InvestorTrade
    {
        public InvestorQuote Who = new InvestorQuote();

        /// <summary>Below zero for shares sold.</summary>
        public long Shares;
        public long Price;
        public GameDate Date;
        public int Hour;
        public InvestorReason Reason;
    }

    /// <summary>Who trades and owns one share.</summary>
    public sealed class TradersView
    {
        public QuoteView Quote = null!;

        /// <summary>How many private investors own it, and the part of the company they have together.</summary>
        public int People;
        public Fix PeoplePart;

        /// <summary>The newest first.</summary>
        public List<InvestorTrade> Trades { get; } = new List<InvestorTrade>();

        /// <summary>Hedge funds that own it or bet on its fall, the largest bets first.</summary>
        public List<(HedgeFundQuote Fund, HeldView Held)> Funds { get; } = new List<(HedgeFundQuote, HeldView)>();
        public Fix FundsPart, ShortPart;
    }

    public sealed class InvestorsView
    {
        /// <summary>False in a world without them.</summary>
        public bool Exist;
        public int People;
        public Money Worth;
        public long TradesToday, BoughtToday, TradesYesterday, BoughtYesterday;

        /// <summary>How many gave up since the game began.</summary>
        public long GaveUp;
        public List<InvestorKindView> Kinds { get; } = new List<InvestorKindView>();

        /// <summary>Those with the best results in all.</summary>
        public List<InvestorQuote> Best { get; } = new List<InvestorQuote>();

        /// <summary>The largest first. Those that are closed come last.</summary>
        public List<HedgeFundQuote> Funds { get; } = new List<HedgeFundQuote>();
    }

    /// <summary>The hedge fund that the player runs, or what it takes to start one.</summary>
    public sealed class OwnFundView
    {
        /// <summary>False in a world where nobody can start one.</summary>
        public bool CanExist;

        /// <summary>True while the player has one.</summary>
        public bool Exists;

        // To start one
        public Money LeastWorth, LeastMoney, Setup, Bank;

        /// <summary>Why the player cannot start one now, or empty.</summary>
        public string WhyNot = "";

        // The fund
        public string Name = "";
        public GameDate Since;
        public Money Worth, Mine, Clients;

        /// <summary>What a dollar from the first day is worth, how it did over the last twelve months, and how far it is below its best.</summary>
        public Fix Dollar, Year, Fall;

        /// <summary>What a dollar was worth on the first of each month, the oldest first.</summary>
        public List<(GameDate Date, Fix Dollar)> Months { get; } = new List<(GameDate, Fix)>();
        public bool TakesClients, IsClosing;

        /// <summary>What clients want back, and until when the player may choose what to sell for it.</summary>
        public Money Asked;
        public GameDate PayBy;
        public Money Came, Went, Fees, Cuts, Costs, CostsAMonth;

        /// <summary>What the player may take out now, and must leave in while clients are there.</summary>
        public Money Free, Keeps;

        /// <summary>The yearly fee on clients' money, and the founder's part of what they gain.</summary>
        public Fix Fee, Cut;
        public PortfolioView Portfolio = new PortfolioView();
    }

    /// <summary>Reads the private investors and the hedge funds out of a world. Never changes it.</summary>
    internal static class InvestorReader
    {
        private const int BestShown = 10;

        public static InvestorsView All(GameWorld world)
        {
            var view = new InvestorsView { Exist = world.HasInvestors };
            if (!world.HasInvestors) return view;
            Investors all = world.Investors;
            view.People = all.Count;
            view.TradesToday = all.TradesToday;
            view.BoughtToday = all.BoughtToday;
            view.TradesYesterday = all.TradesYesterday;
            view.BoughtYesterday = all.BoughtYesterday;
            view.GaveUp = all.GaveUp;
            var kinds = new Dictionary<InvestorStyle, (InvestorKindView View, int Ahead)>();
            foreach (InvestorStyle style in world.Settings.Investors!.Kinds)
            {
                var kind = new InvestorKindView { Id = style.Id, Name = style.Name, About = style.About };
                kinds[style] = (kind, 0);
                view.Kinds.Add(kind);
            }
            var best = new List<(int Person, Money Worth, Fix Gain)>();
            for (int i = 0; i < all.Count; i++)
            {
                Money worth = all.WorthOf(i), putIn = all.PutInBy(i);
                (InvestorKindView kind, int ahead) = kinds[all.KindOf(i)];
                kind.People++;
                kind.Worth += worth;
                view.Worth += worth;
                kinds[all.KindOf(i)] = (kind, ahead + (worth > putIn ? 1 : 0));
                Fix gain = Part(worth - putIn, putIn);
                int at = best.Count;
                while (at > 0 && best[at - 1].Gain < gain) at--;
                if (at >= BestShown) continue;
                best.Insert(at, (i, worth, gain));
                if (best.Count > BestShown) best.RemoveAt(BestShown);
            }
            int number = 0;
            foreach (InvestorStyle style in world.Settings.Investors.Kinds)
            {
                (InvestorKindView kind, int ahead) = kinds[style];
                kind.Ahead = kind.People == 0 ? Fix.Zero : Fix.Ratio(ahead, kind.People);
                (kind.ThisYear, kind.InAll) = all.ResultOf(number++);
            }
            view.Kinds.RemoveAll(kind => kind.People == 0);
            foreach ((int person, Money _, Fix _) in best) view.Best.Add(Quote(world, person));
            foreach (HedgeFund fund in world.HedgeFunds.Funds) view.Funds.Add(Quote(world, fund));
            view.Funds.Sort((a, b) => a.IsOpen != b.IsOpen ? (a.IsOpen ? -1 : 1) : a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : a.Number.CompareTo(b.Number));
            return view;
        }

        /// <summary>A part of something, held to what still makes sense to show.</summary>
        private static Fix Part(Money part, Money whole) => whole <= Money.Zero ? Fix.Zero : Fix.FromRaw((long)Math.Max(-1e15m, Math.Min(1e15m, (decimal)part.Cents / whole.Cents * Fix.Scale)));

        private static GameDate DayOf(GameWorld world, long tick) => world.Today.AddDays(tick / GameClock.TicksPerDay - world.CurrentTick / GameClock.TicksPerDay);

        private static InvestorQuote Quote(GameWorld world, int person)
        {
            Investors all = world.Investors;
            Money worth = all.WorthOf(person), putIn = all.PutInBy(person);
            return new InvestorQuote { Number = person, Name = world.InvestorName(all.NameOf(person)), Kind = all.KindOf(person).Name, Worth = worth, PutIn = putIn, Gain = Part(worth - putIn, putIn), Since = DayOf(world, all.SinceOf(person)) };
        }

        private static HedgeFundQuote Quote(GameWorld world, HedgeFund fund)
        {
            HedgeFunds all = world.HedgeFunds;
            FundSettings style = all.StyleOf(fund);
            return new HedgeFundQuote
            {
                Number = fund.Number, Name = all.NameOf(fund), Founder = style.Founder, Kind = style.Kind, Worth = Money.Max(Money.Zero, all.WorthOf(fund)), Since = fund.Since, IsOpen = fund.IsOpen, IsClosing = fund.IsClosing,
                ThisYear = fund.DollarAtNewYear <= Fix.Zero ? Fix.Zero : fund.Dollar / fund.DollarAtNewYear - Fix.One, InAll = fund.Dollar - Fix.One,
            };
        }

        /// <param name="paid">What was paid for them, or below zero what was got for shares sold short.</param>
        private static HeldView Held(GameWorld world, int listing, long shares, Money paid)
        {
            Listing about = world.Exchange.Listings[listing];
            Money value = Exchange.Cost(about.Last, Math.Abs(shares));
            return new HeldView { Quote = MarketReader.Quote(world, listing), Shares = shares, Value = value, Gain = (shares < 0 ? -value : value) - paid, Part = about.Shares <= 0 ? Fix.Zero : Fix.Ratio(shares, about.Shares) };
        }

        private static int Larger(HeldView a, HeldView b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Quote.Id, b.Quote.Id);

        /// <summary>Returns null if there is no such person.</summary>
        public static InvestorView? Investor(GameWorld world, int person)
        {
            if (!world.HasInvestors || person < 0 || person >= world.Investors.Count) return null;
            Investors all = world.Investors;
            var view = new InvestorView { Quote = Quote(world, person), About = all.KindOf(person).About, Cash = all.CashOf(person) };
            for (int slot = 0; slot < Investors.Slots; slot++)
            {
                (int listing, long shares, Money paid) = all.HoldingOf(person, slot);
                if (listing >= 0 && shares > 0) view.Held.Add(Held(world, listing, shares, paid));
            }
            view.Held.Sort(Larger);
            BuyersReader.AddLots(world, HomeBuyers.CodeOfPerson(person), view.Lots);
            return view;
        }

        /// <summary>Returns null if there is no such fund.</summary>
        public static HedgeFundView? Fund(GameWorld world, int number)
        {
            HedgeFund? fund = world.HasInvestors ? Find(world, number) : null;
            if (fund == null) return null;
            var view = new HedgeFundView { Quote = Quote(world, fund), About = world.HedgeFunds.StyleOf(fund).About };
            foreach (FundBet bet in fund.Bets)
            {
                long shares = world.HedgeFunds.SharesOf(fund, bet.Listing);
                if (shares == 0) continue;
                HeldView held = Held(world, bet.Listing, shares, bet.Paid);
                held.IsLeaving = bet.IsLeaving;
                view.Bets.Add(held);
                if (shares > 0) view.Owns += held.Value;
                else view.Shorts += held.Value;
            }
            view.Bets.Sort(Larger);
            BuyersReader.AddLots(world, HomeBuyers.CodeOfFund(number), view.Lots);
            return view;
        }

        private static HedgeFund? Find(GameWorld world, int number)
        {
            foreach (HedgeFund fund in world.HedgeFunds.Funds) if (fund.Number == number) return fund;
            return null;
        }

        /// <summary>Who trades a share of a company. Null for anything else, and in a world without private investors.</summary>
        public static TradersView? Traders(GameWorld world, string id)
        {
            int listing = world.HasInvestors ? world.FindListing(id) : -1;
            if (listing < 0 || world.Companies.At(listing) == null) return null;
            var view = new TradersView { Quote = MarketReader.Quote(world, listing) };
            long all = Math.Max(1, world.Exchange.Listings[listing].Shares);
            (int people, long shares) = world.Investors.HoldersOf(listing);
            view.People = people;
            view.PeoplePart = Fix.Ratio(shares, all);
            foreach (InvestorDeal deal in world.Investors.DealsIn(listing))
                view.Trades.Add(new InvestorTrade { Who = Quote(world, deal.Person), Shares = deal.Shares, Price = deal.Price, Date = DayOf(world, deal.Tick), Hour = (int)(deal.Tick % GameClock.TicksPerDay), Reason = deal.Reason });
            long owned = 0, sold = 0;
            foreach (HedgeFund fund in world.HedgeFunds.Funds)
            {
                long has = world.HedgeFunds.SharesOf(fund, listing);
                if (has == 0) continue;
                if (has > 0) owned += has;
                else sold -= has;
                FundBet? bet = fund.Bets.Find(item => item.Listing == listing);
                view.Funds.Add((Quote(world, fund), Held(world, listing, has, bet?.Paid ?? Money.Zero)));
            }
            view.FundsPart = Fix.Ratio(owned, all);
            view.ShortPart = Fix.Ratio(sold, all);
            view.Funds.Sort((a, b) => a.Held.Value != b.Held.Value ? b.Held.Value.CompareTo(a.Held.Value) : a.Fund.Number.CompareTo(b.Fund.Number));
            return view;
        }

        /// <summary>The player's own hedge fund, or what it takes to start one.</summary>
        public static OwnFundView Own(GameWorld world)
        {
            var view = new OwnFundView { CanExist = world.MayHaveFunds };
            if (!world.MayHaveFunds) return view;
            Person person = world.PlayerPerson;
            OwnFundSettings rules = world.FundRules;
            view.LeastWorth = rules.LeastWorth;
            view.LeastMoney = rules.LeastMoney;
            view.Fee = rules.Fee;
            view.Cut = rules.Cut;
            view.Setup = world.FundSetup;
            view.Bank = world.GetAccount(person.Cash).Balance;
            OwnFund? fund = world.FundOf(person.Actor);
            if (fund == null)
            {
                view.WhyNot = world.WhyNoFund(person);
                return view;
            }
            view.Exists = true;
            view.Name = fund.Name;
            view.Since = fund.Since;
            view.Worth = world.WorthOf(fund);
            view.Mine = world.StakeIn(fund);
            view.Clients = world.ClientsMoney(fund);
            view.Dollar = fund.Units <= 0 ? Fix.Zero : Fix.Ratio(view.Worth.Cents, fund.Units);
            view.Year = world.YearOf(fund);
            view.Fall = world.FallOf(fund);
            for (int i = 0; i < fund.Months.Count; i++)
            {
                int month = world.Today.Year * 12 + world.Today.Month - 1 - (fund.Months.Count - 1 - i);
                view.Months.Add((GameDate.Of(month / 12, month % 12 + 1, 1), Fix.FromRaw(fund.Months[i])));
            }
            view.TakesClients = fund.TakesClients;
            view.IsClosing = fund.IsClosing;
            view.Asked = fund.Asked;
            view.PayBy = world.PayClientsBy(fund);
            view.Came = fund.Came;
            view.Went = fund.Went;
            view.Fees = fund.Fees;
            view.Cuts = fund.Cuts;
            view.Costs = fund.Costs;
            view.CostsAMonth = world.FundCosts(fund);
            view.Keeps = world.FounderKeeps(fund);
            view.Portfolio = MarketReader.Portfolio(world, GameWorld.FundNumber);
            view.Free = Money.Max(Money.Zero, Money.Min(view.Mine - view.Keeps, view.Portfolio.FreeCash - fund.Asked));
            return view;
        }
    }
}
