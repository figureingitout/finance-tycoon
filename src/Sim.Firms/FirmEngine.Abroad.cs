using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;

namespace Tycoon.Sim.Firms
{
    /// <summary>What another country means for a business there today.</summary>
    public readonly struct Surroundings
    {
        /// <summary>What local work costs in dollars, against the player's country on the first day.</summary>
        public readonly Fix Costs;

        /// <summary>How prices there moved against those at home since the first day, both in dollars.</summary>
        public readonly Fix Drift;

        /// <summary>How much more the country makes than on the first day, without inflation, and how far it is from its usual pace.</summary>
        public readonly Fix Size, Gap;

        /// <summary>What the country takes of a business's profit.</summary>
        public readonly Fix Tax;

        public Surroundings(Fix costs, Fix drift, Fix size, Fix gap, Fix tax)
        {
            Costs = costs;
            Drift = drift;
            Size = size;
            Gap = gap;
            Tax = tax;
        }
    }

    /// <summary>
    /// Businesses in other countries. Shops and services charge and pay what is usual there, so a cheap country means a
    /// smaller business in dollars and not a better one. Makers of goods sell at the country's price for the good, and how
    /// many hands the work takes fits that price, as low pay goes along with fewer machines. So no country is a gift by
    /// itself: taxes, growth, slumps, the exchange rate and the moment make the difference.
    /// </summary>
    public sealed partial class FirmEngine
    {
        /// <summary>Permits and a local lawyer take longer and cost more than at home.</summary>
        public const int MoreDaysAbroad = 30;
        private static readonly Fix PapersAbroad = Fix.FromInt(6);

        /// <summary>Lenders at home look at a business abroad with more care.</summary>
        private static readonly Fix LentAbroad = Fix.Ratio(85, 100), LoanExtraAbroad = Fix.Ratio(1, 100);

        /// <summary>The part of what a maker abroad spends on work that follows the country's own money. The rest is paid in dollars anyway.</summary>
        private static readonly Fix OwnMoney = Fix.Ratio(3, 10);
        private static readonly Fix LeastWork = Fix.Ratio(20, 100);
        private const int ListedAbroad = 200, ListedAbroadLonger = 360;

        /// <summary>Chance for everything in other countries, so that it changes nothing at home.</summary>
        private readonly Rng _abroad;
        private Fix[]? _work;

        /// <summary>What a country of the trade list is like today. The world sets this.</summary>
        public Func<int, Surroundings>? Around { get; set; }

        /// <summary>Family names and first names of a country, for businesses and managers there. The world sets this.</summary>
        public Func<int, (IReadOnlyList<string> Families, IReadOnlyList<string> First)>? PeopleOf { get; set; }

        /// <summary>True if businesses can be opened in other countries.</summary>
        public bool WorksAbroad => Trade != null && Around != null && PeopleOf != null;

        /// <summary>Carriers, stores and builders live from routes, goods and jobs at home, and a casino's license is good in one country only.</summary>
        public static bool CanGoAbroad(FirmKind kind) => kind.Way < 0 && !kind.Stores && !kind.Builds && !kind.IsCasino;

        private Rng DiceOf(int country) => country < 0 ? _rng : _abroad;

        // ---- Prices ----------------------------------------------------------------------------------------

        /// <summary>What work, rent and machines cost such a business, against the player's country on the first day.</summary>
        private Fix WorkLevel(FirmKind kind, int country)
        {
            if (country < 0) return _macro.PriceLevel;
            Surroundings around = Around!(country);
            return kind.Good < 0 ? around.Costs : _macro.PriceLevel * WorkOf(kind, country) * (Fix.One + (Fix.Clamp(around.Drift, Half, Fix.FromInt(2)) - Fix.One) * OwnMoney);
        }

        /// <summary>What a person earns there, against the player's country on the first day.</summary>
        public Fix PayLevel(int country) => country < 0 ? _macro.PriceLevel : Around!(country).Costs;

        /// <summary>How much dearer or cheaper work on a good must be in a country so that a usual maker there earns a usual profit.</summary>
        private Fix WorkOf(FirmKind kind, int country)
        {
            int count = _settings.Kinds.Count;
            if (_work == null)
            {
                _work = new Fix[count * Trade!.Settings.Countries.Count];
                for (int i = 0; i < _work.Length; i++) _work[i] = FindWork(_settings.Kinds[i % count], i / count);
            }
            return _work[country * count + _settings.Kinds.IndexOf(kind)];
        }

        private Fix FindWork(FirmKind kind, int country)
        {
            if (kind.Good < 0) return Fix.One;
            Fix left = Trade!.UsualOf(country, kind.Good), share = Fix.One;
            foreach (GoodShare input in kind.Inputs)
            {
                left -= input.Share * Trade.UsualOf(country, input.Good);
                share -= input.Share;
            }
            return Fix.Max(LeastWork, left / share);
        }

        /// <summary>How many more hands the same work takes there. Shops need as many people everywhere.</summary>
        public Fix HandsIn(FirmKind kind, int country) => country < 0 || kind.Good < 0 ? Fix.One : WorkOf(kind, country) / Trade!.Settings.Countries[country].Costs;

        /// <summary>What others there charge, against the normal price at the start of the era.</summary>
        private Fix PriceAbroad(FirmKind kind, int country)
        {
            if (kind.Good >= 0) return Trade!.LevelOf(country, kind.Good) * _macro.PriceLevel;

            // As at home, half of what makes materials dearer or cheaper there reaches customers.
            Fix materials = Fix.Zero, work = Fix.One;
            foreach (GoodShare input in kind.Inputs)
            {
                materials += input.Share * (Fix.One + Trade!.LevelOf(country, input.Good)) * Half;
                work -= input.Share;
            }
            return Around!(country).Costs * work + materials * _macro.PriceLevel;
        }

        /// <summary>Today's price of one unit of a material where a business is.</summary>
        public Money MaterialPrice(Firm firm, int good) => firm.IsAbroad ? Trade!.PriceOf(firm.Country, good) : _goods.PriceOf(good, firm.Region);

        /// <summary>What buying this much of a material at once costs where a business is, in thousandths of a unit.</summary>
        public Money MaterialCost(Firm firm, int good, long amount) => firm.IsAbroad ? Trade!.CostOf(firm.Country, good, amount) : _goods.CostOf(good, firm.Region, amount);

        private static FirmOutcome HomeOnly(Firm firm, string what, out string message)
        {
            message = what + " only works for businesses at home, and " + firm.Name + " is abroad.";
            return FirmOutcome.NotAvailable;
        }

        // ---- Offers ----------------------------------------------------------------------------------------

        private string NewManager(int country)
        {
            if (country < 0) return Pick(_settings.ManagerNames, _rng);
            (IReadOnlyList<string> families, IReadOnlyList<string> first) = PeopleOf!(country);
            return Pick(first, _abroad) + " " + Pick(families, _abroad);
        }

        /// <summary>In every country somebody sells a business. One new offer a day at most, so a new game or an old save fills up within weeks.</summary>
        private void StepOffersAbroad(GameDate today)
        {
            if (!WorksAbroad) return;
            int count = Trade!.Settings.Countries.Count;
            var offered = new bool[count];
            for (int i = _firms.Count - 1; i >= 0; i--)
            {
                Firm firm = _firms[i];
                if (!firm.IsAbroad || firm.Owner != null) continue;
                if (today < firm.ListedUntil)
                {
                    offered[firm.Country] = true;
                    continue;
                }

                // Someone there bought it.
                _ledger.Transfer(firm.Account, _outside, CashOf(firm));
                _firms.RemoveAt(i);
            }
            int first = (int)_abroad.NextBelow(count);
            for (int i = 0; i < count; i++)
            {
                int country = (first + i) % count;
                if (offered[country]) continue;
                Firm firm = Create(today, false, country);
                PutUpForSale(firm, today);
                firm.ListedUntil = today.AddDays(ListedAbroad + _abroad.NextBelow(ListedAbroadLonger));
                return;
            }
        }
    }
}
