using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.Markets
{
    /// <summary>One thing traded on the exchange: a company's shares, a fund or a bond.</summary>
    public sealed class Listing
    {
        internal readonly BookSide Buys = new BookSide(true);
        internal readonly BookSide Sells = new BookSide(false);

        /// <summary>The price of the newest trade, in ten-thousandths of a dollar.</summary>
        public long Last { get; internal set; }

        /// <summary>What today's change is measured from: the last closing bell before today.</summary>
        public long PreviousClose { get; internal set; }

        /// <summary>The price at the newest closing bell.</summary>
        public long Close { get; internal set; }

        /// <summary>An average of recent trades weighted by size, so that a tiny trade cannot drag it along.</summary>
        public long Steady { get; internal set; }

        /// <summary>The average closing price over about 100 trading days.</summary>
        public long Average { get; internal set; }

        /// <summary>Shares traded in a normal day.</summary>
        public long NormalVolume { get; internal set; }
        public long VolumeToday { get; internal set; }

        /// <summary>All positions added together, with shares sold short counted below zero.</summary>
        public long Shares { get; internal set; }

        /// <summary>Shares borrowed and sold by people betting on a fall.</summary>
        public long Shorted { get; internal set; }

        /// <summary>How many times harder than an ordinary share it swings by design. Loans against it are smaller to match.</summary>
        public int Weight { get; internal set; } = 1;
        public CandleSeries Candles { get; } = new CandleSeries();

        /// <summary>
        /// True for things that trade day and night, every day. Their day ends at midnight, and their prices move in hundredths
        /// of a cent at any price.
        /// </summary>
        public bool NeverCloses { get; internal set; }

        /// <summary>The price when this hour began, or when trading last opened at one price. A move too far from it brings a pause.</summary>
        public long HourStart { get; internal set; }

        /// <summary>Trading is stopped until this minute, counted from the first day of the calendar, or 0.</summary>
        public HaltKind Halted { get; internal set; }
        public long HaltedUntil { get; internal set; }
        public bool IsHalted => Halted != HaltKind.None;

        /// <summary>How far players' own orders have moved the price lately, as a part of it. It fades over about two weeks.</summary>
        public Fix Push { get; internal set; }

        /// <summary>The price before that began, or 0.</summary>
        public long PushedFrom { get; internal set; }

        /// <summary>Set for futures and currencies, and null for things that are paid for in full. Not saved: whoever lists contracts sets it again after loading.</summary>
        public ContractTerms? Terms { get; internal set; }

        public int BuyOrders => Buys.Count;
        public int SellOrders => Sells.Count;
        public BookOrder BuyAt(int index) => Buys[index];
        public BookOrder SellAt(int index) => Sells[index];

        internal void Sync(StateSync s)
        {
            Last = s.Value("last", Last);
            PreviousClose = s.Value("previous_close", PreviousClose);
            Close = s.Value("close", Close);
            Steady = s.Value("steady", Steady);
            Average = s.Value("average", Average);
            NormalVolume = s.Value("normal_volume", NormalVolume);
            VolumeToday = s.Value("volume_today", VolumeToday);
            Shares = s.Value("shares", Shares);
            Shorted = s.Value("shorted", Shorted);
            Weight = s.Value("weight", Weight);
            NeverCloses = Candles.AroundTheClock = s.Value("never_closes", NeverCloses);
            HourStart = s.Value("hour_start", HourStart);
            Halted = (HaltKind)s.Value("halted", (int)Halted);
            HaltedUntil = s.Value("halted_until", HaltedUntil);
            Push = s.Value("push", Push);
            PushedFrom = s.Value("pushed_from", PushedFrom);
            Buys.Sync(s, "buys");
            Sells.Sync(s, "sells");
            s.Group("candles", Candles.Sync);
        }
    }

    /// <summary>
    /// The terms of something traded on a deposit. No money changes hands when it trades. Gains and losses are paid in
    /// cash later, measured from the mark.
    /// </summary>
    public sealed class ContractTerms
    {
        public ContractTerms(int size, long step, Fix toOpen, Fix toKeep, long mark)
        {
            Size = size;
            Step = step;
            ToOpen = toOpen;
            ToKeep = toKeep;
            Mark = mark;
        }

        /// <summary>One contract is worth this many times its price.</summary>
        public int Size { get; }

        /// <summary>Prices move in steps of this many ten-thousandths of a dollar.</summary>
        public long Step { get; }

        /// <summary>The part of its value that a new position needs, and what must stay.</summary>
        public Fix ToOpen { get; }
        public Fix ToKeep { get; }

        /// <summary>The price that gains and losses are counted at. One odd trade cannot move it.</summary>
        public long Mark { get; internal set; }
    }

    /// <summary>What can happen to everyone who holds a share.</summary>
    public enum HolderChange
    {
        Dividend,

        /// <summary>Each share became several.</summary>
        Split,

        /// <summary>Several became one. What did not make a whole new share was paid out.</summary>
        Merged,

        /// <summary>Everyone sold a part of what they had, or all of it, at one price.</summary>
        Paid,
    }

    /// <summary>Anyone who can own shares.</summary>
    public sealed class Trader
    {
        public ActorId Actor { get; internal set; }

        /// <summary>Where the money for shares comes from and goes to.</summary>
        public AccountId Cash { get; internal set; }

        /// <summary>True for market makers and margin accounts, which may sell shares they have borrowed.</summary>
        public bool MayShort { get; internal set; }

        /// <summary>Shares held by listing. Below zero means sold short.</summary>
        internal long[] Shares = Array.Empty<long>();

        public long SharesOf(int listing) => Shares[listing];
    }

    /// <summary>One match between two orders.</summary>
    public readonly struct Fill
    {
        public readonly int Listing;
        public readonly long BuyOrder;
        public readonly long SellOrder;
        public readonly int Buyer;
        public readonly int Seller;
        public readonly long Price;
        public readonly long Shares;
        public readonly int Size;

        public Fill(int listing, long buyOrder, long sellOrder, int buyer, int seller, long price, long shares, int size = 1)
        {
            Size = size;
            Listing = listing;
            BuyOrder = buyOrder;
            SellOrder = sellOrder;
            Buyer = buyer;
            Seller = seller;
            Price = price;
            Shares = shares;
        }

        public Money Value => Exchange.Cost(Price, Shares) * Fix.FromInt(Size);
    }

    /// <summary>
    /// The stock exchange. It keeps one order book for each share, matches buyers with sellers, and moves money and
    /// shares together. Prices exist only because trades happen here.
    /// </summary>
    public sealed partial class Exchange
    {
        /// <summary>Prices move in whole cents.</summary>
        public const long Tick = 100;

        /// <summary>Below this price, one dollar, a price moves in hundredths of a cent. Otherwise one cent would be a big part of a penny stock.</summary>
        public const long FinerBelow = 10_000;

        /// <summary>The highest price an order can name, $10 million a share.</summary>
        public const long HighestPrice = 100_000_000_000;
        public const long MostShares = 1_000_000_000_000;

        private readonly LedgerBook _ledger;
        private readonly List<Listing> _listings = new List<Listing>();
        private readonly List<Trader> _traders = new List<Trader>();
        private long _lastOrder;
        private GameDate _today;
        private int _hour;
        private int _minute;
        private Fix _pace = Fix.One;
        private bool _open;

        public Exchange(LedgerBook ledger) { _ledger = ledger; }

        public IReadOnlyList<Listing> Listings => _listings;
        public IReadOnlyList<Trader> Traders => _traders;

        /// <summary>True when orders match as soon as they arrive. It is only ever false for the moment of an auction.</summary>
        public bool IsOpen => _open;

        /// <summary>Called for each fill of a trader who wants to know, before the money moves. False if the buyer cannot pay after all.</summary>
        public Func<Fill, bool>? BeforeFill;
        public Action<Fill>? AfterFill;

        /// <summary>
        /// How many trades fell through since the game was opened because nobody paid. Always 0 unless something is broken: the
        /// order is withdrawn then, so that one bad trade can never hold up the whole market. Game reports show it.
        /// </summary>
        public long Unpaid { get; private set; }

        /// <summary>The first trader whose fills are reported. AI traders come before it and look after themselves.</summary>
        public int ReportFrom = int.MaxValue;

        public static Money Cost(long price, long shares) => Money.FromCents(price % Tick == 0 ? checked(price / Tick * shares) : WideMath.MulDiv(price, shares, Tick));

        /// <summary>How many shares this money pays for.</summary>
        public static long Affordable(Money cash, long price)
        {
            if (price % Tick == 0) return cash.Cents / (price / Tick);
            if (cash.Cents <= 0) return 0;
            long shares = WideMath.MulDiv(cash.Cents, Tick, price);
            return Cost(price, shares) > cash ? shares - 1 : shares;
        }

        /// <summary>The smallest move of a share at some price.</summary>
        public static long StepAt(long price) => price < FinerBelow ? 1 : Tick;
        public static long RoundPrice(long price) => price < FinerBelow ? Math.Max(Tick, price) : (price + Tick / 2) / Tick * Tick;

        public int AddListing(long price, long normalVolume, int weight = 1)
        {
            price = RoundPrice(price);
            _listings.Add(new Listing { Last = price, PreviousClose = price, Close = price, Steady = price, Average = price, HourStart = price, NormalVolume = Math.Max(1, normalVolume), Weight = weight });
            foreach (Trader trader in _traders) Array.Resize(ref trader.Shares, _listings.Count);
            return _listings.Count - 1;
        }

        /// <summary>Lists something that trades day and night.</summary>
        public int AddAlwaysOpen(long price, long normalVolume, int weight)
        {
            int listing = AddListing(price, normalVolume, weight);
            Listing book = _listings[listing];
            book.NeverCloses = book.Candles.AroundTheClock = true;
            book.Last = book.PreviousClose = book.Close = book.Steady = book.Average = book.HourStart = RoundPrice(book, price);
            return listing;
        }

        /// <summary>Lists something that trades on a deposit. Nobody is given any, because every buyer is matched by a seller.</summary>
        public int AddContract(long price, long normalVolume, ContractTerms terms)
        {
            int listing = AddListing(price, normalVolume);
            Listing book = _listings[listing];
            book.Terms = terms;
            book.Last = book.PreviousClose = book.Close = book.Steady = book.Average = book.HourStart = RoundPrice(book, price);
            return listing;
        }

        /// <summary>After loading a save.</summary>
        public void SetTerms(int listing, ContractTerms terms) => _listings[listing].Terms = terms;
        public void SetMark(int listing, long price) => _listings[listing].Terms!.Mark = RoundPrice(_listings[listing], price);

        /// <summary>The smallest move of a price now: a cent, a hundredth of a cent below one dollar, or a future's own step.</summary>
        public long StepOf(int listing) => StepOf(_listings[listing], _listings[listing].Last);

        /// <summary>The smallest move at a price that an order names.</summary>
        public long StepOf(int listing, long price) => StepOf(_listings[listing], price);
        private static long StepOf(Listing book, long price) => book.Terms?.Step ?? (book.NeverCloses ? 1 : StepAt(price));
        private static long RoundPrice(Listing book, long price) => book.Terms != null ? RoundTo(book.Terms.Step, price) : book.NeverCloses ? Math.Max(Tick, price) : RoundPrice(price);
        public static long RoundTo(long step, long price) => Math.Max(step, (price + step / 2) / step * step);

        /// <summary>The nearest price that can be traded at and is no worse for whoever sends the order.</summary>
        public long Fit(int listing, bool buy, long price)
        {
            long step = StepOf(listing, price);
            return Math.Max(IsContract(listing) ? step : Tick, (buy ? price : price + step - 1) / step * step);
        }
        public bool IsContract(int listing) => _listings[listing].Terms != null;

        /// <summary>What players hold together, with contracts sold short counted below zero.</summary>
        public long HeldByPlayers(int listing)
        {
            long held = 0;
            for (int i = ReportFrom; i < _traders.Count; i++) if (i != OptionMaker) held += _traders[i].Shares[listing];
            return held;
        }

        /// <summary>A contract's last day is over. The caller has already paid out every gain and loss.</summary>
        public void EndContract(int listing)
        {
            Listing book = _listings[listing];
            DropOrders(book);
            foreach (Trader trader in _traders) trader.Shares[listing] = 0;
            book.Shares = book.Shorted = book.VolumeToday = 0;
            book.Halted = HaltKind.None;
            book.HaltedUntil = 0;
        }

        /// <summary>The next future takes the place of one that ended, and keeps its chart.</summary>
        public void RollContract(int listing, long price)
        {
            Listing book = _listings[listing];
            price = RoundPrice(book, price);
            book.Candles.Roll(book.Last, price);
            book.Average = Math.Max(Tick, WideMath.MulDiv(book.Average, price, book.Last));
            book.Last = book.PreviousClose = book.Close = book.Steady = book.HourStart = price;
            book.Push = Fix.Zero;
            book.PushedFrom = 0;
        }

        /// <summary>Tells whoever keeps shares for many people what happened to all holders of a share, after it happened.</summary>
        public Action<HolderChange, int, int>? ForHolders;

        /// <summary>Makes places for new traders before one that is there already. Everyone from that place on moves up.</summary>
        public void MakeRoom(int at, int count)
        {
            var places = new Trader[count];
            for (int i = 0; i < count; i++) places[i] = new Trader { Shares = new long[_listings.Count] };
            _traders.InsertRange(at, places);
            foreach (Listing book in _listings)
            {
                for (int i = 0; i < book.Buys.Count; i++) if (book.Buys[i].Trader >= at) book.Buys[i].Trader += count;
                for (int i = 0; i < book.Sells.Count; i++) if (book.Sells[i].Trader >= at) book.Sells[i].Trader += count;
            }
            if (Keeper >= at) Keeper += count;
            if (ReportFrom != int.MaxValue && ReportFrom >= at) ReportFrom += count;
        }

        /// <summary>Someone takes a place that was made for them.</summary>
        public void TakePlace(int trader, ActorId actor, AccountId cash, bool mayShort)
        {
            _traders[trader].Actor = actor;
            _traders[trader].Cash = cash;
            _traders[trader].MayShort = mayShort;
        }

        public int AddTrader(ActorId actor, AccountId cash, bool mayShort)
        {
            _traders.Add(new Trader { Actor = actor, Cash = cash, MayShort = mayShort, Shares = new long[_listings.Count] });
            return _traders.Count - 1;
        }

        public void SetMayShort(int trader, bool allowed) => _traders[trader].MayShort = allowed;
        public void SetNormalVolume(int listing, long shares) => _listings[listing].NormalVolume = Math.Max(1, shares);

        /// <summary>One trader acts for every company that buys back its own shares, each time with that company's money.</summary>
        public void SetCash(int trader, AccountId cash) => _traders[trader].Cash = cash;

        /// <summary>A trader that only holds shares for a while and does not trade like the others, or -1.</summary>
        public int Keeper = -1;

        /// <summary>The trader who takes the other side of all options, or -1. It comes after the players, but is none of them.</summary>
        public int OptionMaker = -1;

        /// <summary>Halfway between the best offers of both sides, or the last price if one of them is missing.</summary>
        public long Middle(int listing)
        {
            Listing book = _listings[listing];
            return book.Buys.Count == 0 || book.Sells.Count == 0 ? book.Last : (book.Buys[0].Price + book.Sells[0].Price) / 2;
        }

        /// <summary>Shares that players do not hold. AI traders share out these among themselves, and do not try to win back the rest.</summary>
        public long SharesAround(int listing)
        {
            long shares = _listings[listing].Shares;
            for (int i = ReportFrom; i < _traders.Count; i++) shares -= Math.Max(0, _traders[i].Shares[listing]);
            if (Keeper >= 0 && Keeper < ReportFrom) shares -= _traders[Keeper].Shares[listing];
            return shares;
        }

        /// <summary>Sets the 100-day average when a market opens with a past.</summary>
        public void SetAverage(int listing, long price) => _listings[listing].Average = Math.Max(Tick, price);

        /// <summary>Hands out shares when a company first lists.</summary>
        public void Issue(int listing, int trader, long shares)
        {
            if (shares <= 0) return;
            _traders[trader].Shares[listing] += shares;
            _listings[listing].Shares += shares;
        }

        /// <summary>Takes shares from someone who sells them outside the daily trade. The caller hands them to others.</summary>
        public void TakeBack(int listing, int trader, long shares)
        {
            if (shares <= 0 || shares > _traders[trader].Shares[listing]) throw new ArgumentOutOfRangeException(nameof(shares));
            CancelAll(listing, trader);
            _traders[trader].Shares[listing] -= shares;
            _listings[listing].Shares -= shares;
        }

        /// <summary>
        /// Everyone but the players sells the same part of what they own to one buyer, at one price. Returns how many
        /// shares changed hands, which can be a few less than asked because nobody sells part of a share.
        /// </summary>
        public long BuyFromAll(int listing, int buyer, long shares, long price)
        {
            long all = 0, bought = 0;
            for (int t = 0; t < ReportFrom && t < _traders.Count; t++)
            {
                CancelAll(listing, t);
                if (t != Keeper) all += Math.Max(0, _traders[t].Shares[listing]);
            }
            if (shares <= 0 || shares > all) throw new ArgumentOutOfRangeException(nameof(shares));
            for (int t = 0; t < ReportFrom && t < _traders.Count; t++)
            {
                long part = WideMath.MulDiv(Math.Max(0, _traders[t].Shares[listing]), shares, all);
                if (part == 0 || t == Keeper) continue;
                if (_ledger.Transfer(_traders[buyer].Cash, _traders[t].Cash, Cost(price, part)) != TransferOutcome.Done) throw new InvalidOperationException("The shares could not be paid for.");
                _traders[t].Shares[listing] -= part;
                bought += part;
            }
            _listings[listing].Shorted += ShortChange(_traders[buyer].Shares[listing], bought);
            _traders[buyer].Shares[listing] += bought;
            ForHolders?.Invoke(HolderChange.Paid, listing, 0);
            return bought;
        }

        /// <summary>Removes shares a company has bought back.</summary>
        public void Retire(int listing, int trader, long shares)
        {
            if (shares <= 0 || shares > _traders[trader].Shares[listing]) throw new ArgumentOutOfRangeException(nameof(shares));
            _traders[trader].Shares[listing] -= shares;
            _listings[listing].Shares -= shares;
        }

        /// <summary>Makes new units of a fund for a trader, or takes units back if the number is below zero. The caller moves the money.</summary>
        public void Create(int listing, int trader, long units)
        {
            Listing book = _listings[listing];
            long[] held = _traders[trader].Shares;
            if (book.Shares + units <= 0) throw new ArgumentOutOfRangeException(nameof(units));
            book.Shorted += ShortChange(held[listing], units);
            held[listing] += units;
            book.Shares += units;
        }

        /// <summary>Moves units from one trader to another without a trade.</summary>
        public void Hand(int listing, int from, int to, long units)
        {
            if (units <= 0 || units > _traders[from].Shares[listing]) throw new ArgumentOutOfRangeException(nameof(units));
            CancelAll(listing, from);
            _traders[from].Shares[listing] -= units;
            _listings[listing].Shorted += ShortChange(_traders[to].Shares[listing], units);
            _traders[to].Shares[listing] += units;
        }

        /// <summary>Moves shares between two traders who may both owe shares, or back if the number is below zero.</summary>
        public void Deliver(int listing, int from, int to, long shares)
        {
            _listings[listing].Shorted += ShortChange(_traders[from].Shares[listing], -shares);
            _traders[from].Shares[listing] -= shares;
            _listings[listing].Shorted += ShortChange(_traders[to].Shares[listing], shares);
            _traders[to].Shares[listing] += shares;
        }

        public Money CashOf(int trader) => _ledger.Get(_traders[trader].Cash).Balance;

        // ---- Orders ----------------------------------------------------------------------------------------

        /// <summary>
        /// Sends an order. While the market is open it trades at once with whoever offers a price at least as good, and
        /// whatever is left waits in the book. Returns the order's number, or 0 if it could not be accepted.
        /// </summary>
        /// <param name="keep">False to drop whatever does not trade at once.</param>
        public long Place(int listing, int trader, bool buy, long price, long shares, bool lasting = false, bool keep = true)
        {
            if (shares <= 0 || shares > MostShares || price < Tick || price > HighestPrice || price % StepOf(listing, price) != 0) return 0;
            Trader who = _traders[trader];
            if (!buy && !who.MayShort && _listings[listing].Terms == null)
            {
                shares = Math.Min(shares, who.Shares[listing]);
                if (shares <= 0) return 0;
            }
            var order = new BookOrder { Id = ++_lastOrder, Trader = trader, Price = price, Shares = shares, Lasting = lasting };
            Listing book = _listings[listing];
            bool trades = _open && !book.IsHalted;
            if (trades) Match(listing, book, ref order, buy);
            if (order.Shares > 0 && (keep || !trades)) (buy ? book.Buys : book.Sells).Add(order);
            return order.Id;
        }

        private void Match(int index, Listing book, ref BookOrder order, bool buy)
        {
            BookSide others = buy ? book.Sells : book.Buys;
            while (order.Shares > 0 && others.Count > 0)
            {
                ref BookOrder best = ref others[0];
                if (buy ? best.Price > order.Price : best.Price < order.Price) return;

                // Nobody trades with themselves. The older order gives way.
                if (best.Trader == order.Trader)
                {
                    others.RemoveFirst();
                    continue;
                }
                long shares = Math.Min(order.Shares, best.Shares);
                long price = best.Price;
                shares = buy ? CanSettle(index, order.Trader, best.Trader, price, shares, out bool buyerShort)
                    : CanSettle(index, best.Trader, order.Trader, price, shares, out buyerShort);
                if (shares <= 0)
                {
                    // One of the two can no longer pay or deliver. That order is withdrawn.
                    if (buyerShort == buy)
                    {
                        order.Shares = 0;
                        return;
                    }
                    others.RemoveFirst();
                    continue;
                }
                if (!Settle(index, buy ? order.Id : best.Id, buy ? best.Id : order.Id, buy ? order.Trader : best.Trader, buy ? best.Trader : order.Trader, price, shares))
                {
                    if (buy)
                    {
                        order.Shares = 0;
                        return;
                    }
                    others.RemoveFirst();
                    continue;
                }
                order.Shares -= shares;
                best.Shares -= shares;
                if (best.Shares == 0) others.RemoveFirst();
            }
        }

        /// <summary>How many shares both sides can really pay for and deliver.</summary>
        private long CanSettle(int listing, int buyer, int seller, long price, long shares, out bool buyerShort)
        {
            Trader from = _traders[seller];
            buyerShort = false;
            if (_listings[listing].Terms != null) return shares;
            if (!from.MayShort) shares = Math.Min(shares, from.Shares[listing]);
            if (shares <= 0 || buyer >= ReportFrom) return shares;
            long affordable = Affordable(CashOf(buyer), price);
            if (affordable >= shares) return shares;
            buyerShort = affordable <= 0;
            return Math.Max(0, affordable);
        }

        /// <summary>Two traders agreed on a price for a contract between themselves. It counts as a trade like any other.</summary>
        public void Cross(int listing, int buyer, int seller, long price, long shares)
        {
            if (!Settle(listing, Unlisted, Unlisted, buyer, seller, price, shares)) throw new InvalidOperationException("A trade that both sides agreed on could not be paid.");
        }

        /// <summary>The number of an order that never stood in the book.</summary>
        private const long Unlisted = -1;

        /// <summary>Moves the money and the shares. False, with nothing moved, if the buyer cannot pay.</summary>
        private bool Settle(int listing, long buyOrder, long sellOrder, int buyer, int seller, long price, long shares)
        {
            Trader to = _traders[buyer], from = _traders[seller];
            bool report = buyer >= ReportFrom || seller >= ReportFrom;
            ContractTerms? terms = _listings[listing].Terms;
            var fill = new Fill(listing, buyOrder, sellOrder, buyer, seller, price, shares, terms?.Size ?? 1);
            bool ready = !report || BeforeFill == null || BeforeFill(fill);
            if (!ready || (terms == null && _ledger.Transfer(to.Cash, from.Cash, Cost(price, shares)) != TransferOutcome.Done))
            {
                Unpaid++;
                return false;
            }
            Listing book = _listings[listing];
            book.Shorted += ShortChange(from.Shares[listing], -shares) + ShortChange(to.Shares[listing], shares);
            from.Shares[listing] -= shares;
            to.Shares[listing] += shares;

            book.Last = price;
            book.VolumeToday += shares;
            long hour = Math.Max(1, WideMath.MulDiv(book.NormalVolume, _pace.Raw, Fix.Scale * 8));
            book.Steady += WideMath.MulDiv(price - book.Steady, Math.Min(shares, hour), hour);
            book.Candles.Add(_today, _hour, _minute, price, shares);
            if (report) AfterFill?.Invoke(fill);
            return true;
        }

        private static long ShortChange(long before, long change) => Math.Max(0, -(before + change)) - Math.Max(0, -before);

        public bool Cancel(int listing, long order)
        {
            Listing book = _listings[listing];
            foreach (BookSide side in new[] { book.Buys, book.Sells })
            {
                int at = side.Find(order);
                if (at < 0) continue;
                side.RemoveAt(at);
                return true;
            }
            return false;
        }

        /// <summary>Withdraws everything one trader has waiting for one share.</summary>
        public void CancelAll(int listing, int trader)
        {
            Listing book = _listings[listing];
            book.Buys.RemoveOf(trader, trader + 1);
            book.Sells.RemoveOf(trader, trader + 1);
        }

        /// <summary>Shares still wanted by a waiting order, or 0 if it is gone.</summary>
        public long Remaining(int listing, long order)
        {
            Listing book = _listings[listing];
            int at = book.Buys.Find(order);
            if (at >= 0) return book.Buys[at].Shares;
            at = book.Sells.Find(order);
            return at >= 0 ? book.Sells[at].Shares : 0;
        }

        // ---- The trading day -------------------------------------------------------------------------------

        public void SetTime(GameDate today, int hour, int minute = 0)
        {
            _today = today;
            _hour = hour;
            _minute = minute;
        }

        public void SetMinute(int minute) => _minute = minute;

        /// <summary>How busy trading is now, compared with an average hour between the bells. In a quiet hour fewer shares make a price.</summary>
        public void SetPace(Fix pace) => _pace = pace;

        /// <summary>
        /// Matches everything that has gathered at one price for each share: the price at which most shares change
        /// hands. After that, orders match as they arrive.
        /// </summary>
        public void Open()
        {
            OpenPart(0, _listings.Count);
            FinishOpening();
        }

        /// <summary>Holds the auction for some listings, so that funds can open after the shares they are made of.</summary>
        public void OpenPart(int first, int count)
        {
            for (int i = first; i < first + count; i++) Auction(i, _listings[i]);
        }

        public void FinishOpening() => _open = true;

        /// <summary>From now on orders gather for an auction.</summary>
        public void BeginAuction() => _open = false;

        /// <summary>Withdraws what everyone but the players has waiting for one share, because the news made it out of date.</summary>
        public void DropCrowdOrders(int listing)
        {
            Listing book = _listings[listing];
            book.Buys.RemoveOf(0, ReportFrom);
            book.Sells.RemoveOf(0, ReportFrom);
        }

        /// <summary>Everyone but the players takes back orders that the news left on the wrong side of the price.</summary>
        public void DropStale(int listing, long price)
        {
            Listing book = _listings[listing];
            while (book.Buys.Count > 0 && book.Buys[0].Price > price && book.Buys[0].Trader < ReportFrom) book.Buys.RemoveFirst();
            while (book.Sells.Count > 0 && book.Sells[0].Price < price && book.Sells[0].Trader < ReportFrom) book.Sells.RemoveFirst();
        }

        /// <summary>News changed what something is worth, so recent trades count as if they had been made at the new price.</summary>
        public void MoveSteady(int listing, Fix by)
        {
            Listing book = _listings[listing];
            book.Steady = Math.Max(Tick, book.Steady + WideMath.MulDiv(book.Steady, by.Raw, Fix.Scale));
        }

        /// <summary>
        /// Brings the price that makers go by close to the last one. After weeks without trading it could be far off, and would
        /// drag the price back to where it was.
        /// </summary>
        public void KeepSteadyNear(int listing, Fix most)
        {
            Listing book = _listings[listing];
            long room = WideMath.MulDiv(book.Last, most.Raw, Fix.Scale);
            book.Steady = Math.Max(book.Last - room, Math.Min(book.Last + room, book.Steady));
        }

        private void Auction(int index, Listing book)
        {
            // Orders that turn out not to be good are dropped on the way, so buyers and sellers may be left who still
            // agree. They get another round. Each round trades or drops something, so this ends.
            for (long price = AuctionPrice(book); price != 0; price = AuctionPrice(book)) AuctionAt(index, book, price);
        }

        private void AuctionAt(int index, Listing book, long price)
        {
            while (book.Buys.Count > 0 && book.Sells.Count > 0)
            {
                ref BookOrder buy = ref book.Buys[0];
                ref BookOrder sell = ref book.Sells[0];
                if (buy.Price < price || sell.Price > price) return;
                if (buy.Trader == sell.Trader)
                {
                    if (buy.Id < sell.Id) book.Buys.RemoveFirst();
                    else book.Sells.RemoveFirst();
                    continue;
                }
                long shares = CanSettle(index, buy.Trader, sell.Trader, price, Math.Min(buy.Shares, sell.Shares), out bool buyerShort);
                if (shares <= 0)
                {
                    if (buyerShort) book.Buys.RemoveFirst();
                    else book.Sells.RemoveFirst();
                    continue;
                }
                if (!Settle(index, buy.Id, sell.Id, buy.Trader, sell.Trader, price, shares))
                {
                    book.Buys.RemoveFirst();
                    continue;
                }
                buy.Shares -= shares;
                sell.Shares -= shares;
                if (buy.Shares == 0) book.Buys.RemoveFirst();
                if (sell.Shares == 0) book.Sells.RemoveFirst();
            }
        }

        /// <summary>
        /// Walks both sides together until no buyer will pay what the next seller asks. Every price between the last
        /// pair trades the same number of shares, and the side with more left over decides which end is used.
        /// </summary>
        private static long AuctionPrice(Listing book)
        {
            int buy = 0, sell = 0;
            long buyLeft = book.Buys.Count > 0 ? book.Buys[0].Shares : 0, sellLeft = book.Sells.Count > 0 ? book.Sells[0].Shares : 0;
            long high = 0, low = 0;
            while (buy < book.Buys.Count && sell < book.Sells.Count && book.Buys[buy].Price >= book.Sells[sell].Price)
            {
                high = book.Buys[buy].Price;
                low = book.Sells[sell].Price;
                long shares = Math.Min(buyLeft, sellLeft);
                buyLeft -= shares;
                sellLeft -= shares;
                if (buyLeft == 0 && ++buy < book.Buys.Count) buyLeft = book.Buys[buy].Shares;
                if (sellLeft == 0 && ++sell < book.Sells.Count) sellLeft = book.Sells[sell].Shares;
            }
            if (high == 0) return 0;

            // The next buyer or seller in line narrows the range.
            if (buy < book.Buys.Count) low = Math.Max(low, Math.Min(high, book.Buys[buy].Price));
            if (sell < book.Sells.Count) high = Math.Min(high, Math.Max(low, book.Sells[sell].Price));
            return Math.Max(low, Math.Min(high, RoundPrice(book, low + (high - low) / 2)));
        }

        /// <summary>
        /// The closing bell. Trading goes on, but this price is the day's official one. Orders of AI traders were only for
        /// today, except those of market makers. The broker looks after the players' orders.
        /// </summary>
        /// <param name="makers">How many of the first traders are market makers.</param>
        public void Close(int makers = 0)
        {
            foreach (Listing book in _listings)
            {
                if (book.NeverCloses) continue;
                if (book.Terms == null)
                {
                    book.Buys.RemoveOf(makers, ReportFrom);
                    book.Sells.RemoveOf(makers, ReportFrom);
                }
                book.Average += (book.Last - book.Average) / 50;
                book.Close = book.Last;
            }
        }

        /// <summary>At midnight. Changes are measured from the newest closing bell from now on.</summary>
        public void StartDay()
        {
            foreach (Listing book in _listings)
            {
                if (book.NeverCloses)
                {
                    book.Average = Math.Max(Tick, book.Average + (book.Last - book.Average) / 50);
                    book.Close = book.Last;
                }
                book.PreviousClose = book.Close;
                book.VolumeToday = 0;
                if (book.PushedFrom == 0) continue;
                book.Push *= PushStays;
                TidyPush(book);
            }
        }

        // ---- Things companies do ---------------------------------------------------------------------------

        /// <summary>Pays a dividend to everyone who holds the share. People who are short pay it instead.</summary>
        /// <param name="perShare">In ten-thousandths of a dollar.</param>
        /// <param name="paidBy">Tells the caller what each reported trader got or owes.</param>
        public Money PayDividend(int listing, AccountId company, long perShare, Action<int, Money> paidBy)
        {
            Money total = Money.Zero;
            for (int i = 0; i < _traders.Count; i++)
            {
                Trader trader = _traders[i];
                long held = trader.Shares[listing];
                if (held == 0) continue;
                Money amount = Money.FromCents(WideMath.MulDiv(Math.Abs(held), perShare, Tick));
                if (amount <= Money.Zero) continue;
                if (held < 0)
                {
                    if (i >= ReportFrom) paidBy(i, -amount);
                    if (_ledger.Transfer(trader.Cash, company, amount) == TransferOutcome.Done) total -= amount;
                    continue;
                }
                if (_ledger.Transfer(company, trader.Cash, amount) != TransferOutcome.Done) continue;
                total += amount;
                if (i >= ReportFrom) paidBy(i, amount);
            }

            // The share is worth that much less now, so the averages move down with it.
            Listing book = _listings[listing];
            book.Last = Math.Max(Tick, RoundPrice(book.Last - perShare));
            book.PreviousClose = Math.Max(Tick, RoundPrice(book.PreviousClose - perShare));
            book.Close = Math.Max(Tick, RoundPrice(book.Close - perShare));
            book.HourStart = Math.Max(Tick, RoundPrice(book.HourStart - perShare));
            if (book.PushedFrom != 0) book.PushedFrom = Math.Max(Tick, RoundPrice(book.PushedFrom - perShare));
            book.Steady = Math.Max(Tick, book.Steady - perShare);
            book.Average = Math.Max(Tick, book.Average - perShare);
            ForHolders?.Invoke(HolderChange.Dividend, listing, 0);
            return total;
        }

        /// <summary>
        /// Pays a bond back, or a share that ends. Every holder gets the money, everyone who is short pays it, and all
        /// positions and orders are gone. The same listing can then be used for the next bond.
        /// </summary>
        /// <param name="settled">Tells the caller what each reported trader held and got, before the money moves.</param>
        public void Redeem(int listing, AccountId issuer, long perUnit, Action<int, long, Money> settled)
        {
            Listing book = _listings[listing];
            DropOrders(book);
            for (int i = 0; i < _traders.Count; i++)
            {
                Trader trader = _traders[i];
                long held = trader.Shares[listing];
                if (held == 0) continue;
                Money amount = Cost(perUnit, Math.Abs(held));
                if (i >= ReportFrom) settled(i, held, amount);
                if (held > 0) _ledger.Transfer(issuer, trader.Cash, amount);
                else _ledger.Transfer(trader.Cash, issuer, amount);
                trader.Shares[listing] = 0;
            }
            book.Shares = book.Shorted = book.VolumeToday = 0;
            book.Halted = HaltKind.None;
            book.HaltedUntil = 0;
            ForHolders?.Invoke(HolderChange.Paid, listing, 0);
        }

        /// <summary>Most of an ended share's old prices are dropped, so that saves stay small.</summary>
        public void ShortenHistory(int listing) => _listings[listing].Candles.Shorten();

        /// <summary>Puts a new bond on a listing that was paid back.</summary>
        public void Reissue(int listing, long price)
        {
            Listing book = _listings[listing];
            if (book.Shares != 0) throw new InvalidOperationException("The old bond is still held.");
            book.Last = book.PreviousClose = book.Close = book.Steady = book.Average = book.HourStart = RoundPrice(price);
            book.Push = Fix.Zero;
            book.PushedFrom = 0;
            book.Candles.Clear();
            book.Candles.Add(_today, _hour, _minute, book.Last, 0);
        }

        private static void DropOrders(Listing book)
        {
            while (book.Buys.Count > 0) book.Buys.RemoveFirst();
            while (book.Sells.Count > 0) book.Sells.RemoveFirst();
        }

        /// <summary>
        /// Turns several cheap units into one. Whatever does not make a whole new one is bought back at the last price.
        /// </summary>
        /// <param name="leftover">Tells the caller how many old units a reported trader is paid for, below zero if they were short.</param>
        public void Merge(int listing, int parts, AccountId source, Action<int, long, Money> leftover)
        {
            Resized.Add((listing, parts, true));
            Listing book = _listings[listing];
            DropOrders(book);
            long total = 0, shorted = 0;
            for (int i = 0; i < _traders.Count; i++)
            {
                Trader trader = _traders[i];
                long held = trader.Shares[listing], extra = held % parts;
                if (extra != 0)
                {
                    Money amount = Cost(book.Last, Math.Abs(extra));
                    if (i >= ReportFrom) leftover(i, extra, amount);
                    if (extra > 0) _ledger.Transfer(source, trader.Cash, amount);
                    else _ledger.Transfer(trader.Cash, source, amount);
                }
                trader.Shares[listing] = held / parts;
                total += trader.Shares[listing];
                shorted += Math.Max(0, -trader.Shares[listing]);
            }
            book.Shares = total;
            book.Shorted = shorted;
            book.NormalVolume = Math.Max(1, book.NormalVolume / parts);
            book.VolumeToday /= parts;
            book.Last *= parts;
            book.PreviousClose *= parts;
            book.Close *= parts;
            book.Steady *= parts;
            book.HourStart *= parts;
            book.PushedFrom *= parts;
            book.Average *= parts;
            book.Candles.Merge(parts);
            ForHolders?.Invoke(HolderChange.Merged, listing, parts);
        }

        /// <summary>Shares that became several or were merged since the hour began, for anyone who remembers prices. Not part of the state.</summary>
        public List<(int Listing, int Parts, bool Merged)> Resized { get; } = new List<(int Listing, int Parts, bool Merged)>();

        /// <summary>Turns each share into several. Every holding keeps its value. Waiting orders are withdrawn.</summary>
        public void Split(int listing, int parts)
        {
            Resized.Add((listing, parts, false));
            Listing book = _listings[listing];
            foreach (Trader trader in _traders) trader.Shares[listing] = checked(trader.Shares[listing] * parts);
            DropOrders(book);
            book.Shares = checked(book.Shares * parts);
            book.Shorted *= parts;
            book.NormalVolume *= parts;
            book.VolumeToday *= parts;
            book.Last = RoundPrice(book, book.Last / parts);
            book.PreviousClose = RoundPrice(book, book.PreviousClose / parts);
            book.Close = RoundPrice(book, book.Close / parts);
            book.Steady = Math.Max(Tick, book.Steady / parts);
            book.HourStart = RoundPrice(book, book.HourStart / parts);
            if (book.PushedFrom != 0) book.PushedFrom = RoundPrice(book, book.PushedFrom / parts);
            book.Average = Math.Max(Tick, book.Average / parts);
            book.Candles.Split(parts);
            ForHolders?.Invoke(HolderChange.Split, listing, parts);
        }

        /// <summary>All positions in one share. Always the same as the shares issued.</summary>
        public long CountShares(int listing)
        {
            long total = 0;
            foreach (Trader trader in _traders) total += trader.Shares[listing];
            return total;
        }

        public void Sync(StateSync s)
        {
            _lastOrder = s.Value("last_order", _lastOrder);
            _today = s.Value("today", _today);
            _hour = s.Value("hour", _hour);
            _minute = s.Value("minute", _minute);
            _pace = s.Value("pace", _pace);
            _open = s.Value("open", _open);
            s.List("listings", _listings, (x, listing) =>
            {
                listing ??= new Listing();
                listing.Sync(x);
                return listing;
            });
            s.List("traders", _traders, (x, trader) =>
            {
                trader ??= new Trader();
                trader.Actor = new ActorId(x.Value("actor", trader.Actor.Value));
                trader.Cash = new AccountId(x.Value("cash", trader.Cash.Value));
                trader.MayShort = x.Value("may_short", trader.MayShort);
                var held = new List<long>(trader.Shares);
                x.Packed("shares", held);
                if (held.Count != _listings.Count) throw new ArgumentException("A trader's holdings do not match the listed shares.");
                trader.Shares = held.ToArray();
                return trader;
            });
        }
    }
}
