using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>How one kind of private investor picks, holds and gives up shares.</summary>
    public sealed class InvestorStyle
    {
        public string Name = "";

        /// <summary>Of a thousand people, how many are like this.</summary>
        public int Share;

        /// <summary>What such a person starts with, from the least to the most, in dollars.</summary>
        public long Least, Most;

        /// <summary>Hours of trading between two looks at the market.</summary>
        public int Soonest, Latest;

        /// <summary>How many shares they compare before they pick one.</summary>
        public int Compares;

        /// <summary>What draws them: a rise over months, a rise today, talk, a price below what analysts think, a dividend, size.</summary>
        public Fix Trend, Today, Talk, Cheap, Pays, Large;

        /// <summary>How much of the choice is a whim.</summary>
        public Fix Whim;

        /// <summary>The part of their cash that goes into one purchase.</summary>
        public Fix Part;

        /// <summary>They sell after a loss or a gain this large. 0 for never.</summary>
        public Fix GivesUp, TakesGain;

        /// <summary>They sell once the price is this far above what analysts think. 0 for never.</summary>
        public Fix TooDear;
    }

    /// <summary>
    /// Thousands of private investors, each with money of their own, a handful of shares and a temper. They act one by one and
    /// trade through one account with the exchange, the way customers of a broker do, so that the exchange stays quick.
    /// </summary>
    public sealed class Investors
    {
        public const int Slots = 6;

        private struct Person
        {
            public byte Style;
            public long Cash, PutIn;
            public int Next, Since;
        }

        private struct Holding
        {
            public int Place; // One more than the listing, so that 0 is an empty one.
            public long Shares, Paid;
        }

        private readonly Exchange _exchange;
        private readonly CompanyEngine _companies;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;
        private readonly int _trader;
        private readonly List<InvestorStyle> _styles;
        private Person[] _people = Array.Empty<Person>();
        private Holding[] _holdings = Array.Empty<Holding>();

        public Investors(Exchange exchange, CompanyEngine companies, LedgerBook ledger, AccountId outside, Rng rng, ActorId actor, List<InvestorStyle> styles, int count)
        {
            _exchange = exchange;
            _companies = companies;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
            _styles = styles;
            _trader = exchange.AddTrader(actor, ledger.Open(actor, AccountKind.Cash), false);
            _people = new Person[count];
            _holdings = new Holding[count * Slots];
        }

        public int Count => _people.Length;
        public int Trader => _trader;
        public long Trades { get; private set; }
        public long Looks { get; private set; }

        /// <summary>Everyone gets their savings, and some of the shares that small investors own.</summary>
        public void Begin(int hour)
        {
            for (int i = 0; i < _people.Length; i++)
            {
                int style = PickStyle();
                InvestorStyle kind = _styles[style];
                // Most have little and a few have a lot.
                Fix up = Unit() * Unit() * Unit();
                Money money = Money.FromUnits(kind.Least) + Money.FromUnits(kind.Most - kind.Least) * up;
                _ledger.Transfer(_outside, _exchange.Traders[_trader].Cash, money);
                _people[i] = new Person { Style = (byte)style, Cash = money.Cents, PutIn = money.Cents, Next = hour + (int)_rng.NextBelow(kind.Latest), Since = hour };
                int own = 1 + (int)_rng.NextBelow(4);
                for (int k = 0; k < own; k++)
                {
                    int listing = Choose(kind, i);
                    if (listing < 0) continue;
                    long price = _exchange.Listings[listing].Last;
                    long shares = Exchange.Affordable(Money.FromCents(_people[i].Cash) * kind.Part, price);
                    shares = Math.Min(shares, _exchange.Traders[TraderCrowd.Public].SharesOf(listing) / 4);
                    if (shares <= 0) continue;
                    Money cost = Exchange.Cost(price, shares);
                    if (_ledger.Transfer(_exchange.Traders[_trader].Cash, _exchange.Traders[TraderCrowd.Public].Cash, cost) != TransferOutcome.Done) continue;
                    _exchange.TakeBack(listing, TraderCrowd.Public, shares);
                    _exchange.Issue(listing, _trader, shares);
                    Record(i, listing, shares, -cost.Cents);
                }
            }
        }

        private Fix Unit() => Fix.FromRaw(_rng.NextBelow(Fix.Scale));

        private int PickStyle()
        {
            int at = (int)_rng.NextBelow(1000);
            for (int i = 0; i < _styles.Count; i++)
            {
                at -= _styles[i].Share;
                if (at < 0) return i;
            }
            return 0;
        }

        /// <summary>One hour of trading. Whoever wants to look at the market now does so.</summary>
        /// <param name="hour">Counts the hours in which the market is busy.</param>
        public void StepHour(int hour)
        {
            for (int i = 0; i < _people.Length; i++) if (_people[i].Next <= hour) Look(i, hour);
        }

        private void Look(int person, int hour)
        {
            Looks++;
            InvestorStyle kind = _styles[_people[person].Style];
            _people[person].Next = hour + kind.Soonest + (int)_rng.NextBelow(kind.Latest - kind.Soonest + 1);
            int free = 0;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
            {
                int place = _holdings[k].Place;
                if (place == 0) { free++; continue; }
                Listing book = _exchange.Listings[place - 1];
                Fix gain = Fix.Ratio(Exchange.Cost(book.Last, _holdings[k].Shares).Cents - _holdings[k].Paid, Math.Max(1, _holdings[k].Paid));
                Company? company = _companies.At(place - 1);
                bool sells = (kind.GivesUp > Fix.Zero && gain < -kind.GivesUp) || (kind.TakesGain > Fix.Zero && gain > kind.TakesGain)
                    || (kind.TooDear > Fix.Zero && company != null && Fix.Ratio(book.Last - company.Value, Math.Max(1, company.Value)) > kind.TooDear);
                if (sells) Send(person, place - 1, false, _holdings[k].Shares);
                if (_holdings[k].Place == 0) free++;
            }
            if (free == 0) return;
            Money ready = Money.FromCents(_people[person].Cash) * kind.Part;
            if (ready < Money.FromUnits(20)) return;
            int listing = Choose(kind, person);
            if (listing < 0) return;
            Send(person, listing, true, Exchange.Affordable(ready, _exchange.Listings[listing].Last * 101 / 100));
        }

        private int Choose(InvestorStyle kind, int person)
        {
            int best = -1;
            Fix most = Fix.FromInt(-1000);
            for (int n = 0; n < kind.Compares; n++)
            {
                Company company = _companies.Companies[(int)_rng.NextBelow(_companies.Companies.Count)];
                if (company.State > CompanyState.Failing || company.Listing < 0) continue;
                Listing book = _exchange.Listings[company.Listing];
                if (book.IsHalted || book.Shares <= 0) continue;
                Fix likes = kind.Whim * Unit();
                if (kind.Trend != Fix.Zero) likes += kind.Trend * Fix.Ratio(book.Last - book.Average, book.Average);
                if (kind.Today != Fix.Zero) likes += kind.Today * Fix.Ratio(book.Last - book.PreviousClose, book.PreviousClose);
                if (kind.Talk != Fix.Zero) likes += kind.Talk * Fix.Max(Fix.Zero, company.Heat);
                if (kind.Cheap != Fix.Zero) likes += kind.Cheap * Fix.Ratio(company.Value - book.Last, book.Last);
                if (kind.Pays != Fix.Zero) likes += kind.Pays * Fix.Ratio(company.Dividend * 4, book.Last);
                if (likes <= most) continue;
                most = likes;
                best = company.Listing;
            }
            return best;
        }

        private void Send(int person, int listing, bool buy, long shares)
        {
            Listing book = _exchange.Listings[listing];
            if (book.IsHalted) return;
            shares = Math.Min(shares, Math.Max(1, book.NormalVolume / 50));
            if (shares <= 0) return;
            long before = _exchange.Traders[_trader].SharesOf(listing);
            Money cash = _exchange.CashOf(_trader);
            long price = Math.Max(Exchange.Tick, book.Last + (buy ? book.Last / 100 : -book.Last / 100));
            if (_exchange.Place(listing, _trader, buy, Math.Min(Exchange.HighestPrice, _exchange.Fit(listing, buy, price)), shares, false, false) == 0) return;
            long change = _exchange.Traders[_trader].SharesOf(listing) - before;
            if (change == 0) return;
            Trades++;
            Record(person, listing, change, (_exchange.CashOf(_trader) - cash).Cents);
        }

        /// <summary>Writes a trade down for the one who made it.</summary>
        private void Record(int person, int listing, long shares, long cash)
        {
            _people[person].Cash += cash;
            int empty = -1;
            for (int k = person * Slots, end = k + Slots; k < end; k++)
            {
                ref Holding held = ref _holdings[k];
                if (held.Place == 0) { if (empty < 0) empty = k; continue; }
                if (held.Place != listing + 1) continue;
                if (shares > 0) held.Paid -= cash;
                else held.Paid = WideMath.MulDiv(held.Paid, held.Shares + shares, held.Shares);
                held.Shares += shares;
                if (held.Shares == 0) held = default;
                return;
            }
            _holdings[empty] = new Holding { Place = listing + 1, Shares = shares, Paid = -cash };
        }

        /// <summary>What the exchange says that they own together, less what they say.</summary>
        public (long Shares, long Cash) Difference()
        {
            long cash = _exchange.CashOf(_trader).Cents, shares = 0;
            foreach (Person person in _people) cash -= person.Cash;
            for (int i = 0; i < _exchange.Listings.Count; i++) shares += _exchange.Traders[_trader].SharesOf(i);
            foreach (Holding held in _holdings) shares -= held.Shares;
            return (shares, cash);
        }

        public string Report()
        {
            var text = new System.Text.StringBuilder();
            for (int s = 0; s < _styles.Count; s++)
            {
                var gains = new List<double>(); long worth = 0, trades = 0;
                for (int i = 0; i < _people.Length; i++)
                {
                    if (_people[i].Style != s) continue;
                    long all = _people[i].Cash;
                    for (int k = i * Slots; k < i * Slots + Slots; k++) if (_holdings[k].Place > 0) { all += Exchange.Cost(_exchange.Listings[_holdings[k].Place - 1].Last, _holdings[k].Shares).Cents; trades++; }
                    worth += all / 100; gains.Add(all / (double)_people[i].PutIn - 1);
                }
                gains.Sort();
                if (gains.Count > 0) text.AppendLine($"{_styles[s].Name,-14} {gains.Count,6} people, together ${worth / 1e6,10:0.0} M, holdings {trades / (double)gains.Count:0.0}, gain: worst tenth {gains[gains.Count / 10]:P0}, middle {gains[gains.Count / 2]:P0}, best tenth {gains[gains.Count * 9 / 10]:P0}, best {gains[^1]:P0}");
            }
            return text.ToString();
        }
    }
}
