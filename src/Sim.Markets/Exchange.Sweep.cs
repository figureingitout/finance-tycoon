using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>What one order of a player did to a price.</summary>
    public readonly struct PushedPrice
    {
        public int Listing { get; }
        public int Trader { get; }
        public bool Buying { get; }
        public long Shares { get; }
        public long Before { get; }
        public long After { get; }

        public PushedPrice(int listing, int trader, bool buying, long shares, long before, long after) => (Listing, Trader, Buying, Shares, Before, After) = (listing, trader, buying, shares, before, after);
    }

    /// <summary>Why a share cannot be traded right now.</summary>
    public enum HaltKind
    {
        None = 0,

        /// <summary>The exchange stopped trading for an hour, because the price moved too far too fast.</summary>
        Pause = 1,

        /// <summary>The market regulator stopped trading for days, because somebody's own orders pushed the price very far.</summary>
        Suspension = 2,

        /// <summary>A company that has just sold its first shares. They trade from the next opening bell.</summary>
        NotOpenYet = 3,
    }

    /// <summary>Shares that somebody would only part with, or take, at a price further away. They never show in the order book.</summary>
    public readonly struct HiddenOffer
    {
        public readonly int Trader;
        public readonly long Shares;

        public HiddenOffer(int trader, long shares)
        {
            Trader = trader;
            Shares = shares;
        }
    }

    /// <summary>What an order would do if it went out now.</summary>
    public readonly struct SweepPlan
    {
        /// <summary>How much would trade. Less than asked when the money runs out or nobody is left on the other side.</summary>
        public readonly long Shares;
        public readonly Money Value;

        /// <summary>The price of the last share, which is where it leaves the market.</summary>
        public readonly long LastPrice;

        internal SweepPlan(long shares, Money value, long lastPrice)
        {
            Shares = shares;
            Value = value;
            LastPrice = lastPrice;
        }
    }

    /// <summary>
    /// Orders of players, which may be far larger than what is on offer. They first take everything in the order book.
    /// Then the price moves on step by step, and at each step some more owners are ready to sell, or buyers to buy.
    /// </summary>
    public sealed partial class Exchange
    {
        /// <summary>Prices never move further than this many times, or to this part, with one order.</summary>
        private const int FurthestTimes = 20;
        private const int EmptySteps = 25;

        /// <summary>What a player's own orders still count for in <see cref="Listing.Push"/> a day later.</summary>
        private static readonly Fix PushStays = Fix.Ratio(8, 10);
        private static readonly Fix PushCounts = Fix.Ratio(1, 100), PushForgotten = Fix.Ratio(5, 1000);

        /// <summary>Told after every order of a player that moved a price. Only for looking on: nothing in the game may depend on it.</summary>
        public Action<PushedPrice>? Pushed;

        /// <summary>Asks who else would sell (or buy) on the way from one price to the next one further away. Set by whoever runs the AI traders.</summary>
        public Action<int, bool, long, long, List<HiddenOffer>>? AskOthers;

        /// <summary>
        /// How far the first prices are apart, as a part of the price. Further away they are a twentieth of the way so far apart, so a
        /// small order moves a price only a little, and a very large one still needs few steps.
        /// </summary>
        public Func<int, Fix>? StepAway;

        private readonly List<HiddenOffer> _hidden = new List<HiddenOffer>();
        private readonly List<(int Trader, long Price, long Shares)> _called = new List<(int Trader, long Price, long Shares)>();
        private readonly List<(int Trader, long Used)> _used = new List<(int Trader, long Used)>();

        /// <summary>Works out what an order would do, without doing it.</summary>
        /// <param name="limit">The worst price, or 0 for any price.</param>
        /// <param name="budget">For buyers of things that are paid for in full, the most they can pay.</param>
        public SweepPlan Plan(int listing, int trader, bool buy, long limit, long shares, Money? budget = null)
        {
            Listing book = _listings[listing];
            _called.Clear();
            _used.Clear();
            BookSide side = buy ? book.Sells : book.Buys;
            long start = book.Last;
            if (buy && book.Buys.Count > 0) start = Math.Max(start, book.Buys[0].Price);
            if (!buy && book.Sells.Count > 0) start = Math.Min(start, book.Sells[0].Price);
            long worst = buy ? Math.Min(HighestPrice, start > HighestPrice / FurthestTimes ? HighestPrice : start * FurthestTimes) : RoundPrice(book, start / FurthestTimes);
            if (limit > 0) worst = buy ? Math.Min(worst, limit) : Math.Max(worst, limit);

            long left = shares, last = 0;
            Money value = Money.Zero;
            int next = 0, empty = 0;
            bool more = true;
            Fix away = StepAway?.Invoke(listing) ?? Fix.Ratio(1, 100);
            for (long price = start, from = start; ; )
            {
                // Everything in the book up to this price comes first, then whoever is ready to deal at it.
                long reach = buy ? Math.Min(price, worst) : Math.Max(price, worst);
                for (; more && next < side.Count && left > 0 && (buy ? side[next].Price <= reach : side[next].Price >= reach); next++)
                {
                    if (side[next].Trader != trader) more = Take(side[next].Price, side[next].Shares);
                }
                if (!more || left == 0 || reach != price) break;
                if (price != start)
                {
                    _hidden.Clear();
                    AskOthers?.Invoke(listing, buy, from, price, _hidden);
                    empty++;
                    foreach (HiddenOffer offer in _hidden)
                    {
                        long part = Math.Min(Math.Min(offer.Shares, Ready(book, listing, buy, offer.Trader, price) - UsedBy(offer.Trader)), left), before = left;
                        if (part <= 0) continue;
                        empty = 0;
                        more = Take(price, part);
                        if (before > left)
                        {
                            _called.Add((offer.Trader, price, before - left));
                            Use(offer.Trader, before - left);
                        }
                        if (!more || left == 0) break;
                    }
                    if (!more || left == 0 || (empty >= EmptySteps && next >= side.Count)) break;
                }
                from = price;
                long step = Math.Max(WideMath.MulDiv(price, away.Raw, Fix.Scale), Math.Abs(price - start) / 20);
                price = buy ? Math.Max(price + StepOf(book, price), RoundPrice(book, price + step)) : Math.Min(price - StepOf(book, price - 1), RoundPrice(book, price - step));
            }
            return new SweepPlan(shares - left, value, last);

            bool Take(long at, long many)
            {
                long part = Math.Min(many, left);
                if (budget is Money most && book.Terms == null) part = Math.Min(part, Affordable(most - value, at));
                if (part <= 0) return false;
                value += Cost(at, part) * Fix.FromInt(book.Terms?.Size ?? 1);
                left -= part;
                last = at;
                return part == Math.Min(many, left + part);
            }
        }

        /// <summary>What an AI trader could still deliver or pay for at this price.</summary>
        private long Ready(Listing book, int listing, bool buy, int trader, long price)
        {
            if (book.Terms != null) return MostShares;
            Trader who = _traders[trader];
            if (buy) return who.MayShort ? MostShares : Math.Max(0, who.Shares[listing]);
            return Math.Max(0, Affordable(CashOf(trader), price));
        }

        private long UsedBy(int trader)
        {
            foreach ((int who, long used) in _used)
            {
                if (who == trader) return used;
            }
            return 0;
        }

        private void Use(int trader, long shares)
        {
            for (int i = 0; i < _used.Count; i++)
            {
                if (_used[i].Trader != trader) continue;
                _used[i] = (trader, _used[i].Used + shares);
                return;
            }
            _used.Add((trader, shares));
        }

        /// <summary>
        /// Sends a player's order, however large. Returns its number in the book, where whatever is left waits if it may.
        /// </summary>
        /// <param name="limit">The worst price, or 0 for any price.</param>
        public long Sweep(int listing, int trader, bool buy, long limit, long shares, Money? budget, bool lasting, bool keep)
        {
            Listing book = _listings[listing];
            if (!_open || book.IsHalted) return keep ? Place(listing, trader, buy, limit, shares, lasting) : 0;
            SweepPlan plan = Plan(listing, trader, buy, limit, shares, budget);
            if (plan.Shares == 0) return keep ? Place(listing, trader, buy, limit, shares, lasting) : 0;

            long before = book.Last;
            var hidden = new List<long>(_called.Count);
            foreach ((int other, long price, long part) in _called) hidden.Add(Place(listing, other, !buy, price, part));
            long order = Place(listing, trader, buy, keep ? limit : plan.LastPrice, keep ? shares : plan.Shares, lasting, keep);
            foreach (long id in hidden)
            {
                if (id != 0) Cancel(listing, id);
            }
            CountPush(book, before);
            CalmDown(book, before);
            if (book.Last != before) Pushed?.Invoke(new PushedPrice(listing, trader, buy, plan.Shares, before, book.Last));
            return order;
        }

        /// <summary>
        /// Part of what one large order does to a price is only that few people are ready at that moment. Makers know that, and
        /// quote a little on the way back. Without it, somebody could push a price with one order and get out little by little
        /// at what they had made of it.
        /// </summary>
        private static void CalmDown(Listing book, long before)
        {
            long most = book.Last - (book.Last - before) / PartThatPasses;
            if (book.Last > before ? book.Steady > most : book.Steady < most) book.Steady = most;
        }

        /// <summary>One part in this many.</summary>
        private const int PartThatPasses = 3;

        // ---- What players' own orders did to a price -------------------------------------------------------

        /// <summary>Keeps count of how far players' own orders have moved a price lately.</summary>
        private static void CountPush(Listing book, long before)
        {
            if (book.Last == before) return;
            Fix moved = Fix.Ratio(book.Last - before, before);
            if (book.Push == Fix.Zero) book.PushedFrom = before;
            book.Push = Fix.Clamp((Fix.One + book.Push) * (Fix.One + moved) - Fix.One, -Fix.One, Fix.FromInt(1_000));
        }

        /// <summary>True if players' own orders pushed the price, and another one that way would bring it back.</summary>
        public bool Undoes(int listing, bool buy) => buy ? _listings[listing].Push <= -PushForgotten : _listings[listing].Push >= PushForgotten;

        private static void TidyPush(Listing book)
        {
            bool over = book.Push > -PushForgotten && book.Push < PushForgotten;

            // Back where it started, or on the other side: the push has undone itself.
            if (book.Push > Fix.Zero ? book.Last <= book.PushedFrom : book.Last >= book.PushedFrom) over = true;
            if (!over) return;
            book.Push = Fix.Zero;
            book.PushedFrom = 0;
        }

        /// <summary>
        /// The last price, unless players' own orders pushed it there. Then it is the price from before, until the new one
        /// has held for a while. Lenders and anyone who counts money use this one, so nobody gets richer by paying more.
        /// </summary>
        /// <param name="low">True for the lower of the two, for things that are owned. False for what is owed.</param>
        public long FairPrice(int listing, bool low = true)
        {
            Listing book = _listings[listing];
            if (book.PushedFrom == 0 || (book.Push < PushCounts && book.Push > -PushCounts)) return book.Last;
            return low ? Math.Min(book.Last, book.PushedFrom) : Math.Max(book.Last, book.PushedFrom);
        }

        // ---- Halts -----------------------------------------------------------------------------------------

        /// <summary>Stops trading until a minute, counted from the first day of the calendar. Orders can still gather.</summary>
        public void Halt(int listing, HaltKind kind, long until)
        {
            Listing book = _listings[listing];
            book.Halted = kind;
            book.HaltedUntil = until;
            DropCrowdOrders(listing);
        }

        public void EndHalt(int listing)
        {
            _listings[listing].Halted = HaltKind.None;
            _listings[listing].HaltedUntil = 0;
        }

        /// <summary>From here on <see cref="Listing.HourStart"/> measures how far a price has moved.</summary>
        public void StartHour()
        {
            foreach (Listing book in _listings) book.HourStart = book.Last;
        }

        public void StartHour(int listing) => _listings[listing].HourStart = _listings[listing].Last;
    }
}
