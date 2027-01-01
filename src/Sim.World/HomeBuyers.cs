using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Why somebody sells a home or a building.</summary>
    public enum LotReason
    {
        None = 0,

        /// <summary>They have had it long enough.</summary>
        Moves = 1,

        /// <summary>It gained as much as they hoped for.</summary>
        Gain = 2,

        /// <summary>Prices fall there and they are afraid.</summary>
        Fear = 3,

        /// <summary>They lost most of their money on the stock market.</summary>
        Broke = 4,
    }

    /// <summary>A home or a building that belongs to a private investor or a hedge fund.</summary>
    public struct OwnedLot
    {
        public int Lot;

        /// <summary>One more than the number of a private investor, or below zero for a hedge fund. See <see cref="HomeBuyers.PersonOf"/>.</summary>
        public int Who;

        /// <summary>The day it was bought, and the day the sign went up, or 0 without a sign. Both as day numbers.</summary>
        public int Since, Sign;
        public LotReason Why;
        public Money Paid;
    }

    /// <summary>A sale that somebody known by name had a part in.</summary>
    public readonly struct LotDeal
    {
        public readonly int Lot;
        public readonly GameDate Date;
        public readonly Money Price;

        /// <summary>Who bought and who sold, written like <see cref="OwnedLot.Who"/>. 0 for somebody the game does not follow.</summary>
        public readonly int Buyer, Seller;

        /// <summary>Their names on that day, as numbers, because somebody else may have their place today.</summary>
        public readonly int BuyerName, SellerName;

        public LotDeal(int lot, GameDate date, Money price, int buyer, int buyerName, int seller, int sellerName)
        {
            Lot = lot;
            Date = date;
            Price = price;
            Buyer = buyer;
            BuyerName = buyerName;
            Seller = seller;
            SellerName = sellerName;
        }
    }

    /// <summary>
    /// The private investors and hedge funds of the stock market as owners of homes and buildings: what they have, when they put
    /// up a sign, and what they buy. Their property is counted apart from what they have at their brokers, and no money of the
    /// books moves, because everyone they deal with is outside the game too.
    /// </summary>
    public sealed class HomeBuyers
    {
        /// <summary>The player, in a sale.</summary>
        public const int You = int.MaxValue;
        public const int DealsKept = 300;

        private const int Homes = 0, FundYears = 8, ReviewDays = 30, DaysInYear = 365, SignDays = 150, Tries = 60, FirstTries = 160, DaysToHaggle = 12;

        /// <summary>One in so many buyers looks where the player lives, and one in so many owners was there from the start.</summary>
        private const int LookNear = 8, StartNear = 18;

        /// <summary>What is missing against the usual number of owners is made up for within about so many days.</summary>
        private const int DaysToFill = 45;
        private static readonly Fix Unhurried = Fix.Ratio(22, 1_000), Hurried = Fix.Ratio(35, 1_000), LeastOfBudget = Fix.Ratio(30, 100);
        private static readonly Fix OneSale = Fix.Ratio(4, 10_000), MostPull = Fix.Ratio(3, 1_000);

        /// <summary>The part of its money that a hedge fund puts into one building at most.</summary>
        private static readonly Fix FundPart = Fix.Ratio(4, 100);

        private readonly InvestorsSettings _settings;
        private readonly Estate _estate;
        private readonly Investors _people;
        private readonly HedgeFunds _funds;
        private readonly Func<Fix> _priceLevel;
        private readonly Func<Holding, bool> _mayTake;
        private readonly Rng _rng;

        private readonly List<OwnedLot> _owned = new List<OwnedLot>();
        private readonly List<LotDeal> _deals = new List<LotDeal>();

        /// <summary>For each city, how many more they bought than sold there this month.</summary>
        private readonly List<long> _net = new List<long>();
        private int _wanted = -1;
        private long _wantedOn;

        /// <param name="mayTake">Whether a lot is free to be sold at all: nobody in the books owns it, and there is no auction and no building site.</param>
        public HomeBuyers(InvestorsSettings settings, Estate estate, Investors people, HedgeFunds funds, Func<Fix> priceLevel, Func<Holding, bool> mayTake, Rng rng)
        {
            _settings = settings;
            _estate = estate;
            _people = people;
            _funds = funds;
            _priceLevel = priceLevel;
            _mayTake = mayTake;
            _rng = rng;
            for (int i = 0; i < estate.Map.HomeCities; i++) _net.Add(0);
        }

        // ---- Looking ---------------------------------------------------------------------------------------

        public static int CodeOfPerson(int person) => person + 1;
        public static int CodeOfFund(int fund) => -1 - fund;
        public static bool IsPerson(int who) => who > 0 && who != You;
        public static bool IsFund(int who) => who < 0;
        public static int PersonOf(int who) => who - 1;
        public static int FundOf(int who) => -1 - who;

        /// <summary>Everything they own, in the order of the lot numbers.</summary>
        public IReadOnlyList<OwnedLot> Owned => _owned;

        /// <summary>The last sales, the oldest first.</summary>
        public IReadOnlyList<LotDeal> Deals => _deals;

        private int IndexOf(int lot)
        {
            int low = 0, high = _owned.Count - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                if (_owned[middle].Lot == lot) return middle;
                if (_owned[middle].Lot < lot) low = middle + 1;
                else high = middle - 1;
            }
            return ~low;
        }

        public OwnedLot? Find(int lot)
        {
            int at = IndexOf(lot);
            return at < 0 ? (OwnedLot?)null : _owned[at];
        }

        public List<OwnedLot> LotsOf(int who)
        {
            var found = new List<OwnedLot>();
            foreach (OwnedLot item in _owned) if (item.Who == who) found.Add(item);
            return found;
        }

        /// <summary>What somebody has a mind to pay for one home or building at most.</summary>
        public Money BudgetOf(int who)
        {
            if (IsFund(who)) return _funds.WorthOf(_funds.Funds[FundOf(who)]) * FundPart;
            int person = PersonOf(who);
            InvestorStyle kind = _people.KindOf(person);
            Fix place = kind.Most <= kind.Least ? Fix.Zero : Fix.Clamp(Fix.Ratio((_people.StartOf(person) - kind.Least).Cents, (kind.Most - kind.Least).Cents), Fix.Zero, Fix.One);

            // The root, because banks lend to people who have little too, and few have much.
            return (kind.Lots!.Least + (kind.Lots.Dearest - kind.Lots.Least) * FixMath.Sqrt(place)) * _priceLevel();
        }

        private int MostOf(int who) => IsFund(who) ? _settings.Funds[FundOf(who)].Buildings : _people.KindOf(PersonOf(who)).Lots?.Most ?? 0;

        private int CountOf(int who)
        {
            int count = 0;
            foreach (OwnedLot item in _owned) if (item.Who == who) count++;
            return count;
        }

        private int NameOf(int who) => IsPerson(who) ? _people.NameOf(PersonOf(who)) : IsFund(who) ? _funds.Funds[FundOf(who)].Round : 0;

        /// <summary>What an owner who is known by name wants, for whoever asks them.</summary>
        public KnownOwner? Known(int lot)
        {
            int at = IndexOf(lot);
            if (at < 0) return null;
            OwnedLot item = _owned[at];
            bool hurry = item.Why == LotReason.Fear || item.Why == LotReason.Broke;
            return new KnownOwner(GameDate.FromDayNumber(item.Since), Fix.One, item.Paid, true, item.Sign == 0 ? default : GameDate.FromDayNumber(item.Sign), item.Sign != 0 && hurry);
        }

        // ---- Beginning -------------------------------------------------------------------------------------

        /// <summary>Gives every kind of investor the homes and buildings that such people have.</summary>
        /// <param name="near">The city where the player lives.</param>
        public void Begin(GameDate today, int near)
        {
            for (int person = 0; person < _people.Count; person++)
            {
                LotStyle? style = _people.KindOf(person).Lots;
                if (style == null || !_rng.Chance(style.Owns)) continue;
                int city = _rng.NextBelow(StartNear) == 0 ? near : (int)_rng.NextBelow(_net.Count);
                Settle(CodeOfPerson(person), 1 + (int)_rng.NextBelow(1 + _rng.NextBelow(style.Most)), style, today, city);
            }
            for (int fund = 0; fund < _settings.Funds.Count; fund++)
            {
                if (_funds.Funds[fund].IsOpen) Settle(CodeOfFund(fund), _settings.Funds[fund].Buildings, null, today, -1);
            }
        }

        private void Settle(int who, int count, LotStyle? style, GameDate today, int city)
        {
            for (; count > 0; count--)
            {
                int where = city < 0 || _rng.NextBelow(4) == 0 ? (int)_rng.NextBelow(_net.Count) : city;
                if (!(Look(who, where, false) is Holding holding)) continue;
                int days = 30 + (int)_rng.NextBelow((style?.Years ?? FundYears) * DaysInYear * 2);

                // Prices rose about four in a hundred each year.
                Money paid = Estate.Rounded(_estate.RoughValueOf(holding) * FixMath.Exp(Fix.Ratio(-days, DaysInYear) * Fix.Ratio(39, 1_000)) * Fix.Ratio(90 + _rng.NextBelow(21), 100));

                // Whoever likes to sell at a gain would have sold already if it were much larger than that.
                if (style != null && style.TakesGain > Fix.Zero) paid = Money.Max(paid, Estate.Rounded(_estate.RoughValueOf(holding) * (Fix.One / (Fix.One + style.TakesGain))));
                Add(new OwnedLot { Lot = holding.Lot, Who = who, Since = checked((int)(today.DayNumber - days)), Paid = paid });
            }
        }

        private void Add(OwnedLot item)
        {
            int at = IndexOf(item.Lot);
            if (at >= 0) _owned[at] = item;
            else _owned.Insert(~at, item);
        }

        // ---- Buying ----------------------------------------------------------------------------------------

        private static bool Suits(LotStyle? style, BuildingKind kind) =>
            style == null ? kind.Units > 1 || kind.Use != Homes : style.Looks == LotLook.Home ? kind.Use == Homes && kind.Units == 1 : style.Looks == LotLook.Hot || kind.Units > 1 || kind.Use != Homes || style.Looks == LotLook.Cheap;

        /// <summary>Goes through some buildings of a city and returns the one that fits best, or null.</summary>
        /// <param name="signs">True to look for a sign first. Otherwise only what belongs to nobody known by name.</param>
        private Holding? Look(int who, int city, bool signs)
        {
            LotStyle? style = IsFund(who) ? null : _people.KindOf(PersonOf(who)).Lots;
            Money budget = BudgetOf(who), least = budget * LeastOfBudget, best = Money.Zero;
            bool large = style == null || style.Looks == LotLook.Cheap;
            Holding? found = null, spare = null;
            for (int left = signs ? Tries : large ? Tries / 2 : FirstTries; left > 0; left--)
            {
                IReadOnlyList<Lot> lots = _estate.Lots.In(_estate.Map.Cities[city].First + (int)_rng.NextBelow(MapSettings.PerCity));
                Lot lot = lots[(int)_rng.NextBelow(lots.Count)];
                if (lot.Building < 0) continue;
                Holding holding = _estate.Of(lot);
                if (!(_estate.KindOf(holding) is BuildingKind kind) || !Suits(style, kind)) continue;
                Money value = _estate.RoughValueOf(holding);
                if (value > budget || value < (large ? best : least) || !_mayTake(holding)) continue;
                int at = IndexOf(holding.Lot);
                bool sign = signs && (at >= 0 ? _owned[at].Sign != 0 && _owned[at].Who != who : _estate.HasSign(holding));
                if (at >= 0 && !sign) continue;
                if (signs && !sign)
                {
                    spare ??= holding;
                    continue;
                }
                found = holding;
                best = value;
                if (!large) break;
            }
            return found ?? spare;
        }

        /// <summary>Where somebody looks: most stay where they are, some go where prices rise, where they are low, or where rents are high.</summary>
        private int CityFor(int who, int near)
        {
            if (_rng.NextBelow(LookNear) == 0) return near;
            LotStyle? style = IsFund(who) ? null : _people.KindOf(PersonOf(who)).Lots;
            if (style != null && style.Looks == LotLook.Home || _rng.NextBelow(3) == 0)
            {
                foreach (OwnedLot item in _owned) if (item.Who == who) return _estate.CityOf(item.Lot);
                return (int)_rng.NextBelow(_net.Count);
            }
            int best = -1;
            Fix most = Fix.Zero;
            for (int i = 0; i < 6; i++)
            {
                int city = (int)_rng.NextBelow(_net.Count), place = _estate.Map.Cities[city].First + (int)_rng.NextBelow(MapSettings.PerCity);
                Space space = _estate.Market.Of(place, Homes);
                Fix likes = style == null || style.Looks == LotLook.Rent ? space.RentYield : style.Looks == LotLook.Hot ? space.Trend : _estate.Market.FirstPriceOf(place, Homes) / space.Price;
                if (best >= 0 && likes <= most) continue;
                best = city;
                most = likes;
            }
            return best;
        }

        /// <summary>Counts who owns fewer homes than usual. New buyers come from there.</summary>
        private int[] Missing(out int all)
        {
            int kinds = _settings.Kinds.Count;
            var missing = new int[kinds + 1];
            for (int k = 0; k < kinds; k++)
            {
                InvestorStyle kind = _settings.Kinds[k];

                // Between one and the most, small numbers more often than large ones: a quarter of the way on average.
                if (kind.Lots != null) missing[k] = (int)((Fix.FromInt(_people.Count) * Fix.Ratio(kind.Share, 1_000) * kind.Lots.Owns * (Fix.One + Fix.Ratio(kind.Lots.Most - 1, 4))).Raw / Fix.Scale);
            }
            for (int f = 0; f < _settings.Funds.Count; f++) if (_funds.Funds[f].IsOpen && !_funds.Funds[f].IsClosing) missing[kinds] += _settings.Funds[f].Buildings;
            foreach (OwnedLot item in _owned) missing[IsFund(item.Who) ? kinds : _people.StyleOf(PersonOf(item.Who))]--;
            all = 0;
            for (int k = 0; k <= kinds; k++) all += missing[k] = Math.Max(0, missing[k]);
            return missing;
        }

        /// <summary>Somebody who has room for one more, or 0.</summary>
        private int SomeBuyer(int[] missing, int all)
        {
            if (all <= 0) return 0;
            int kind = 0;
            for (long left = _rng.NextBelow(all); left >= missing[kind]; kind++) left -= missing[kind];
            for (int tries = 0; tries < 400; tries++)
            {
                int who;
                if (kind == _settings.Kinds.Count)
                {
                    int fund = (int)_rng.NextBelow(_settings.Funds.Count);
                    if (_settings.Funds[fund].Buildings == 0 || !_funds.Funds[fund].IsOpen || _funds.Funds[fund].IsClosing) continue;
                    who = CodeOfFund(fund);
                }
                else
                {
                    int person = (int)_rng.NextBelow(_people.Count);
                    if (_people.StyleOf(person) != kind) continue;
                    who = CodeOfPerson(person);
                }
                if (CountOf(who) < MostOf(who)) return who;
            }
            return 0;
        }

        /// <summary>Somebody known by name who could pay a price for a building and would like it, or 0. Often it is a stranger.</summary>
        public int BuyerFor(Holding holding, Money price)
        {
            if (IsAbroad(holding.Lot) || !(_estate.KindOf(holding) is BuildingKind kind) || _rng.NextBelow(5) < 2) return 0;
            int[] missing = Missing(out int all);
            for (int tries = 0; tries < 12; tries++)
            {
                int who = SomeBuyer(missing, all);
                if (who == 0) return 0;
                Money budget = BudgetOf(who);
                if (price <= budget && price >= budget * LeastOfBudget && Suits(IsFund(who) ? null : _people.KindOf(PersonOf(who)).Lots, kind)) return who;
            }
            return 0;
        }

        // ---- Changing hands --------------------------------------------------------------------------------

        /// <summary>They buy and sell at home only.</summary>
        private bool IsAbroad(int lot) => _estate.Map.IsAbroad(_estate.CityOf(lot));

        /// <summary>Writes down a sale. A buyer known by name has it from now on, and anyone else makes it leave the list.</summary>
        public void Sold(int lot, Money price, int buyer, int seller, GameDate today)
        {
            if (IsAbroad(lot)) return;
            int at = IndexOf(lot);
            if (at >= 0 && seller == 0) seller = _owned[at].Who;
            if (IsPerson(buyer) || IsFund(buyer)) Add(new OwnedLot { Lot = lot, Who = buyer, Since = checked((int)today.DayNumber), Paid = price });
            else if (at >= 0) _owned.RemoveAt(at);
            if (buyer == 0 && seller == 0) return;
            _deals.Add(new LotDeal(lot, today, price, buyer, NameOf(buyer), seller, NameOf(seller)));
            if (_deals.Count > DealsKept) _deals.RemoveRange(0, _deals.Count - DealsKept);
            int city = _estate.CityOf(lot);
            if (IsPerson(buyer) || IsFund(buyer)) _net[city]++;
            if (IsPerson(seller) || IsFund(seller)) _net[city]--;
        }

        /// <summary>Somebody in the books got the lot, or the bank did.</summary>
        public void Lose(int lot)
        {
            int at = IndexOf(lot);
            if (at >= 0) _owned.RemoveAt(at);
            if (_wanted == lot) _wanted = -1;
        }

        /// <summary>Somebody gave up, or a fund closed. What they had goes to people nobody follows.</summary>
        public void Forget(int who) => _owned.RemoveAll(item => item.Who == who);

        /// <summary>The player got a price for this lot and did not say yes.</summary>
        public void Want(int lot, GameDate today)
        {
            _wanted = lot;
            _wantedOn = today.DayNumber;
        }

        // ---- Every day -------------------------------------------------------------------------------------

        /// <param name="near">The city where the player lives.</param>
        /// <returns>The sale of a lot that the player haggled over, if somebody was quicker.</returns>
        public LotDeal? StepDay(GameDate today, int near)
        {
            if (today.Day == 1) PullPrices();
            int day = checked((int)today.DayNumber);
            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i].Sign == 0)
                {
                    if ((_owned[i].Lot + day) % ReviewDays == 0) Review(i, day);
                }
                else if (day - _owned[i].Sign > SignDays) SetSign(i, 0, LotReason.None);
            }
            int[] missing = Missing(out int all);
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (i < _owned.Count && _owned[i].Sign != 0 && _owned[i].Sign < day) TrySell(_owned[i], today);
            }
            Fix comes = Fix.Ratio(all, DaysToFill);
            for (; comes > Fix.Zero; comes -= Fix.One)
            {
                if (comes < Fix.One && !_rng.Chance(comes)) break;
                int who = SomeBuyer(missing, all);
                if (who == 0 || !(Look(who, CityFor(who, near), true) is Holding holding)) continue;
                Listing listing = _estate.ListingOf(holding);
                Money price = Estate.Rounded(listing.ForSale ? listing.Asking * Fix.Ratio(95 + _rng.NextBelow(6), 100) : _estate.ValueOf(holding) * Fix.Ratio(97 + _rng.NextBelow(14), 100));
                _estate.ForgetTalks(holding.Lot);
                Sold(holding.Lot, price, who, 0, today);
            }
            return TakeWanted(today);
        }

        private void SetSign(int at, int day, LotReason why)
        {
            OwnedLot item = _owned[at];
            item.Sign = day;
            item.Why = why;
            _owned[at] = item;
        }

        /// <summary>About once a month an owner thinks about selling.</summary>
        private void Review(int at, int day)
        {
            OwnedLot item = _owned[at];
            LotStyle? style = IsFund(item.Who) ? null : _people.KindOf(PersonOf(item.Who)).Lots;
            if (!(_estate.Find(item.Lot) is Holding holding) || !_mayTake(holding) || _estate.KindOf(holding) is not BuildingKind kind) return;
            LotReason why = LotReason.None;
            if (style != null && style.TakesGain > Fix.Zero && _estate.RoughValueOf(holding) >= item.Paid * (Fix.One + style.TakesGain))
            {
                if (_rng.Chance(Fix.Ratio(30, 100))) why = LotReason.Gain;
            }
            if (why == LotReason.None && style != null && style.Fears > Fix.Zero && _estate.Market.Of(LotMaker.PlaceOf(item.Lot), kind.Use).Trend <= -style.Fears && _rng.Chance(Fix.Ratio(30, 100))) why = LotReason.Fear;
            if (why == LotReason.None && IsPerson(item.Who) && _people.WorthOf(PersonOf(item.Who)) < _people.PutInBy(PersonOf(item.Who)) * Fix.Ratio(35, 100) && _rng.Chance(Fix.Ratio(5, 100))) why = LotReason.Broke;
            if (why == LotReason.None && _rng.Chance(Fix.Ratio(1, 12 * (style?.Years ?? FundYears)))) why = LotReason.Moves;
            if (why != LotReason.None) SetSign(at, day, why);
        }

        private void TrySell(OwnedLot item, GameDate today)
        {
            bool hurry = item.Why == LotReason.Fear || item.Why == LotReason.Broke;
            if (!_rng.Chance(hurry ? Hurried : Unhurried) || !(_estate.Find(item.Lot) is Holding holding) || !_mayTake(holding)) return;
            Listing listing = _estate.ListingOf(holding);
            Money price = Estate.Rounded(listing.Asking * Fix.Ratio(94 + _rng.NextBelow(7), 100));
            int buyer = BuyerFor(holding, price);
            _estate.ForgetTalks(item.Lot);
            Sold(item.Lot, price, buyer == item.Who ? 0 : buyer, item.Who, today);
        }

        /// <summary>Where many of them bought in a month, others follow, and prices rise a little faster than they would have.</summary>
        private void PullPrices()
        {
            for (int city = 0; city < _net.Count; city++)
            {
                if (_net[city] != 0) _estate.Market.Pull(city, Fix.Clamp(OneSale * Fix.FromInt((int)_net[city]), -MostPull, MostPull));
                _net[city] = 0;
            }
        }

        /// <summary>An owner who named the player a price does not wait forever.</summary>
        private LotDeal? TakeWanted(GameDate today)
        {
            if (_wanted < 0 || today.DayNumber - _wantedOn < DaysToHaggle) return null;
            int lot = _wanted;
            _wanted = -1;
            if (_estate.IsTalking(lot) || !(_estate.Find(lot) is Holding holding) || !_mayTake(holding) || _rng.NextBelow(2) == 0) return null;
            Money price = _estate.PriceNow(_estate.ListingOf(holding));
            int buyer = BuyerFor(holding, price);
            if (buyer == 0 || Find(lot)?.Who == buyer) return null;
            _estate.ForgetTalks(lot);
            Sold(lot, price, buyer, 0, today);
            return _deals[_deals.Count - 1];
        }

        // ---- Saving ----------------------------------------------------------------------------------------

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            var lots = new List<long>();
            var who = new List<long>();
            var since = new List<long>();
            var paid = new List<long>();
            var signs = new List<long>();
            if (!s.Loading)
            {
                int last = 0;
                foreach (OwnedLot item in _owned)
                {
                    lots.Add(item.Lot - last);
                    last = item.Lot;
                    who.Add(item.Who);
                    since.Add(item.Since);
                    paid.Add(item.Paid.Cents);
                    signs.Add(item.Sign * 8L + (int)item.Why);
                }
            }
            s.Packed("lots", lots);
            s.Packed("who", who);
            s.Packed("since", since);
            s.Packed("paid", paid);
            s.Packed("signs", signs);
            var deals = new List<long>();
            foreach (LotDeal deal in _deals) deals.AddRange(new[] { deal.Lot, deal.Date.DayNumber, deal.Price.Cents, deal.Buyer, deal.BuyerName, deal.Seller, deal.SellerName });
            s.Packed("deals", deals);
            s.Packed("net", _net);
            _wanted = s.Value("wanted", _wanted);
            _wantedOn = s.Value("wanted_on", _wantedOn);
            if (!s.Loading) return;

            int places = _estate.Map.Neighborhoods.Count * LotMaker.NumbersPerPlace, cities = _estate.Map.HomeCities;
            bool good = who.Count == lots.Count && since.Count == lots.Count && paid.Count == lots.Count && signs.Count == lots.Count && deals.Count % DealNumbers == 0 && _net.Count <= cities && _wanted < places;
            while (_net.Count < cities) _net.Add(0);
            _owned.Clear();
            long at = 0;
            for (int i = 0; good && i < lots.Count; i++)
            {
                at += lots[i];
                good = (i == 0 || lots[i] > 0) && at >= 0 && at < places && IsKnown(who[i]) && since[i] >= 0 && since[i] <= int.MaxValue && signs[i] >= 0 && signs[i] / 8 <= int.MaxValue && signs[i] % 8 <= (int)LotReason.Broke && paid[i] >= 0;
                if (good) _owned.Add(new OwnedLot { Lot = (int)at, Who = (int)who[i], Since = (int)since[i], Paid = Money.FromCents(paid[i]), Sign = (int)(signs[i] / 8), Why = (LotReason)(signs[i] % 8) });
            }
            _deals.Clear();
            for (int i = 0; good && i < deals.Count; i += DealNumbers)
            {
                good = deals[i] >= 0 && deals[i] < places && (deals[i + 3] == You || deals[i + 3] == 0 || IsKnown(deals[i + 3])) && (deals[i + 5] == You || deals[i + 5] == 0 || IsKnown(deals[i + 5])) && deals[i + 4] >= 0 && deals[i + 4] <= Investors.Names && deals[i + 6] >= 0 && deals[i + 6] <= Investors.Names;
                if (good) _deals.Add(new LotDeal((int)deals[i], GameDate.FromDayNumber((int)deals[i + 1]), Money.FromCents(deals[i + 2]), (int)deals[i + 3], (int)deals[i + 4], (int)deals[i + 5], (int)deals[i + 6]));
            }
            if (!good) throw new ArgumentException("This save has an owner of a building who does not exist.");
        }

        private const int DealNumbers = 7;

        private bool IsKnown(long who) => who > 0 ? who <= _people.Count : who < 0 && -1 - who < _settings.Funds.Count;
    }
}
