using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// Options. Professionals take the other side of every one of them at a price that follows from the share, and buy or sell
    /// shares at once so that they do not depend on where the price goes. That is how a big bet on options moves a share.
    /// </summary>
    public sealed partial class Broker
    {
        public const int MostOptionPositions = 60, MostOptionOrders = 20, MostLegs = 4, OptionHistoryKept = 200;
        public const long MostSets = 1_000_000, MostContractsInLeg = 100;
        private const long Cent = Exchange.Tick;

        /// <summary>What a sold option needs on top of its price, as a part of the share, and the least of it for one that is far from being used.</summary>
        private static readonly Fix LeastRisk = Fix.Ratio(20, 100), FarPart = Fix.Ratio(50, 100);

        /// <summary>On an ordinary day the professionals bring their shares in line with at most this part of a normal day of trading.</summary>
        private const int HedgeParts = 10;

        /// <summary>The price of an option when the share costs this much. Set by the game world.</summary>
        public Func<OptionSeries, long, OptionQuote>? PriceOption;

        /// <summary>Whether somebody may still open this one.</summary>
        public Func<OptionSeries, bool>? MayOpenOption;

        /// <summary>Whether options on this share trade right now. They only do between the bells.</summary>
        public Func<int, bool>? OptionsTrade;

        /// <summary>How far a share may move against somebody who sold options on it, as a part of its price.</summary>
        public Func<int, Fix>? OptionRisk;

        /// <summary>The professionals' own account among the exchange's traders, or -1 as long as nobody has traded options.</summary>
        private int _maker = -1;

        /// <summary>What the professionals hold or owe in a share because of all options.</summary>
        public long HeldForOptions(int listing) => _maker < 0 ? 0 : _exchange.Traders[_maker].SharesOf(listing);

        private int Maker()
        {
            if (_maker < 0) _exchange.OptionMaker = _maker = _exchange.AddTrader(_ledger.Get(_lender).Owner, _lender, true);
            return _maker;
        }

        // ---- What options are worth ------------------------------------------------------------------------

        public static OptionPosition? OptionOf(BrokerAccount account, OptionSeries series) => account.Options.Find(item => item.Series == series);

        /// <summary>
        /// The price that options are counted at. If players pushed the share, whatever they own or sell is counted at the price
        /// that makes it cheap, and whatever they buy or owe at the one that makes it dear. So nobody can push a share first and
        /// be paid for it.
        /// </summary>
        private long PriceFor(OptionSeries series, bool cheap)
        {
            long price = _exchange.FairPrice(series.Listing, cheap == series.Call);
            return price == _exchange.Listings[series.Listing].Last ? _exchange.Middle(series.Listing) : price;
        }

        private OptionQuote QuoteFor(OptionSeries series, bool cheap) => PriceOption!(series, PriceFor(series, cheap));

        /// <summary>What one kind of options in the account is worth. Below zero for options sold.</summary>
        public Money ValueOf(OptionPosition item)
        {
            Money value = Exchange.Cost(QuoteFor(item.Series, item.Contracts > 0).Value, checked(Math.Abs(item.Contracts) * OptionChain.SharesEach));
            return item.Contracts > 0 ? value : -value;
        }

        public Money OptionValue(BrokerAccount account)
        {
            Money total = Money.Zero;
            foreach (OptionPosition item in account.Options) total += ValueOf(item);
            return total;
        }

        /// <summary>What a buyer pays for one share's worth, in whole cents.</summary>
        public static long AskOf(OptionQuote quote) => Math.Max(Cent, (quote.Value + quote.Gap + Cent - 1) / Cent * Cent);

        /// <summary>What a seller gets. Nothing at all if it is nearly worthless.</summary>
        public static long BidOf(OptionQuote quote) => Math.Max(0, (quote.Value - quote.Gap) / Cent * Cent);

        // ---- What stands behind options that were sold -------------------------------------------------------

        private struct OptionNeeds
        {
            /// <summary>What must stay in the account.</summary>
            public Money Keep;

            /// <summary>The part of it that buying them back would cost now.</summary>
            public Money Worth;

            /// <summary>Contracts of sold calls that nothing in the account answers for.</summary>
            public long Bare;

            /// <summary>Shares that stand behind sold calls.</summary>
            public long Locked;
        }

        /// <summary>Money that must stay in the account because of options that were sold.</summary>
        public Money OptionDeposit(BrokerAccount account) => NeedsOf(account).Keep;

        /// <summary>Shares that cannot be sold, because sold calls may take them.</summary>
        public long LockedByOptions(BrokerAccount account, int listing) => account.Options.Count == 0 ? 0 : NeedsOf(account, account.Options, listing, AtBroker(account, listing)).Locked;

        private OptionNeeds NeedsOf(BrokerAccount account)
        {
            var total = new OptionNeeds { Keep = Money.Zero, Worth = Money.Zero };
            for (int i = 0; i < account.Options.Count; i++)
            {
                int listing = account.Options[i].Series.Listing;
                bool first = true;
                for (int j = 0; j < i; j++) first &= account.Options[j].Series.Listing != listing;
                if (!first) continue;
                OptionNeeds part = NeedsOf(account, account.Options, listing, AtBroker(account, listing));
                total.Keep += part.Keep;
                total.Worth += part.Worth;
                total.Bare += part.Bare;
            }
            return total;
        }

        /// <summary>
        /// What sold options on one share need. Options held against them come first, then shares, then options held at a worse
        /// price, which limit the loss. Whatever is left needs its own price and a part of the share on top.
        /// </summary>
        private OptionNeeds NeedsOf(BrokerAccount account, List<OptionPosition> all, int listing, long held)
        {
            var needs = new OptionNeeds { Keep = Money.Zero, Worth = Money.Zero };
            var sold = new List<(OptionSeries Series, long Left)>();
            var owned = new List<(OptionSeries Series, long Left)>();
            foreach (OptionPosition item in all)
            {
                if (item.Series.Listing != listing || item.Contracts == 0) continue;
                (item.Contracts < 0 ? sold : owned).Add((item.Series, Math.Abs(item.Contracts)));
            }
            if (sold.Count == 0) return needs;
            sold.Sort((a, b) => Order(a.Series, b.Series));
            owned.Sort((a, b) => Order(a.Series, b.Series));

            // First every pair that cannot lose, then the rest.
            for (int i = 0; i < sold.Count; i++) Match(i, 0);
            long shares = Math.Max(0, held) / OptionChain.SharesEach, borrowed = Math.Max(0, -held) / OptionChain.SharesEach;
            Money risky = Money.Zero, riskyCalls = Money.Zero, riskyPuts = Money.Zero;
            for (int i = 0; i < sold.Count; i++)
            {
                (OptionSeries series, long left) = sold[i];
                if (left == 0) continue;
                long price = PriceFor(series, false);
                long inside = OptionMath.UsedNow(series.Call, price, series.Strike);
                long covered = Math.Min(left, series.Call ? shares : borrowed);
                if (covered > 0)
                {
                    // Shares paid for in full are all it takes. In a margin account they count no more than what they will be sold for.
                    if (series.Call)
                    {
                        shares -= covered;
                        needs.Locked += covered * OptionChain.SharesEach;
                    }
                    else borrowed -= covered;
                    if (account.Margin) needs.Keep += Each(inside, covered);
                    left -= covered;
                    sold[i] = (series, left);
                }
                if (left == 0) continue;
                long worth = PriceOption!(series, price).Value, reach = Math.Max(0, series.Call ? series.Strike - price : price - series.Strike);
                Fix part = Fix.Max(LeastRisk, OptionRisk!(listing));
                long full = WideMath.MulDiv(price, part.Raw, Fix.Scale), risk = Math.Max(full - reach, WideMath.MulDiv(series.Call ? price : series.Strike, (part * FarPart).Raw, Fix.Scale));
                if (!account.Margin) risk = Math.Max(0, (series.Call ? price : series.Strike) - worth);
                left = Match(i, worth + risk);
                if (left == 0) continue;
                needs.Worth += Each(worth, left);
                if (series.Call)
                {
                    riskyCalls += Each(risk, left);
                    needs.Bare += left;
                }
                else riskyPuts += Each(risk, left);
            }

            // A price cannot rise and fall at the same time, so only the larger of both sides counts.
            risky = account.Margin ? Money.Max(riskyCalls, riskyPuts) : riskyCalls + riskyPuts;
            needs.Keep += needs.Worth + risky;
            return needs;

            static Money Each(long price, long contracts) => Exchange.Cost(price, checked(contracts * OptionChain.SharesEach));
            static int Order(OptionSeries a, OptionSeries b) => a.LastDay != b.LastDay ? a.LastDay.CompareTo(b.LastDay) : a.Strike != b.Strike ? a.Strike.CompareTo(b.Strike) : a.Call.CompareTo(b.Call);

            // Sets options that are held against sold ones, if that needs less than "most" for one share.
            long Match(int i, long most)
            {
                (OptionSeries series, long left) = sold[i];
                while (left > 0)
                {
                    int best = -1;
                    long least = most;
                    for (int j = 0; j < owned.Count; j++)
                    {
                        OptionSeries other = owned[j].Series;
                        if (owned[j].Left == 0 || other.Call != series.Call || other.LastDay < series.LastDay) continue;
                        long gap = Math.Max(0, series.Call ? other.Strike - series.Strike : series.Strike - other.Strike);
                        if (best >= 0 ? gap >= least : gap > most) continue;
                        best = j;
                        least = gap;
                    }
                    if (best < 0) break;
                    long many = Math.Min(left, owned[best].Left);
                    owned[best] = (owned[best].Series, owned[best].Left - many);
                    left -= many;
                    needs.Keep += Each(least, many);
                }
                sold[i] = (series, left);
                return left;
            }
        }

        // ---- Trading them ----------------------------------------------------------------------------------

        /// <summary>What an order for options would do if it went out now.</summary>
        public OptionDeal EstimateOptions(BrokerAccount account, IReadOnlyList<OptionLeg> legs, long sets) => Work(account, legs, sets, OptionWish.Asked);

        /// <summary>Who wants an order for options to be worked out.</summary>
        private enum OptionWish
        {
            /// <summary>The player, right now.</summary>
            Asked,

            /// <summary>An order that waited. It is only looked at after trading between the bells.</summary>
            Waited,

            /// <summary>The broker, who closes positions at any price.</summary>
            Forced,
        }

        private OptionDeal Work(BrokerAccount account, IReadOnlyList<OptionLeg> legs, long sets, OptionWish wish)
        {
            bool forced = wish == OptionWish.Forced;
            if (sets <= 0 || sets > MostSets || legs.Count == 0 || legs.Count > MostLegs) return new OptionDeal(OptionOutcome.BadAmount);
            int listing = legs[0].Series.Listing;
            if (listing < 0 || listing >= _exchange.Listings.Count) return new OptionDeal(OptionOutcome.NotOffered);
            for (int i = 0; i < legs.Count; i++)
            {
                if (legs[i].Contracts == 0 || Math.Abs(legs[i].Contracts) > MostContractsInLeg || legs[i].Series.Listing != listing) return new OptionDeal(OptionOutcome.BadAmount);
                for (int j = 0; j < i; j++) if (legs[j].Series == legs[i].Series) return new OptionDeal(OptionOutcome.BadAmount);
            }
            if (account.State == MarginState.Selling && !forced) return new OptionDeal(OptionOutcome.BrokerIsSelling);

            // What the account would hold afterwards.
            var after = new List<OptionPosition>();
            foreach (OptionPosition item in account.Options) if (item.Series.Listing == listing) after.Add(new OptionPosition { Series = item.Series, Contracts = item.Contracts });
            bool closing = true;
            int added = 0;
            foreach (OptionLeg leg in legs)
            {
                long change = leg.Contracts * sets;
                OptionPosition? item = after.Find(other => other.Series == leg.Series);
                long now = item?.Contracts ?? 0;
                if (now == 0 || now > 0 == change > 0 || Math.Abs(change) > Math.Abs(now))
                {
                    closing = false;
                    if (!MayOpenOption!(leg.Series)) return new OptionDeal(OptionOutcome.NotOffered);
                }
                if (item == null)
                {
                    after.Add(item = new OptionPosition { Series = leg.Series });
                    added++;
                }
                item.Contracts += change;
            }
            if (account.Options.Count + added > MostOptionPositions) return new OptionDeal(OptionOutcome.TooManyPositions);
            Listing book = _exchange.Listings[listing];

            // Even while nobody trades, it says what the order would cost at the last prices.
            OptionOutcome stopped = book.IsHalted ? OptionOutcome.Halted : wish == OptionWish.Asked && !OptionsTrade!(listing) ? OptionOutcome.MarketClosed : OptionOutcome.Done;
            if (!closing)
            {
                long most = Math.Max(1, book.NormalVolume / OptionChain.SharesEach * MostDaysOfTrade), all = 0;
                foreach (OptionPosition item in after) all += Math.Abs(item.Contracts);
                if (all > most) return new OptionDeal(OptionOutcome.TooLarge);
            }

            Money net = Money.Zero;
            long hedge = 0;
            foreach (OptionLeg leg in legs)
            {
                long shares = checked(Math.Abs(leg.Contracts) * sets * OptionChain.SharesEach);
                bool buys = leg.Contracts > 0;
                OptionQuote quote = QuoteFor(leg.Series, !buys);
                long each = buys ? AskOf(quote) : BidOf(quote);
                if (each == 0 && !forced) return new OptionDeal(stopped == OptionOutcome.Done ? OptionOutcome.NobodyThere : stopped);
                net += buys ? Exchange.Cost(each, shares) : -Exchange.Cost(each, shares);
                long move = WideMath.MulDiv(shares, quote.Delta.Raw, Fix.Scale);
                hedge += buys ? move : -move;
            }

            // Whoever takes the other side buys or sells shares at once, and passes on what that costs.
            Money push = Money.Zero;
            long lands = book.Last;
            if (hedge != 0 && stopped == OptionOutcome.Done)
            {
                SweepPlan plan = _exchange.Plan(listing, _maker, hedge > 0, 0, Math.Abs(hedge));
                if (plan.Shares < Math.Abs(hedge) && !forced) return new OptionDeal(OptionOutcome.NobodyThere);
                if (plan.Shares > 0)
                {
                    Money usual = Exchange.Cost(_exchange.Middle(listing), plan.Shares);
                    push = Money.Max(Money.Zero, hedge > 0 ? plan.Value - usual : usual - plan.Value);
                    lands = plan.LastPrice;
                }
                hedge = hedge > 0 ? plan.Shares : -plan.Shares;
            }
            net += push;

            long held = AtBroker(account, listing);
            OptionNeeds before = NeedsOf(account, account.Options, listing, held), then = NeedsOf(account, after, listing, held);
            Money deposit = then.Keep - before.Keep;
            var deal = new OptionDeal(OptionOutcome.Done, net, push, hedge, lands, deposit);
            if (stopped != OptionOutcome.Done) return deal.With(stopped);
            if (forced) return deal;
            if (!account.Margin && then.Bare > before.Bare) return deal.With(OptionOutcome.NeedsMargin);
            if (closing && deposit <= Money.Zero) return account.Margin || net <= Cash(account) ? deal : deal.With(OptionOutcome.NotEnoughMoney);
            if (account.State == MarginState.Called) return deal.With(OptionOutcome.NotEnoughMoney);
            Money room = RoomToOpen(account) - net - deposit;
            if (!account.Margin) room = Money.Min(room, Cash(account) - net);
            return room >= Ordered(account, true) ? deal : deal.With(OptionOutcome.NotEnoughMoney);
        }

        /// <summary>Money that may go into options now: their price, and what has to stay behind sold ones.</summary>
        public Money RoomForOptions(BrokerAccount account)
        {
            Money room = RoomToOpen(account);
            return (account.Margin ? room : Money.Min(room, Cash(account))) - Ordered(account, true);
        }

        /// <summary>Sends an order for options.</summary>
        /// <param name="limit">The most to pay for one set, or below zero for the least to get. Null to take today's price.</param>
        public OptionOutcome TradeOptions(BrokerAccount account, IReadOnlyList<OptionLeg> legs, long sets, Money? limit, bool lasting, out OptionDeal deal)
        {
            deal = Work(account, legs, sets, OptionWish.Asked);
            if (limit is Money most && (most.Cents > long.MaxValue / 4 / sets || most.Cents < long.MinValue / 4 / sets)) return OptionOutcome.BadAmount;
            if (deal.Outcome == OptionOutcome.Done && (limit == null || deal.Net <= Times(limit.Value, sets)))
            {
                Carry(account, legs, sets, deal);
                return OptionOutcome.Done;
            }
            bool waits = deal.Outcome is OptionOutcome.Done or OptionOutcome.Halted or OptionOutcome.MarketClosed;
            if (limit == null || !waits) return deal.Outcome;
            if (account.OptionOrders.Count >= MostOptionOrders) return OptionOutcome.TooManyPositions;
            var order = new OptionOrder { Number = ++account.LastOrder, Sets = sets, Limit = limit.Value, Lasting = lasting, Placed = _today };
            order.Legs.AddRange(legs);
            account.OptionOrders.Add(order);
            return OptionOutcome.Waiting;
        }

        public bool CancelOptions(BrokerAccount account, long number) => account.OptionOrders.RemoveAll(order => order.Number == number) > 0;

        /// <summary>Does what was worked out: the professionals trade their shares, the money moves, and the account holds the options.</summary>
        private void Carry(BrokerAccount account, IReadOnlyList<OptionLeg> legs, long sets, OptionDeal deal)
        {
            // Prices are taken before the shares trade, because that is when they were agreed on.
            var worth = new List<Money>();
            foreach (OptionLeg leg in legs)
            {
                OptionQuote quote = QuoteFor(leg.Series, leg.Contracts < 0);
                worth.Add(Exchange.Cost(leg.Contracts > 0 ? AskOf(quote) : BidOf(quote), Math.Abs(leg.Contracts) * sets * OptionChain.SharesEach));
            }
            if (deal.Hedge != 0) _exchange.Sweep(legs[0].Series.Listing, Maker(), deal.Hedge > 0, 0, Math.Abs(deal.Hedge), null, false, false);
            Maker();
            MoveMoney(account, -deal.Net);

            // The push is part of the price of the largest leg.
            int largest = 0;
            for (int i = 1; i < worth.Count; i++) if (worth[i] > worth[largest]) largest = i;
            for (int i = 0; i < legs.Count; i++)
            {
                bool buys = legs[i].Contracts > 0;
                Money value = worth[i];
                if (i == largest) value = Money.Max(Money.Zero, buys ? value + deal.Push : value - deal.Push);
                Money gain = ChangeOption(account, legs[i].Series, legs[i].Contracts * sets, value);
                Write(account, buys ? OptionAct.Bought : OptionAct.Sold, legs[i].Series, Math.Abs(legs[i].Contracts) * sets, buys ? value : -value, gain);
            }
            TidyLoan(account);
        }

        /// <summary>Money from the professionals to the account, or back if below zero. What the player cannot pay becomes a broker loan.</summary>
        private void MoveMoney(BrokerAccount account, Money amount)
        {
            AccountId cash = _exchange.Traders[account.Trader].Cash;
            if (amount > Money.Zero) _ledger.Transfer(_lender, cash, amount);
            if (amount >= Money.Zero) return;
            if (Cash(account) < -amount) Lend(account, -amount - Cash(account));
            _ledger.Transfer(cash, _lender, -amount);
        }

        /// <summary>Counts options bought or sold. Returns the gain on whatever that closed.</summary>
        /// <param name="value">What was paid or what came in, never below zero.</param>
        private Money ChangeOption(BrokerAccount account, OptionSeries series, long change, Money value)
        {
            OptionPosition? item = OptionOf(account, series);
            if (item == null) account.Options.Add(item = new OptionPosition { Series = series, Opened = _today });
            Money gain = Money.Zero;
            if (item.Contracts != 0 && item.Contracts > 0 != change > 0)
            {
                long closed = Math.Min(Math.Abs(item.Contracts), Math.Abs(change));
                Money cost = PartOf(item.Cost, closed, Math.Abs(item.Contracts)), part = PartOf(value, closed, Math.Abs(change));
                gain = item.Contracts > 0 ? part - cost : cost - part;
                CountGain(account, item, gain);
                item.Cost -= cost;
                item.Contracts += change > 0 ? closed : -closed;
                change += change > 0 ? -closed : closed;
                value -= part;
                if (item.Contracts == 0) item.Opened = _today;
            }
            item.Contracts += change;
            if (change != 0) item.Cost += value;
            if (item.Contracts == 0) account.Options.Remove(item);
            return gain;
        }

        private void CountGain(BrokerAccount account, OptionPosition item, Money gain)
        {
            account.GainsTaken += gain;
            bool old = item.Contracts > 0 && _today.DayNumber - item.Opened.DayNumber > 365;
            if (gain != Money.Zero) Events.Add(new BrokerEvent(account, old ? BrokerEventKind.LongTermGain : BrokerEventKind.ShortTermGain, item.Series.Listing, gain));
        }

        private static Money Times(Money each, long many) => Money.FromCents(checked(each.Cents * many));
        private static Money PartOf(Money whole, long part, long of) => part == of ? whole : Money.FromCents(WideMath.MulDiv(whole.Cents, part, of));

        private OptionRecord Write(BrokerAccount account, OptionAct act, OptionSeries series, long contracts, Money paid, Money gain)
        {
            var record = new OptionRecord { Date = _today, Hour = _hour, Act = act, Series = series, Contracts = contracts, Paid = paid, Gain = gain };
            account.OptionHistory.Add(record);
            if (account.OptionHistory.Count > OptionHistoryKept) account.OptionHistory.RemoveAt(0);
            return record;
        }

        /// <summary>Orders with a price of their own, after each stretch of trading.</summary>
        private void StepOptionOrders(BrokerAccount account)
        {
            foreach (OptionOrder order in account.OptionOrders.ToArray())
            {
                OptionDeal deal = Work(account, order.Legs, order.Sets, OptionWish.Waited);
                if (deal.Outcome is OptionOutcome.MarketClosed or OptionOutcome.Halted or OptionOutcome.NobodyThere) continue;
                bool agreed = deal.Net <= Times(order.Limit, order.Sets);
                if (deal.Outcome == OptionOutcome.Done && !agreed) continue;
                if ((deal.Outcome == OptionOutcome.NotEnoughMoney || deal.Outcome == OptionOutcome.NeedsMargin) && !agreed) continue;
                account.OptionOrders.Remove(order);
                if (deal.Outcome == OptionOutcome.Done) Carry(account, order.Legs, order.Sets, deal);
                Events.Add(new BrokerEvent(account, deal.Outcome == OptionOutcome.Done ? BrokerEventKind.OptionsFilled : BrokerEventKind.OptionsDropped, order.Listing, deal.Net, options: order));
            }
        }

        private void EndOptionOrders(BrokerAccount account)
        {
            for (int i = account.OptionOrders.Count - 1; i >= 0; i--)
            {
                OptionOrder order = account.OptionOrders[i];
                bool over = !order.Lasting;
                foreach (OptionLeg leg in order.Legs) over |= leg.Series.LastDay <= _today;
                if (over) DropOptionOrder(account, i);
            }
        }

        private void DropOptionOrders(BrokerAccount account, int listing)
        {
            for (int i = account.OptionOrders.Count - 1; i >= 0; i--) if (account.OptionOrders[i].Listing == listing) DropOptionOrder(account, i);
        }

        private void DropOptionOrder(BrokerAccount account, int at)
        {
            OptionOrder order = account.OptionOrders[at];
            account.OptionOrders.RemoveAt(at);
            if (account.State != MarginState.Selling) Events.Add(new BrokerEvent(account, BrokerEventKind.OptionsDropped, order.Listing, Money.Zero, options: order));
        }

        /// <summary>Closes options because the account must get smaller. Sold ones go first, because they can lose the most. Returns true if it closed any.</summary>
        private bool CloseOptions(BrokerAccount account, bool all)
        {
            bool any = false;
            foreach (bool sold in new[] { true, false })
            {
                foreach (OptionPosition item in account.Options.ToArray())
                {
                    if (item.Contracts < 0 != sold) continue;
                    if (!all && Backing(account) >= MustBack(account) * WarnAt && Backing(account) > Money.Zero) return any;
                    long left = Math.Abs(item.Contracts);
                    while (left > 0)
                    {
                        // An order counts in sets, so that even a very large position goes out in a few steps.
                        long sets = Math.Min(left, MostSets);
                        var legs = new[] { new OptionLeg(item.Series, item.Contracts > 0 ? -1 : 1) };
                        OptionDeal deal = Work(account, legs, sets, OptionWish.Forced);
                        if (deal.Outcome != OptionOutcome.Done) break;
                        Carry(account, legs, sets, deal);
                        left -= sets;
                        any = true;
                    }
                }
            }
            return any;
        }

        /// <summary>Before the closing bell the professionals bring their shares in line with all options that players hold now.</summary>
        public void HedgeOptions()
        {
            if (_maker < 0) return;
            var wanted = new long[_exchange.Listings.Count];
            foreach (BrokerAccount account in _accounts)
            {
                foreach (OptionPosition item in account.Options)
                {
                    int listing = item.Series.Listing;
                    if (_exchange.Listings[listing].IsHalted) continue;
                    wanted[listing] += WideMath.MulDiv(checked(item.Contracts * OptionChain.SharesEach), PriceOption!(item.Series, _exchange.Middle(listing)).Delta.Raw, Fix.Scale);
                }
            }
            for (int i = 0; i < wanted.Length; i++)
            {
                Listing book = _exchange.Listings[i];
                long held = HeldForOptions(i), change = wanted[i] - held;
                if (change == 0 || book.IsHalted || (wanted[i] != 0 && Math.Abs(change) < Math.Abs(wanted[i]) / 20)) continue;
                _exchange.Sweep(i, _maker, change > 0, 0, Math.Min(Math.Abs(change), Math.Max(1, book.NormalVolume / HedgeParts)), null, false, false);
            }
        }

        // ---- Using them ------------------------------------------------------------------------------------

        /// <summary>The player uses options before their last day.</summary>
        public OptionOutcome UseOptions(BrokerAccount account, OptionSeries series, long contracts)
        {
            OptionPosition? item = OptionOf(account, series);
            if (contracts <= 0) return OptionOutcome.BadAmount;
            if (item == null || item.Contracts < contracts) return OptionOutcome.NothingToUse;
            if (account.State == MarginState.Selling) return OptionOutcome.BrokerIsSelling;
            if (_exchange.Listings[series.Listing].IsHalted) return OptionOutcome.Halted;
            if (!OptionsTrade!(series.Listing)) return OptionOutcome.MarketClosed;
            if (OptionMath.UsedNow(series.Call, _exchange.FairPrice(series.Listing, series.Call), series.Strike) < Cent) return OptionOutcome.NothingToUse;

            // Sold options may lean on the ones that go away.
            long shares = contracts * OptionChain.SharesEach, held = AtBroker(account, series.Listing);
            if (!series.Call && held < shares) return OptionOutcome.NotEnoughShares;
            var after = new List<OptionPosition>();
            foreach (OptionPosition other in account.Options) after.Add(new OptionPosition { Series = other.Series, Contracts = other.Contracts - (other == item ? contracts : 0) });
            OptionNeeds before = NeedsOf(account, account.Options, series.Listing, held), then = NeedsOf(account, after, series.Listing, held + (series.Call ? shares : -shares));
            if (then.Bare > before.Bare && !account.Margin) return OptionOutcome.NotEnoughShares;
            Money pay = Exchange.Cost(series.Strike, shares), deposit = then.Keep - before.Keep;
            if (series.Call ? !CanTake(account, series.Listing, shares, pay, deposit) : deposit > Money.Zero && RoomToOpen(account) < deposit) return OptionOutcome.NotEnoughMoney;
            Finish(account, series.Listing, new List<(OptionPosition, long)> { (item, contracts) }, OptionAct.Used);
            return OptionOutcome.Done;
        }

        /// <summary>Whether an account can pay for shares that options bring it.</summary>
        private bool CanTake(BrokerAccount account, int listing, long shares, Money pay, Money deposit)
        {
            if (account.State >= MarginState.Called) return false;
            long covers = Math.Min(shares, Math.Max(0, -AtBroker(account, listing)));
            Money worth = SafeValueOf(listing, shares), needs = SafeValueOf(listing, shares - covers) * ToOpenFor(listing);
            if (!account.Margin) return pay <= Money.Min(Cash(account), RoomToOpen(account) - deposit);
            return pay - worth + needs + deposit <= RoomToOpen(account) + SafeValueOf(listing, covers) * ToOpenFor(listing);
        }

        /// <summary>After the closing bell: everything that ends today is used if that is worth a cent, and is gone.</summary>
        public void EndOptions()
        {
            foreach (BrokerAccount account in _accounts)
            {
                if (account.Options.Count == 0 && account.OptionOrders.Count == 0) continue;
                EndOptionOrders(account);
                while (account.Options.Find(item => item.Series.LastDay <= _today) is OptionPosition first)
                {
                    int listing = first.Series.Listing;
                    var ending = new List<(OptionPosition, long)>();
                    foreach (OptionPosition item in account.Options) if (item.Series.Listing == listing && item.Series.LastDay <= _today) ending.Add((item, Math.Abs(item.Contracts)));
                    Finish(account, listing, ending, OptionAct.Used);
                }
                TidyLoan(account);
            }
        }

        /// <summary>In the evening: whoever bought options from a player uses them if that is worth more to them than keeping them.</summary>
        public void AssignEarly(Func<OptionSeries, bool> isUsed)
        {
            foreach (BrokerAccount account in _accounts)
            {
                while (account.Options.Find(item => item.Contracts < 0 && isUsed(item.Series)) is OptionPosition first)
                {
                    int listing = first.Series.Listing;
                    var used = new List<(OptionPosition, long)>();
                    foreach (OptionPosition item in account.Options) if (item.Series.Listing == listing && item.Contracts < 0 && isUsed(item.Series)) used.Add((item, -item.Contracts));
                    Finish(account, listing, used, OptionAct.Assigned);
                }
                TidyLoan(account);
            }
        }

        /// <summary>
        /// Uses options, or lets them end worthless. Shares that come in and shares that go out are set against each other
        /// first. The rest is delivered if the account can take it, and settled in money if it cannot.
        /// </summary>
        private void Finish(BrokerAccount account, int listing, List<(OptionPosition Item, long Contracts)> items, OptionAct act)
        {
            long comes = 0, goes = 0;

            // "Pays" is the money for the shares alone. "Costs" also counts what the options themselves cost or brought in.
            Money comesPays = Money.Zero, comesCosts = Money.Zero, goesPays = Money.Zero, goesBrings = Money.Zero;
            foreach ((OptionPosition item, long contracts) in items)
            {
                OptionSeries series = item.Series;
                bool owned = item.Contracts > 0;
                Money cost = PartOf(item.Cost, contracts, Math.Abs(item.Contracts));
                long price = _exchange.FairPrice(listing, owned == series.Call), shares = contracts * OptionChain.SharesEach;
                bool used = OptionMath.UsedNow(series.Call, price, series.Strike) >= Cent;
                if (!used)
                {
                    Money gain = owned ? -cost : cost;
                    CountGain(account, item, gain);
                    Tell(account, OptionAct.Expired, series, owned ? contracts : -contracts, Money.Zero, gain);
                }
                else
                {
                    Money pays = Exchange.Cost(series.Strike, shares);
                    if (owned == series.Call)
                    {
                        comes += shares;
                        comesPays += pays;
                        comesCosts += owned ? pays + cost : pays - cost;
                    }
                    else
                    {
                        goes += shares;
                        goesPays += pays;
                        goesBrings += owned ? pays - cost : pays + cost;
                    }
                    Tell(account, owned ? act == OptionAct.Assigned ? OptionAct.Used : act : OptionAct.Assigned, series, owned ? contracts : -contracts, owned == series.Call ? pays : -pays, Money.Zero);
                }
                item.Cost -= cost;
                item.Contracts += owned ? -contracts : contracts;
                if (item.Contracts == 0) account.Options.Remove(item);
            }

            long both = Math.Min(comes, goes);
            if (both > 0)
            {
                Money paid = PartOf(comesPays, both, comes), got = PartOf(goesPays, both, goes), costs = PartOf(comesCosts, both, comes), brings = PartOf(goesBrings, both, goes);
                MoveMoney(account, got - paid);
                Settled(account, listing, brings - costs);
                comes -= both;
                goes -= both;
                comesPays -= paid;
                goesPays -= got;
                comesCosts -= costs;
                goesBrings -= brings;
            }
            if (comes > 0)
            {
                if (CanTake(account, listing, comes, comesPays, Money.Zero))
                {
                    MoveMoney(account, -comesPays);
                    Deliver(account, listing, comes, comesCosts);
                }
                else InMoney(comes, comesPays, comesCosts, true);
            }
            if (goes > 0)
            {
                long has = Math.Max(0, Math.Min(goes, AtBroker(account, listing)));
                if (has > 0)
                {
                    Money pays = PartOf(goesPays, has, goes), brings = PartOf(goesBrings, has, goes);
                    foreach (PlayerOrder order in account.Orders.ToArray()) if (order.Listing == listing && order.Side == TradeSide.Sell && order.Type != TradeType.Exit) Drop(order);
                    MoveMoney(account, pays);
                    Deliver(account, listing, -has, brings);
                    goes -= has;
                    goesPays -= pays;
                    goesBrings -= brings;
                    TrimExits(account);
                }
                if (goes > 0) InMoney(goes, goesPays, goesBrings, false);
            }
            TidyLoan(account);

            void Drop(PlayerOrder order)
            {
                Cancel(account, order.Number);
                Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, listing, order.Value, order));
            }

            void InMoney(long shares, Money pays, Money counts, bool coming)
            {
                // Somebody who pushed the last price themselves is paid at the one from before.
                Money worth = Exchange.Cost(_exchange.FairPrice(listing, coming), shares);
                MoveMoney(account, coming ? worth - pays : pays - worth);
                Settled(account, listing, coming ? worth - counts : counts - worth);
                account.OptionHistory[account.OptionHistory.Count - 1].InMoney = true;
            }
        }

        private void Tell(BrokerAccount account, OptionAct act, OptionSeries series, long contracts, Money paid, Money gain)
        {
            OptionRecord record = Write(account, act, series, contracts, paid, gain);
            Events.Add(new BrokerEvent(account, BrokerEventKind.OptionsEnded, series.Listing, gain, record: record));
        }

        /// <summary>A gain or loss that was paid in money when options were used.</summary>
        private void Settled(BrokerAccount account, int listing, Money gain)
        {
            account.GainsTaken += gain;
            account.OptionHistory[account.OptionHistory.Count - 1].Gain += gain;
            if (gain != Money.Zero) Events.Add(new BrokerEvent(account, BrokerEventKind.ShortTermGain, listing, gain));
        }

        /// <summary>Shares from the professionals to the account, or back if below zero. The money has moved already.</summary>
        private void Deliver(BrokerAccount account, int listing, long shares, Money value)
        {
            _exchange.Deliver(listing, Maker(), account.Trader, shares);
            Money gain = ChangeLots(account, listing, shares, value);
            account.GainsTaken += gain;
            account.History.Add(new TradeRecord { Date = _today, Hour = _hour, Listing = listing, Side = shares > 0 ? TradeSide.Buy : TradeSide.Sell, Shares = Math.Abs(shares), Value = value, Gain = gain });
            if (account.History.Count > HistoryKept) account.History.RemoveAt(0);
        }

        /// <summary>Ends all options on a share early, in money: at what they are worth, or if the share itself ends, at what using them brings.</summary>
        /// <param name="ends">What each share is paid out at, or null if the share goes on.</param>
        public void PayOutOptions(int listing, long? ends)
        {
            foreach (BrokerAccount account in _accounts)
            {
                DropOptionOrders(account, listing);
                foreach (OptionPosition item in account.Options.ToArray())
                {
                    if (item.Series.Listing != listing) continue;
                    bool owned = item.Contracts > 0;
                    long each = ends is long price ? OptionMath.UsedNow(item.Series.Call, price, item.Series.Strike) : QuoteFor(item.Series, owned).Value;
                    Money value = Exchange.Cost(each, Math.Abs(item.Contracts) * OptionChain.SharesEach), gain = owned ? value - item.Cost : item.Cost - value;
                    MoveMoney(account, owned ? value : -value);
                    CountGain(account, item, gain);
                    account.Options.Remove(item);
                    Tell(account, OptionAct.PaidOut, item.Series, item.Contracts, owned ? -value : value, gain);
                }
                TidyLoan(account);
            }
        }

        private void SplitOptions(BrokerAccount account, int listing, int parts)
        {
            DropOptionOrders(account, listing);
            foreach (OptionPosition item in account.Options)
            {
                if (item.Series.Listing != listing) continue;
                item.Series = Smaller(item.Series);
                item.Contracts *= parts;
            }
            foreach (OptionRecord record in account.OptionHistory)
            {
                if (record.Series.Listing != listing) continue;
                record.Series = Smaller(record.Series);
                record.Contracts *= parts;
            }

            OptionSeries Smaller(OptionSeries series) => new OptionSeries(series.Listing, series.Call, Math.Max(1, series.Strike / parts), series.LastDay);
        }
    }
}
