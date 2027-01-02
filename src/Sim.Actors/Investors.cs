using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>Why a private investor traded.</summary>
    public enum InvestorReason
    {
        Whim,
        RisingForMonths,
        RisingToday,
        Talk,
        Cheap,
        Dividend,
        Loss,
        Gain,
        TooDear,

        /// <summary>More of what somebody has already.</summary>
        More,
    }

    /// <summary>One trade of a private investor.</summary>
    public readonly struct InvestorDeal
    {
        public readonly int Person;

        /// <summary>Above zero for shares bought, below zero for shares sold.</summary>
        public readonly long Shares;
        public readonly long Price;
        public readonly long Tick;
        public readonly InvestorReason Reason;

        public InvestorDeal(int person, long shares, long price, long tick, InvestorReason reason)
        {
            Person = person;
            Shares = shares;
            Price = price;
            Tick = tick;
            Reason = reason;
        }
    }

    /// <summary>
    /// Thousands of private investors, each with money of their own, a handful of shares and a temper. They act one by one and
    /// trade through one account with the exchange, the way customers of a broker do, so that the exchange stays quick. What
    /// they own by their own count is always exactly what that account holds.
    /// </summary>
    public sealed class Investors
    {
        /// <summary>How many different shares one person holds at most.</summary>
        public const int Slots = 6;

        /// <summary>How many of the last trades in each share are remembered.</summary>
        public const int DealsKept = 4;
        private const int OwnAtStart = 4, PartOfDay = 50, PublicKeeps = 4;

        /// <summary>Above one part in so many of a company they buy no more of it, all of them together.</summary>
        private const int MostTogether = 8;
        private static readonly Fix Reach = Fix.Ratio(1, 100), LeavesBelow = Fix.Ratio(8, 100);
        private static readonly Money TooLittle = Money.FromUnits(20);

        /// <summary>A person's name is one number: a first name and a last name out of so many.</summary>
        public const int Names = 1_000_000;

        private struct Person
        {
            public int Kind, Name, Next, Since;
            public long Cash, Start, PutIn;
        }

        private struct Holding
        {
            public int Place; // One more than the listing, so that 0 is an empty one.
            public long Shares, Paid;
        }

        private readonly InvestorsSettings _settings;
        private readonly Exchange _exchange;
        private readonly CompanyEngine _companies;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;
        private readonly List<long> _deals = new List<long>();

        // For each kind of investor: what a dollar became that somebody of that kind had on the first day, the same on New Year's
        // Day, and what all of them had when that was last counted.
        private readonly List<long> _dollars = new List<long>(), _dollarsAtNewYear = new List<long>(), _counted = new List<long>();
        private Person[] _people = Array.Empty<Person>();
        private Holding[] _holdings = Array.Empty<Holding>();
        private int _trader = -1;
        private long _cash;

        public Investors(InvestorsSettings settings, Exchange exchange, CompanyEngine companies, LedgerBook ledger, AccountId outside, Rng rng)
        {
            _settings = settings;
            _exchange = exchange;
            _companies = companies;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
        }

        public int Count => _people.Length;

        /// <summary>The place on the exchange of the account they all trade through.</summary>
        public int Trader => _trader;

        /// <summary>How many gave up since the game began because hardly anything was left. A newcomer took each place.</summary>
        public long GaveUp { get; private set; }
        public long TradesToday { get; private set; }
        public long BoughtToday { get; private set; }
        public long TradesYesterday { get; private set; }
        public long BoughtYesterday { get; private set; }

        // ---- What others can see ---------------------------------------------------------------------------

        public InvestorStyle KindOf(int person) => _settings.Kinds[_people[person].Kind];
        public int StyleOf(int person) => _people[person].Kind;

        /// <summary>What they had when they came.</summary>
        public Money StartOf(int person) => Money.FromCents(_people[person].Start);

        /// <summary>Hears of everybody who gives up. Somebody new has their place at once.</summary>
        public Action<int>? Left { get; set; }
        public int NameOf(int person) => _people[person].Name;
        public Money CashOf(int person) => Money.FromCents(_people[person].Cash);
        public Money PutInBy(int person) => Money.FromCents(_people[person].PutIn);
        public long SinceOf(int person) => _people[person].Since;

        public Money WorthOf(int person)
        {
            long all = _people[person].Cash;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
            {
                if (_holdings[k].Place > 0) all += Exchange.Cost(_exchange.Listings[_holdings[k].Place - 1].Last, _holdings[k].Shares).Cents;
            }
            return Money.FromCents(all);
        }

        /// <summary>One of the places for shares of a person. The listing is -1 for an empty one.</summary>
        public (int Listing, long Shares, Money Paid) HoldingOf(int person, int slot)
        {
            Holding held = _holdings[person * Slots + slot];
            return (held.Place - 1, held.Shares, Money.FromCents(held.Paid));
        }

        /// <summary>
        /// What everybody of one kind made together since New Year, and since the game began. Savings that come and go do not
        /// count, so that kinds who save much and little can be compared.
        /// </summary>
        public (Fix ThisYear, Fix InAll) ResultOf(int kind)
        {
            if (kind >= _dollars.Count) return (Fix.Zero, Fix.Zero);
            Money now = Money.Zero;
            for (int i = 0; i < _people.Length; i++) if (_people[i].Kind == kind) now += WorthOf(i);
            Fix dollar = Fix.FromRaw(_dollars[kind]) * (_counted[kind] <= 0 ? Fix.One : Fix.Ratio(now.Cents, _counted[kind]));
            return (_dollarsAtNewYear[kind] <= 0 ? Fix.Zero : dollar / Fix.FromRaw(_dollarsAtNewYear[kind]) - Fix.One, dollar - Fix.One);
        }

        public long SharesOf(int listing) => _trader < 0 ? 0 : _exchange.Traders[_trader].SharesOf(listing);

        /// <summary>How many people hold a share, and how much of it together.</summary>
        public (int People, long Shares) HoldersOf(int listing)
        {
            int people = 0;
            foreach (Holding held in _holdings) if (held.Place == listing + 1) people++;
            return (people, SharesOf(listing));
        }

        /// <summary>The last trades in a share, the newest first.</summary>
        public List<InvestorDeal> DealsIn(int listing)
        {
            var deals = new List<InvestorDeal>();
            int at = listing * DealsKept * 5;
            for (int i = at; i < at + DealsKept * 5 && i < _deals.Count; i += 5)
            {
                if (_deals[i + 1] != 0) deals.Add(new InvestorDeal((int)_deals[i], _deals[i + 1], _deals[i + 2], _deals[i + 3], (InvestorReason)_deals[i + 4]));
            }
            return deals;
        }

        // ---- Beginning -------------------------------------------------------------------------------------

        /// <summary>Everyone gets their savings, and some of the shares that small investors own.</summary>
        /// <param name="trader">The place on the exchange that is theirs.</param>
        public void Begin(int trader, long tick)
        {
            _trader = trader;
            _people = new Person[_settings.People];
            _holdings = new Holding[_people.Length * Slots];
            long all = 0;
            for (int i = 0; i < _people.Length; i++) all += Arrive(i, SomeKind(), tick);
            _ledger.Transfer(_outside, _exchange.Traders[_trader].Cash, Money.FromCents(all));
            _cash += all;
            for (int i = 0; i < _people.Length; i++)
            {
                InvestorStyle kind = KindOf(i);
                for (int own = 1 + (int)_rng.NextBelow(OwnAtStart); own > 0; own--)
                {
                    int listing = Choose(kind, out _);
                    if (listing < 0) continue;
                    long price = _exchange.Listings[listing].Last;
                    long shares = Math.Min(Exchange.Affordable(CashOf(i) * kind.Part, price), _exchange.Traders[TraderCrowd.Public].SharesOf(listing) / PublicKeeps);
                    if (shares <= 0) continue;
                    Money cost = Exchange.Cost(price, shares);
                    if (_ledger.Transfer(_exchange.Traders[_trader].Cash, _exchange.Traders[TraderCrowd.Public].Cash, cost) != TransferOutcome.Done) continue;
                    _exchange.TakeBack(listing, TraderCrowd.Public, shares);
                    _exchange.Issue(listing, _trader, shares);
                    _cash -= cost.Cents;
                    Record(i, listing, shares, -cost.Cents);
                }
            }
            var has = new long[_settings.Kinds.Count];
            for (int i = 0; i < _people.Length; i++) has[_people[i].Kind] += WorthOf(i).Cents;
            foreach (long money in has)
            {
                _dollars.Add(Fix.Scale);
                _dollarsAtNewYear.Add(Fix.Scale);
                _counted.Add(money);
            }
        }

        private int SomeKind()
        {
            int at = (int)_rng.NextBelow(1000);
            for (int i = 0; i < _settings.Kinds.Count; i++)
            {
                at -= _settings.Kinds[i].Share;
                if (at < 0) return i;
            }
            return 0;
        }

        /// <summary>Somebody new with fresh savings. The caller moves the money.</summary>
        private long Arrive(int person, int style, long tick)
        {
            InvestorStyle kind = _settings.Kinds[style];

            // Most have little and a few have a lot.
            Fix up = Unit() * Unit() * Unit();
            long money = (kind.Least + (kind.Most - kind.Least) * up).Cents;
            _people[person] = new Person { Kind = style, Name = (int)_rng.NextBelow(Names), Start = money, PutIn = money, Cash = money, Next = checked((int)(tick + _rng.NextBelow(kind.Latest))), Since = checked((int)tick) };
            return money;
        }

        private Fix Unit() => Fix.FromRaw(_rng.NextBelow(Fix.Scale));

        // ---- Trading ---------------------------------------------------------------------------------------

        public void StartDay()
        {
            TradesYesterday = TradesToday;
            BoughtYesterday = BoughtToday;
            TradesToday = BoughtToday = 0;
        }

        /// <summary>One busy hour. Whoever wants to look at the market now does so.</summary>
        public void StepHour(long tick)
        {
            for (int i = 0; i < _people.Length; i++) if (_people[i].Next <= tick) Look(i, tick);
        }

        /// <summary>
        /// Once a month people add what they saved. Whoever has hardly anything left gives up. What they still own goes to other
        /// small investors, and somebody new takes the place.
        /// </summary>
        public void StepMonth(long tick, bool isNewYear)
        {
            long added = 0;
            long[] had = new long[_settings.Kinds.Count], has = new long[_settings.Kinds.Count];
            for (int i = 0; i < _people.Length; i++)
            {
                ref Person who = ref _people[i];
                InvestorStyle kind = _settings.Kinds[who.Kind];
                Money worth = WorthOf(i);
                long wasted = 0;
                if (kind.Wastes > Fix.Zero)
                {
                    wasted = Math.Min(who.Cash, (worth * kind.Wastes * Fix.Ratio(1, 12)).Cents);
                    who.Cash -= wasted;
                    added -= wasted;
                }
                had[who.Kind] += worth.Cents - wasted;
                if (worth.Cents < (Money.FromCents(who.PutIn) * LeavesBelow).Cents)
                {
                    added -= who.Cash;
                    for (int k = i * Slots, end = k + Slots; k < end; k++) _holdings[k] = default;
                    Left?.Invoke(i);
                    long brought = Arrive(i, who.Kind, tick); // Of the same kind, or there would soon be no day traders left.
                    added += brought;
                    has[who.Kind] += brought;
                    GaveUp++;
                    continue;
                }
                long saved = (Money.FromCents(who.Start) * kind.Saves).Cents;
                who.Cash += saved;
                who.PutIn += saved;
                added += saved;
                has[who.Kind] += worth.Cents - wasted + saved;
            }
            for (int kind = 0; kind < had.Length; kind++)
            {
                if (_counted[kind] > 0) _dollars[kind] = (Fix.FromRaw(_dollars[kind]) * Fix.Ratio(had[kind], _counted[kind])).Raw;
                if (isNewYear) _dollarsAtNewYear[kind] = _dollars[kind];
                _counted[kind] = has[kind];
            }
            AccountId cash = _exchange.Traders[_trader].Cash;
            if (added > 0) _ledger.Transfer(_outside, cash, Money.FromCents(added));
            else if (added < 0) _ledger.Transfer(cash, _outside, Money.FromCents(-added));
            _cash += added;
            TidyShares();
        }

        private void Look(int person, long tick)
        {
            InvestorStyle kind = KindOf(person);
            _people[person].Next = checked((int)(tick + kind.Soonest + _rng.NextBelow(kind.Latest - kind.Soonest + 1)));
            int free = 0;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
            {
                int listing = _holdings[k].Place - 1;
                if (listing >= 0 && WantsOut(kind, _holdings[k], out InvestorReason why))
                {
                    Send(person, listing, false, _holdings[k].Shares, tick, why);
                    if (_holdings[k].Place != 0) _people[person].Next = checked((int)tick + 1); // The rest goes as soon as somebody wants it.
                }
                if (_holdings[k].Place == 0) free++;
            }
            Money ready = CashOf(person) * kind.Part;
            if (ready < TooLittle) return;
            InvestorReason reason = InvestorReason.More;
            int choice = free > 0 ? Choose(kind, out reason) : Smallest(person);
            if (choice >= 0) Send(person, choice, true, Exchange.Affordable(ready, _exchange.Listings[choice].Last), tick, reason);
        }

        private bool WantsOut(InvestorStyle kind, in Holding held, out InvestorReason why)
        {
            Listing book = _exchange.Listings[held.Place - 1];
            Fix gain = Fix.Ratio(Exchange.Cost(book.Last, held.Shares).Cents - held.Paid, Math.Max(1, held.Paid));
            why = InvestorReason.Loss;
            if (kind.GivesUp > Fix.Zero && gain < -kind.GivesUp) return true;
            why = InvestorReason.Gain;
            if (kind.TakesGain > Fix.Zero && gain > kind.TakesGain) return true;
            why = InvestorReason.TooDear;
            return kind.TooDear > Fix.Zero && _companies.At(held.Place - 1) is Company company && Fix.Ratio(book.Last - company.Value, Math.Max(1, company.Value)) > kind.TooDear;
        }

        /// <summary>
        /// The share that somebody has put the least into, out of those they may buy more of, or -1. Savings go there once every
        /// place is taken. Without the limit, all of them would buy up small companies over the years.
        /// </summary>
        private int Smallest(int person)
        {
            int best = -1;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
                if (HasRoom(_holdings[k].Place - 1) && (best < 0 || _holdings[k].Paid < _holdings[best].Paid)) best = k;
            return best < 0 ? -1 : _holdings[best].Place - 1;
        }

        /// <summary>Whether all of them together own so little of a company that they buy more of it.</summary>
        private bool HasRoom(int listing) => _exchange.Traders[_trader].SharesOf(listing) <= _exchange.Listings[listing].Shares / MostTogether;

        /// <summary>The share that somebody likes best among a few they happen to look at, or -1.</summary>
        private int Choose(InvestorStyle kind, out InvestorReason reason)
        {
            int best = -1;
            Fix most = Fix.FromInt(-1000);
            reason = InvestorReason.Whim;
            for (int n = 0; n < kind.Compares; n++)
            {
                Company company = _companies.Companies[(int)_rng.NextBelow(_companies.Companies.Count)];
                if (company.State > CompanyState.Failing || company.Listing < 0) continue;
                Listing book = _exchange.Listings[company.Listing];
                if (book.IsHalted || book.Shares <= 0 || !HasRoom(company.Listing)) continue;
                Fix likes = kind.Whim * Unit(), first = likes;
                InvestorReason why = InvestorReason.Whim;
                if (kind.Trend != Fix.Zero) Add(kind.Trend * Fix.Ratio(book.Last - book.Average, book.Average), InvestorReason.RisingForMonths, ref likes, ref first, ref why);
                if (kind.Today != Fix.Zero) Add(kind.Today * Fix.Ratio(book.Last - book.PreviousClose, book.PreviousClose), InvestorReason.RisingToday, ref likes, ref first, ref why);
                if (kind.Talk != Fix.Zero) Add(kind.Talk * Fix.Max(Fix.Zero, company.Heat), InvestorReason.Talk, ref likes, ref first, ref why);
                if (kind.Cheap != Fix.Zero) Add(kind.Cheap * Fix.Ratio(company.Value - book.Last, book.Last), InvestorReason.Cheap, ref likes, ref first, ref why);
                if (kind.Pays != Fix.Zero) Add(kind.Pays * Fix.Ratio(company.Dividend * 4, book.Last), InvestorReason.Dividend, ref likes, ref first, ref why);
                if (likes <= most) continue;
                most = likes;
                best = company.Listing;
                reason = why;
            }
            return best;
        }

        private static void Add(Fix part, InvestorReason of, ref Fix likes, ref Fix first, ref InvestorReason why)
        {
            likes += part;
            if (part <= first) return;
            first = part;
            why = of;
        }

        private void Send(int person, int listing, bool buy, long shares, long tick, InvestorReason why)
        {
            Listing book = _exchange.Listings[listing];
            if (book.IsHalted) return;
            shares = Math.Min(shares, Math.Max(1, book.NormalVolume / PartOfDay));
            long price = Math.Max(Exchange.Tick, book.Last + WideMath.MulDiv(book.Last, buy ? Reach.Raw : -Reach.Raw, Fix.Scale));
            price = Math.Min(Exchange.HighestPrice, _exchange.Fit(listing, buy, price));

            // What somebody can pay for even if it costs the most they would give.
            if (buy) shares = Math.Min(shares, Exchange.Affordable(CashOf(person), price));
            if (shares <= 0) return;
            long before = _exchange.Traders[_trader].SharesOf(listing);
            if (_exchange.Place(listing, _trader, buy, price, shares, false, false) == 0) return;
            long change = _exchange.Traders[_trader].SharesOf(listing) - before;
            if (change == 0) return;
            long cash = _exchange.CashOf(_trader).Cents - _cash;
            _cash += cash;
            TradesToday++;
            if (change > 0) BoughtToday++;
            Record(person, listing, change, cash);
            Remember(listing, person, change, WideMath.MulDiv(Math.Abs(cash), Exchange.Tick, Math.Abs(change)), tick, why);
        }

        /// <summary>Writes a trade down for the one who made it.</summary>
        private void Record(int person, int listing, long shares, long cash)
        {
            _people[person].Cash += cash;
            int empty = -1;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
            {
                ref Holding held = ref _holdings[k];
                if (held.Place == 0 && empty < 0) empty = k;
                if (held.Place != listing + 1) continue;
                if (shares > 0) held.Paid -= cash;
                else held.Paid = WideMath.MulDiv(held.Paid, held.Shares + shares, held.Shares);
                held.Shares += shares;
                if (held.Shares == 0) held = default;
                return;
            }
            _holdings[empty] = new Holding { Place = listing + 1, Shares = shares, Paid = -cash };
        }

        private void Remember(int listing, int person, long shares, long price, long tick, InvestorReason why)
        {
            int at = listing * DealsKept * 5, end = at + DealsKept * 5;
            while (_deals.Count < end) _deals.Add(0);
            for (int i = end - 1; i >= at + 5; i--) _deals[i] = _deals[i - 5];
            _deals[at] = person;
            _deals[at + 1] = shares;
            _deals[at + 2] = price;
            _deals[at + 3] = tick;
            _deals[at + 4] = (long)why;
        }

        // ---- What happens to every holder ------------------------------------------------------------------

        /// <summary>The account got a dividend, new shares for old ones, or money for shares. Everyone gets their part.</summary>
        public void Hear(HolderChange change, int listing, int parts)
        {
            if (_trader < 0) return;
            long now = _exchange.Traders[_trader].SharesOf(listing), money = _exchange.CashOf(_trader).Cents - _cash, all = 0, given = 0;
            for (int k = 0; k < _holdings.Length; k++)
            {
                if (_holdings[k].Place != listing + 1) continue;
                all += change == HolderChange.Merged ? _holdings[k].Shares % parts : _holdings[k].Shares;
            }
            for (int k = 0; k < _holdings.Length; k++)
            {
                ref Holding held = ref _holdings[k];
                if (held.Place != listing + 1) continue;
                long before = held.Shares, counts = before;
                if (change == HolderChange.Split) held.Shares = checked(before * parts);
                else if (change == HolderChange.Merged)
                {
                    held.Shares = before / parts;
                    counts = before % parts;
                }
                else if (change == HolderChange.Paid) held.Shares = Floor(before, now, all);
                if (change != HolderChange.Split && change != HolderChange.Dividend && before > 0)
                    held.Paid = WideMath.MulDiv(held.Paid, change == HolderChange.Merged ? before - counts : held.Shares, before);
                if (money > 0 && all > 0)
                {
                    long part = Floor(money, counts, all);
                    _people[k / Slots].Cash += part;
                    given += part;
                }
                if (held.Shares == 0) held = default;
            }

            // The cents that could not be shared out are gone, as at any broker.
            long left = money - given;
            if (left > 0) _ledger.Transfer(_exchange.Traders[_trader].Cash, _outside, Money.FromCents(left));
            _cash += given;
            TidyShares(listing);
        }

        /// <summary>a * b / c, never more than that.</summary>
        private static long Floor(long a, long b, long c)
        {
            long near = WideMath.MulDiv(a, b, c);

            // The two products are too large for a number like this, but what lies between them is not.
            return unchecked(near * c - a * b) > 0 ? near - 1 : near;
        }

        private void TidyShares()
        {
            var counted = new long[_exchange.Listings.Count];
            foreach (Holding held in _holdings) if (held.Place > 0) counted[held.Place - 1] += held.Shares;
            for (int i = 0; i < counted.Length; i++) GiveAway(i, _exchange.Traders[_trader].SharesOf(i) - counted[i]);
        }

        private void TidyShares(int listing)
        {
            long counted = 0;
            foreach (Holding held in _holdings) if (held.Place == listing + 1) counted += held.Shares;
            GiveAway(listing, _exchange.Traders[_trader].SharesOf(listing) - counted);
        }

        private void GiveAway(int listing, long shares)
        {
            if (shares <= 0) return;
            _exchange.TakeBack(listing, _trader, shares);
            _exchange.Issue(listing, TraderCrowd.Public, shares);
        }

        /// <summary>What the exchange says that they own together, less what they say. Always nothing.</summary>
        public (long Shares, Money Cash) Difference()
        {
            long cash = _exchange.CashOf(_trader).Cents, shares = 0;
            foreach (Person person in _people) cash -= person.Cash;
            var counted = new long[_exchange.Listings.Count];
            foreach (Holding held in _holdings) if (held.Place > 0) counted[held.Place - 1] += held.Shares;
            for (int i = 0; i < counted.Length; i++) shares += Math.Abs(_exchange.Traders[_trader].SharesOf(i) - counted[i]);
            return (shares, Money.FromCents(cash));
        }

        // ---- Saving ----------------------------------------------------------------------------------------

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _trader = s.Value("trader", _trader);
            GaveUp = s.Value("gave_up", GaveUp);
            TradesToday = s.Value("trades", TradesToday);
            BoughtToday = s.Value("bought", BoughtToday);
            TradesYesterday = s.Value("trades_before", TradesYesterday);
            BoughtYesterday = s.Value("bought_before", BoughtYesterday);
            s.Packed("deals", _deals);
            s.Packed("dollars", _dollars);
            s.Packed("dollars_new_year", _dollarsAtNewYear);
            s.Packed("counted", _counted);
            if (_dollars.Count != _settings.Kinds.Count || _dollarsAtNewYear.Count != _dollars.Count || _counted.Count != _dollars.Count) throw new ArgumentException("The results of the investors are damaged.");
            int count = s.Value("people", _people.Length);
            if (s.Loading)
            {
                _people = new Person[count];
                _holdings = new Holding[count * Slots];
            }
            Column(s, "kinds", count, i => _people[i].Kind, (i, value) => _people[i].Kind = Within(value, _settings.Kinds.Count));
            Column(s, "names", count, i => _people[i].Name, (i, value) => _people[i].Name = Within(value, Names));
            Column(s, "next", count, i => _people[i].Next, (i, value) => _people[i].Next = checked((int)value));
            Column(s, "since", count, i => _people[i].Since, (i, value) => _people[i].Since = checked((int)value));
            Column(s, "cash", count, i => _people[i].Cash, (i, value) => _people[i].Cash = value);
            Column(s, "start", count, i => _people[i].Start, (i, value) => _people[i].Start = value);
            Column(s, "put_in", count, i => _people[i].PutIn, (i, value) => _people[i].PutIn = value);
            Column(s, "places", _holdings.Length, i => _holdings[i].Place, (i, value) => _holdings[i].Place = Within(value, _exchange.Listings.Count + 1));
            Column(s, "shares", _holdings.Length, i => _holdings[i].Shares, (i, value) => _holdings[i].Shares = value);
            Column(s, "paid", _holdings.Length, i => _holdings[i].Paid, (i, value) => _holdings[i].Paid = value);
            if (!s.Loading) return;
            _cash = 0;
            foreach (Person person in _people) _cash += person.Cash;
        }

        private static int Within(long value, int count) => value >= 0 && value < count ? (int)value : throw new ArgumentException("An investor is damaged.");

        private static void Column(StateSync s, string name, int count, Func<int, long> read, Action<int, long> write)
        {
            var values = new List<long>(count);
            for (int i = 0; i < count; i++) values.Add(read(i));
            s.Packed(name, values);
            if (!s.Loading) return;
            if (values.Count != count) throw new ArgumentException("The list of investors is damaged.");
            for (int i = 0; i < count; i++) write(i, values[i]);
        }
    }
}
