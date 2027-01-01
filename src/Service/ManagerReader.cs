using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>The asset manager that the player owns, or what it takes to start one.</summary>
    public sealed class ManagerView
    {
        /// <summary>False in a world where nobody can start one.</summary>
        public bool CanExist;
        public bool Exists;

        /// <summary>Why the player cannot start one now, or empty.</summary>
        public string WhyNot = "";
        public Money Setup, LaunchCost, LeastSeed, Bank;
        public Fix MostFee, UsualFee;
        public int MostEtfs, MostInside;

        /// <summary>An ETF needs a brokerage account to put the player's shares of it in.</summary>
        public bool HasBroker;

        // The business
        public string Name = "";
        public GameDate Since;
        public Money Till;

        /// <summary>Everything in its ETFs, and how much of that belongs to other people.</summary>
        public Money InAll, Others;

        /// <summary>What comes in a year and goes out a month at today's size.</summary>
        public Money FeesAYear, CostsAMonth;

        /// <summary>Since it began.</summary>
        public Money Fees, Costs;

        /// <summary>The last full month.</summary>
        public Money LastFees, LastCosts;
        public bool HasFullMonth;

        /// <summary>What a buyer would pay for it, without the money in its account.</summary>
        public Money Price;

        /// <summary>How many years' profit a buyer pays for, and until when they pay less because the business is young.</summary>
        public int YearsPaid;
        public GameDate ProvenOn;
        public bool IsYoung;
        public List<EtfView> Etfs { get; } = new List<EtfView>();
    }

    /// <summary>One of the player's ETFs, as its maker sees it.</summary>
    public sealed class EtfView
    {
        public QuoteView Quote = null!;
        public Fix Fee;

        /// <summary>Everything in it, other people's part, and the player's.</summary>
        public Money InAll, Others, Mine;
        public GameDate Born;

        /// <summary>The last twelve months, or since it began, with payouts. The market did the other in the same time.</summary>
        public Fix Year, MarketYear;
        public bool IsYoung;

        /// <summary>What a dollar became since the first day, on the first of each month and now.</summary>
        public List<GameDate> Dates { get; } = new List<GameDate>();
        public List<Fix> Dollars { get; } = new List<Fix>();
        public List<Fix> MarketDollars { get; } = new List<Fix>();
        public Money CameThisMonth, WentThisMonth, CameLastMonth, WentLastMonth, Fees;

        /// <summary>How much of other people's money joins in a month if nothing changes, or leaves if below zero.</summary>
        public Money MonthAhead;
        public bool IsClosing, Changes;

        /// <summary>The part that waits as cash, because its ETFs may not own more of a company.</summary>
        public Fix Idle;
        public MixWay Way;
        public List<FundPart> Inside { get; } = new List<FundPart>();

        /// <summary>What it will hold after the next close if that changes, otherwise what it was told to hold.</summary>
        public Mix Mix = new Mix();
    }

    /// <summary>Something that can go into an ETF.</summary>
    public sealed class HoldableView
    {
        public int Listing;
        public QuoteView Quote = null!;

        /// <summary>The price against a year ago, or against the first day if it is younger.</summary>
        public Fix YearChange;
        public Fix DividendYield;
    }

    /// <summary>How a mix would be made up, and how it would have done.</summary>
    public sealed class MixView
    {
        /// <summary>Why this cannot be an ETF, or empty.</summary>
        public string WhyNot = "";

        /// <summary>What is inside on the first day, in the order it was chosen, and the part that would wait as cash.</summary>
        public List<FundPart> Inside { get; } = new List<FundPart>();
        public Fix Idle;

        /// <summary>What it costs to buy everything inside, as a part of the money.</summary>
        public Fix Cost;

        /// <summary>The past, week by week: what a dollar in this mix and a dollar in the whole market became. The fee is taken off.</summary>
        public List<GameDate> Dates { get; } = new List<GameDate>();
        public List<double> Mix { get; } = new List<double>();
        public List<double> Market { get; } = new List<double>();

        /// <summary>The largest fall from a best to a low after it, as parts of one.</summary>
        public double MixFall, MarketFall;

        /// <summary>The youngest thing inside, if it makes the past shorter than it could be.</summary>
        public string Youngest = "";
    }

    /// <summary>Reads asset managers and their ETFs out of a world. Never changes it.</summary>
    internal static class ManagerReader
    {
        private const int WeeksBack = 260;

        public static ManagerView Own(GameWorld world)
        {
            var view = new ManagerView { CanExist = world.MayHaveManagers };
            if (!view.CanExist) return view;
            Person person = world.PlayerPerson;
            MakerRules rules = world.ManagerRules;
            view.Setup = world.ManagerSetup;
            view.LaunchCost = world.LaunchCost;
            view.LeastSeed = rules.LeastSeed;
            view.MostFee = rules.MostFee;
            view.UsualFee = rules.UsualFee;
            view.MostEtfs = rules.MostFunds;
            view.MostInside = GameWorld.MostInEtf;
            view.YearsPaid = (int)decimal.Truncate(rules.YearsPaid.ToDecimal());
            view.Bank = world.GetAccount(person.Cash).Balance;
            view.HasBroker = world.PlayerBroker != null;
            AssetManager? manager = world.ManagerOf(person.Actor);
            if (manager == null)
            {
                view.WhyNot = world.WhyNoManager(person);
                return view;
            }
            view.Exists = true;
            view.Name = manager.Name;
            view.Since = manager.Since;
            view.Till = world.TillOf(manager);
            view.FeesAYear = world.YearlyFees(manager);
            view.CostsAMonth = world.ManagerCosts(manager);
            view.Fees = manager.Fees;
            view.Costs = manager.Costs;
            view.HasFullMonth = manager.MonthlyFees.Count > 0;
            if (view.HasFullMonth)
            {
                view.LastFees = Money.FromCents(manager.MonthlyFees[manager.MonthlyFees.Count - 1]);
                view.LastCosts = Money.FromCents(manager.MonthlyCosts[manager.MonthlyCosts.Count - 1]);
            }
            view.Price = world.PriceOf(manager);
            view.ProvenOn = manager.Since.AddDays(GameWorld.DaysToProve);
            view.IsYoung = world.Today < view.ProvenOn;
            foreach (Fund etf in world.EtfsOf(manager))
            {
                EtfView one = Etf(world, etf);
                view.InAll += one.InAll;
                view.Others += one.Others;
                view.Etfs.Add(one);
            }
            return view;
        }

        /// <summary>Returns null if that is not one of the player's ETFs on the exchange.</summary>
        public static EtfView? Etf(GameWorld world, string id)
        {
            AssetManager? manager = world.MayHaveManagers ? world.ManagerOf(world.Player) : null;
            Fund? etf = manager == null ? null : world.EtfsOf(manager).Find(item => item.Settings.Id == id);
            return etf == null ? null : Etf(world, etf);
        }

        private static EtfView Etf(GameWorld world, Fund etf)
        {
            MadeFund made = etf.Made!;
            (Fix year, Fix market) = world.YearOf(etf);
            long mine = world.PlayerBroker == null ? 0 : world.Broker.SharesOf(world.PlayerBroker, etf.Listing);
            var view = new EtfView
            {
                Quote = MarketReader.Quote(world, etf.Listing), Fee = etf.Settings.Fee, InAll = world.Assets.WorthOf(etf), Others = world.Assets.OthersIn(etf), Mine = Exchange.Cost(etf.Value, Math.Max(0, mine)), Born = made.Born,
                Year = year, MarketYear = market, IsYoung = made.Months.Count < 12, CameThisMonth = made.Came, WentThisMonth = made.Went, CameLastMonth = made.CameBefore, WentLastMonth = made.WentBefore, Fees = made.Fees,
                MonthAhead = world.MonthAhead(etf), IsClosing = made.IsClosing, Changes = made.Next != null, Idle = made.Idle, Way = (made.Next ?? made.Mix).Way, Mix = made.Next ?? made.Mix,
            };
            view.Inside.AddRange(Parts(world, etf, int.MaxValue));
            view.Dates.Add(made.Born);
            view.Dollars.Add(Fix.One);
            view.MarketDollars.Add(Fix.One);
            for (int i = 0; i < made.Months.Count; i++)
            {
                int month = world.Today.Year * 12 + world.Today.Month - 1 - (made.Months.Count - 1 - i);
                view.Dates.Add(GameDate.Of(month / 12, month % 12 + 1, 1));
                view.Dollars.Add(Fix.FromRaw(made.Months[i]));
                view.MarketDollars.Add(Fix.FromRaw(made.MarketMonths[i]));
            }
            if (view.Dates[view.Dates.Count - 1] < world.Today)
            {
                view.Dates.Add(world.Today);
                view.Dollars.Add(made.Track.Grown);
                view.MarketDollars.Add(world.Assets.MarketGrown / made.MarketAtBirth);
            }
            return view;
        }

        /// <summary>What lies in a fund that somebody made, the largest first. Cash has no id.</summary>
        internal static List<FundPart> Parts(GameWorld world, Fund etf, int most)
        {
            var parts = new List<FundPart>();
            for (int i = 0; i < etf.Members.Count; i++)
            {
                int at = (int)etf.Members[i];
                Fix part = world.Assets.PartOf(etf, i);
                if (part > Fix.Zero) parts.Add(at == Fund.Cash ? new FundPart("", "Cash", part) : new FundPart(world.IdOf(at), world.NameOf(at), part));
            }
            parts.Sort((a, b) => a.Share != b.Share ? b.Share.CompareTo(a.Share) : string.CompareOrdinal(a.Id, b.Id));
            if (parts.Count > most) parts.RemoveRange(most, parts.Count - most);
            return parts;
        }

        /// <summary>Everything that can go into an ETF, the largest first.</summary>
        public static List<HoldableView> Holdables(GameWorld world)
        {
            var all = new List<HoldableView>();
            if (!world.MayHaveManagers) return all;
            for (int i = 0; i < world.Exchange.Listings.Count; i++)
            {
                if (!world.Assets.MayHold(i)) continue;
                Listing listing = world.Exchange.Listings[i];
                IReadOnlyList<Candle> weeks = listing.Candles.Weekly;
                long before = weeks.Count == 0 ? listing.Last : weeks.Count > 52 ? weeks[weeks.Count - 53].Close : weeks[0].Open;
                Company? company = world.Companies.At(i);
                all.Add(new HoldableView
                {
                    Listing = i, Quote = MarketReader.Quote(world, i), YearChange = Fix.Ratio(listing.Last - before, Math.Max(1, before)),
                    DividendYield = company == null ? world.Assets.YieldOf(world.Assets.FundAt(i)!) : Fix.Ratio(company.Dividend * 4, listing.Last),
                });
            }
            all.Sort((a, b) => a.Quote.Worth != b.Quote.Worth ? b.Quote.Worth.CompareTo(a.Quote.Worth) : a.Listing.CompareTo(b.Listing));
            return all;
        }

        // ---- A mix that is not an ETF yet -------------------------------------------------------------------

        public static MixView Mix(GameWorld world, Mix mix, Money seed, Fix fee)
        {
            var view = new MixView();
            if (!world.MayHaveManagers) return view;
            view.WhyNot = world.WhyNotMix(mix.Way, mix.Listings, mix.Parts);
            if (view.WhyNot.Length > 0) return view;
            Fund sketch = world.Assets.Sketch(mix, seed, out Fix cost);
            view.Cost = cost;
            view.Idle = sketch.Made!.Idle;
            foreach (long listing in mix.Listings)
            {
                int at = sketch.Members.IndexOf(listing);
                view.Inside.Add(new FundPart(world.IdOf((int)listing), world.NameOf((int)listing), at < 0 ? Fix.Zero : world.Assets.PartOf(sketch, at)));
            }
            AddPast(world, mix, fee, view);
            return view;
        }

        /// <summary>
        /// Follows the weekly prices back as far as everything inside has any, up to five years. The parts are set right again each
        /// quarter, as they will be in the ETF. Only for a picture, so this may use floating point.
        /// </summary>
        private static void AddPast(GameWorld world, Mix mix, Fix fee, MixView view)
        {
            Fund? market = null;
            foreach (Fund fund in world.Assets.Funds) if (market == null && fund.Settings.Kind == FundKind.Shares && fund.Settings.Multiple == 1 && fund.Settings.Sectors.Count == 0 && fund.Settings.Largest == 0) market = fund;
            if (market == null) return;
            IReadOnlyList<Candle> weeks = world.Exchange.Listings[market.Listing].Candles.Weekly;
            int count = mix.Listings.Count, first = Math.Max(0, weeks.Count - WeeksBack);
            var prices = new IReadOnlyList<Candle>[count];
            var at = new int[count];
            for (int i = 0; i < count; i++)
            {
                prices[i] = world.Exchange.Listings[(int)mix.Listings[i]].Candles.Weekly;
                if (prices[i].Count == 0) return;
                int since = first;
                while (since < weeks.Count && weeks[since].Date < prices[i][0].Date) since++;
                if (since == first) continue;
                first = since;
                view.Youngest = world.NameOf((int)mix.Listings[i]);
            }
            if (weeks.Count - first < 2) return;

            double PriceOf(int i, GameDate week)
            {
                while (at[i] + 1 < prices[i].Count && prices[i][at[i] + 1].Date <= week) at[i]++;
                return prices[i][at[i]].Close;
            }

            var held = new double[count];
            double worth = 1, best = 1, bestMarket = 1, start = weeks[first].Close, weekly = 1 - (double)fee.ToDecimal() / 52;
            for (int week = first; week < weeks.Count; week++)
            {
                GameDate date = weeks[week].Date;
                if (week > first)
                {
                    worth = 0;
                    for (int i = 0; i < count; i++)
                    {
                        held[i] *= weekly;
                        worth += held[i] * PriceOf(i, date);
                    }
                }
                if (week == first || weeks[week - 1].Date.Quarter != date.Quarter)
                {
                    double all = 0;
                    for (int i = 0; i < count; i++) all += Weight(world, mix, i, PriceOf(i, date));
                    for (int i = 0; i < count; i++)
                    {
                        double price = PriceOf(i, date);
                        held[i] = worth * Weight(world, mix, i, price) / all / price;
                    }
                }
                double inMarket = weeks[week].Close / start;
                best = Math.Max(best, worth);
                bestMarket = Math.Max(bestMarket, inMarket);
                view.MixFall = Math.Max(view.MixFall, 1 - worth / best);
                view.MarketFall = Math.Max(view.MarketFall, 1 - inMarket / bestMarket);
                view.Dates.Add(date);
                view.Mix.Add(worth);
                view.Market.Add(inMarket);
            }
        }

        private static double Weight(GameWorld world, Mix mix, int i, double price) =>
            mix.Way == MixWay.Own ? mix.Parts[i] : mix.Way == MixWay.BySize ? price * world.Exchange.Listings[(int)mix.Listings[i]].Shares : 1;
    }
}
