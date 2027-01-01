using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the screens show of options. Reads the world and never changes it.</summary>
    internal static class OptionReader
    {
        private const int Shares = OptionChain.SharesEach;

        /// <summary>How many prices the picture of the results is drawn from.</summary>
        private const int Points = 60;

        /// <param name="wanted">The last day to list, or anything else for the soonest that is a week away.</param>
        public static OptionChainView? Chain(GameWorld world, string id, bool call, GameDate wanted)
        {
            int listing = world.HasMarket ? world.FindListing(id) : -1;
            if (listing < 0) return null;
            var view = new OptionChainView { Quote = MarketReader.Quote(world, listing), Why = world.NoOptionsBecause(listing), IsOpen = world.Session == MarketSession.Main && !world.Exchange.Listings[listing].IsHalted, Call = call };
            BrokerAccount? account = world.PlayerBroker;
            if (account != null)
            {
                foreach (OptionPosition item in account.Options) if (item.Series.Listing == listing) view.Held.Add(Holding(world, account, item));
            }
            if (view.Why.Length > 0) return view;

            long price = world.Exchange.Listings[listing].Last;
            List<GameDate> days = world.OptionDays(listing);
            view.Day = days.Contains(wanted) ? wanted : Usual(world.Today, days);
            OptionLife life = default;
            foreach (GameDate day in days)
            {
                OptionLife each = world.LifeOf(listing, day);
                if (day == view.Day) life = each;
                view.Days.Add(new OptionDayView { Date = day, Days = DaysTo(world, day), Swing = each.Swing.Typical });
            }
            if (world.Companies.At(listing) is Company company)
            {
                view.Results = world.Companies.NextResultsDay(company, world.Today);
                view.HasResults = view.Results <= view.Day;
            }
            foreach (long strike in world.OptionStrikes(listing, view.Day))
            {
                var series = new OptionSeries(listing, call, strike, view.Day);
                OptionQuote quote = world.QuoteOption(series, price, life);
                view.Lines.Add(new OptionLineView
                {
                    Strike = strike, Buy = Broker.AskOf(quote), Sell = Broker.BidOf(quote), Moves = quote.Delta, Chance = Chance(price, strike, call, life), Held = account == null ? 0 : Broker.OptionOf(account, series)?.Contracts ?? 0,
                });
            }
            return view;
        }

        /// <summary>The first day that leaves a little time, which suits somebody who looks for the first time.</summary>
        private static GameDate Usual(GameDate today, List<GameDate> days)
        {
            foreach (GameDate day in days) if (day.DayNumber - today.DayNumber >= 14) return day;
            return days[days.Count - 1];
        }

        private static int DaysTo(GameWorld world, GameDate day) => (int)Math.Max(0, day.DayNumber - world.Today.DayNumber);

        private static Fix Chance(long price, long strike, bool call, OptionLife life)
        {
            Fix above = OptionMath.ChanceAbove(price - life.Dividends, strike, life.Swing, life.Interest);
            return call ? above : Fix.One - above;
        }

        /// <summary>What so many contracts move when the share rises by a dollar.</summary>
        private static Money Moves(Fix delta, long contracts) => Money.FromUnits(1) * (delta * Fix.FromInt(Shares)) * Fix.FromInt(contracts);

        public static OptionHoldingView Holding(GameWorld world, BrokerAccount account, OptionPosition item)
        {
            OptionSeries series = item.Series;
            long price = world.Exchange.Listings[series.Listing].Last;
            OptionLife life = world.LifeOf(series.Listing, series.LastDay);
            Money value = world.Broker.ValueOf(item);
            if (value < Money.Zero) value = -value;
            return new OptionHoldingView
            {
                Id = world.IdOf(series.Listing), Name = world.NameOf(series.Listing), Call = series.Call, Strike = series.Strike, LastDay = series.LastDay, Days = DaysTo(world, series.LastDay), Contracts = item.Contracts,
                Cost = item.Cost, Value = value, Gain = item.Contracts > 0 ? value - item.Cost : item.Cost - value, Opened = item.Opened, Price = price, UsedNow = OptionMath.UsedNow(series.Call, price, series.Strike),
                Moves = Moves(world.QuoteOption(series, price, life).Delta, item.Contracts), Chance = Chance(price, series.Strike, series.Call, life),
                IsCovered = item.Contracts < 0 && series.Call && world.Broker.SharesOf(account, series.Listing) >= -item.Contracts * Shares,
            };
        }

        /// <summary>Adds options to what the player's account shows.</summary>
        public static void Add(GameWorld world, BrokerAccount account, PortfolioView view)
        {
            view.OptionDeposit = world.Broker.OptionDeposit(account);
            foreach (OptionPosition item in account.Options)
            {
                OptionHoldingView holding = Holding(world, account, item);
                view.Options.Add(holding);
                if (holding.Contracts > 0) view.OptionsOwned += holding.Value;
                else view.OptionsOwed += holding.Value;
            }
            view.Options.Sort((a, b) => a.LastDay != b.LastDay ? a.LastDay.CompareTo(b.LastDay) : a.Name != b.Name ? string.CompareOrdinal(a.Name, b.Name) : a.Strike != b.Strike ? a.Strike.CompareTo(b.Strike) : a.Call.CompareTo(b.Call));
            foreach (OptionOrder order in account.OptionOrders)
            {
                var waiting = new OptionOrderView { Number = order.Number, Id = world.IdOf(order.Listing), Name = world.NameOf(order.Listing), Sets = order.Sets, Limit = order.Limit.Cents * 100 / Shares, Lasting = order.Lasting };
                foreach (OptionLeg leg in order.Legs) waiting.Legs.Add((leg.Series.Call, leg.Series.Strike, leg.Series.LastDay, leg.Contracts));
                view.OptionOrders.Add(waiting);
            }
        }

        /// <summary>What became of options, newest first.</summary>
        public static List<OptionPastView> Past(GameWorld world)
        {
            var all = new List<OptionPastView>();
            if (!(world.PlayerBroker is BrokerAccount account)) return all;
            for (int i = account.OptionHistory.Count - 1; i >= 0; i--)
            {
                OptionRecord item = account.OptionHistory[i];
                all.Add(new OptionPastView
                {
                    Date = item.Date, Act = item.Act, Id = world.IdOf(item.Series.Listing), Name = world.NameOf(item.Series.Listing), Call = item.Series.Call, Strike = item.Series.Strike, LastDay = item.Series.LastDay,
                    Contracts = item.Contracts, Paid = item.Paid, Gain = item.Gain, InMoney = item.InMoney,
                });
            }
            return all;
        }

        /// <summary>What an order would do. All its parts end on the same day.</summary>
        public static OptionDealView? Deal(GameWorld world, TradeOptions order)
        {
            if (!(world.PlayerBroker is BrokerAccount account) || !(world.EstimateOptions(order) is OptionDeal deal)) return null;
            int listing = world.FindListing(order.Company);
            var view = new OptionDealView
            {
                Why = world.WhyNoOptions(order, deal), CanWait = deal.Outcome is OptionOutcome.MarketClosed or OptionOutcome.Halted, Net = deal.Net, Push = deal.Push, PriceAfter = deal.PriceAfter, Deposit = deal.Deposit,
                Free = Money.Max(Money.Zero, world.Broker.RoomForOptions(account)),
            };
            if (!(deal.Outcome is OptionOutcome.Done or OptionOutcome.MarketClosed or OptionOutcome.Halted or OptionOutcome.NotEnoughMoney or OptionOutcome.NeedsMargin)) return view;

            long price = world.Exchange.Listings[listing].Last;
            var legs = new List<OptionLeg>();
            for (int i = 0; i < order.Legs.Count; i += TradeOptions.NumbersEach)
                legs.Add(new OptionLeg(new OptionSeries(listing, order.Legs[i] == 1, order.Legs[i + 1], GameDate.FromDayNumber(order.Legs[i + 2])), order.Legs[i + 3] * order.Sets));
            OptionLife life = world.LifeOf(listing, legs[0].Series.LastDay);
            long callsSold = 0;
            foreach (OptionLeg leg in legs)
            {
                if (leg.Series.Call && leg.Contracts < 0) callsSold -= leg.Contracts;
                view.Held.Add(Broker.OptionOf(account, leg.Series)?.Contracts ?? 0);
                view.Moves += Moves(world.QuoteOption(leg.Series, price, life).Delta, leg.Contracts);
            }
            view.IsCovered = callsSold > 0 && world.Broker.SharesOf(account, listing) - world.Broker.LockedByOptions(account, listing) >= callsSold * Shares;
            Money paid = order.HasLimit ? Money.FromCents(checked(order.Limit.Cents * order.Sets)) : deal.Net;
            AddResults(view, legs, paid, price, life);
            return view;
        }

        /// <summary>
        /// What the options bring on their last day is a line with a bend at each strike. So all there is to know lies at the
        /// bends, at a price of nothing, and in the direction it takes after the last bend.
        /// </summary>
        private static void AddResults(OptionDealView view, List<OptionLeg> legs, Money paid, long price, OptionLife life)
        {
            var bends = new List<long> { 0 };
            long calls = 0;
            foreach (OptionLeg leg in legs)
            {
                if (!bends.Contains(leg.Series.Strike)) bends.Add(leg.Series.Strike);
                if (leg.Series.Call) calls += leg.Contracts;
            }
            bends.Sort();
            long last = bends[bends.Count - 1];
            Money least = At(0), most = least;
            foreach (long bend in bends)
            {
                least = Money.Min(least, At(bend));
                most = Money.Max(most, At(bend));
            }
            view.EndlessGain = calls > 0;
            view.EndlessLoss = calls < 0;
            view.MostLoss = Money.Max(Money.Zero, -least);
            view.MostGain = Money.Max(Money.Zero, most);

            for (int i = 1; i < bends.Count; i++) Cross(bends[i - 1], At(bends[i - 1]), bends[i], At(bends[i]));
            if (calls != 0)
            {
                // Beyond the last bend every dollar of the share counts in full.
                Money there = At(last);
                if (there == Money.Zero ? !view.Even.Contains(last) : there > Money.Zero != calls > 0) view.Even.Add(last + there.Size() * 100 / (Math.Abs(calls) * Shares));
            }
            view.Even.Sort();

            Fix chance = Fix.Zero;
            long from = 0;
            for (int i = 0; i <= view.Even.Count; i++)
            {
                bool ends = i == view.Even.Count;
                long to = ends ? Math.Max(from, last) + price : view.Even[i];
                if (At(from + (to - from) / 2) > Money.Zero) chance += Above(from) - (ends ? Fix.Zero : Above(to));
                from = to;
            }
            view.Chance = Fix.Clamp(chance, Fix.Zero, Fix.One);

            long low = Math.Min(price, bends.Count > 1 ? bends[1] : price), high = Math.Max(price, last);
            foreach (long even in view.Even)
            {
                low = Math.Min(low, even);
                high = Math.Max(high, even);
            }
            long room = Math.Max((high - low) / 3, WideMath.MulDiv(price, Fix.Min(life.Swing.Typical * Fix.Ratio(3, 2), Fix.Ratio(3, 4)).Raw, Fix.Scale));
            low = Math.Max(0, low - room);
            high += room;
            for (int i = 0; i <= Points; i++)
            {
                long at = low + (high - low) / Points * i;
                view.Results.Add((at, At(at)));
            }

            Fix Above(long level) => OptionMath.ChanceAbove(price - life.Dividends, level, life.Swing, life.Interest);

            Money At(long share)
            {
                Money brings = -paid;
                foreach (OptionLeg leg in legs)
                {
                    Money each = Exchange.Cost(OptionMath.UsedNow(leg.Series.Call, share, leg.Series.Strike), checked(Math.Abs(leg.Contracts) * Shares));
                    brings += leg.Contracts > 0 ? each : -each;
                }
                return brings;
            }

            void Cross(long a, Money atA, long b, Money atB)
            {
                if (atA > Money.Zero == atB > Money.Zero || atA == atB) return;
                view.Even.Add(a + (long)((decimal)(b - a) * atA.Cents / (atA.Cents - (decimal)atB.Cents)));
            }
        }

        private static long Size(this Money amount) => Math.Abs(amount.Cents);
    }
}
