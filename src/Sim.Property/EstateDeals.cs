using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>What an owner outside the game wants for a lot.</summary>
    public readonly struct Listing
    {
        public readonly int Lot;

        /// <summary>True if there is a sign outside. An owner who does not want to sell asks for much more.</summary>
        public readonly bool ForSale;
        public readonly Money Asking;

        /// <summary>The lowest price the owner would take. The game never shows it.</summary>
        internal readonly Money Lowest;

        /// <summary>How many days the sign has been up, and how much the owner has taken off the first price since then.</summary>
        public readonly int Days;
        public readonly Money Cut;

        public Listing(int lot, bool forSale, Money asking, Money lowest, int days = 0, Money cut = default)
        {
            Lot = lot;
            ForSale = forSale;
            Asking = asking;
            Lowest = lowest;
            Days = days;
            Cut = cut;
        }
    }

    public enum OfferAnswer
    {
        Accepted = 0,

        /// <summary>The owner named a price they would take.</summary>
        Counter = 1,
        Refused = 2,

        /// <summary>The owner said no a short while ago.</summary>
        NotTalking = 3,
    }

    /// <summary>Buying and selling: listings, offers and auctions.</summary>
    public sealed partial class Estate
    {
        public const int OfferDays = 14;
        private const int QuietDays = 30;

        /// <summary>Every lot gets a new chance of a sign after this many days, and a sign stays up for the second number of days.</summary>
        private const int SaleDays = 183;
        private const int DaysOnMarket = 92;
        private const int FirstAuctionDay = 8;
        private const int AuctionDays = 18;

        /// <summary>What a buyer who pays at once gives, as a part of the value.</summary>
        public static readonly Fix QuickPart = Fix.Ratio(85, 100);
        private static readonly Fix OnMarket = Fix.Ratio(9, 100);

        /// <summary>A city has only ten ranches outside, so more of them have a sign: about two at any time.</summary>
        private static readonly Fix RanchOnMarket = Fix.Ratio(45, 100);

        /// <summary>What an owner who has to sell asks, against others, and how much further down they go.</summary>
        private static readonly Fix HurryAsks = Fix.Ratio(94, 100), HurryGives = Fix.Ratio(4, 100);

        // ---- Buying ----------------------------------------------------------------------------------------

        /// <summary>
        /// What the owner of a lot asks today. It follows from the seed and the day, so everyone who looks sees
        /// the same signs. Only for lots without an owner in the game.
        /// </summary>
        public Listing ListingOf(Holding holding)
        {
            if (LeasebackOf(holding.Lot) is Leaseback deal) return new Listing(holding.Lot, true, deal.Price, deal.Price);
            if (CallOf(holding.Lot) is OwnersCall call) return new Listing(holding.Lot, true, call.Price, call.Price);
            bool forSale = SignOf(holding, out Rng rng, out int days, out KnownOwner? known);
            Fix ask = forSale ? Fix.Ratio(97 + rng.NextBelow(16), 100) : Fix.Ratio(118 + rng.NextBelow(35), 100);
            if (known != null) ask *= known.Value.Hurries ? HurryAsks : known.Value.Asks;
            Fix give = Fix.Ratio(930 + rng.NextBelow(71), 1_000);
            if (known?.Hurries == true) give -= HurryGives;
            Money value = ValueOf(holding), asking = Rounded(value * ask), lowest = Rounded(asking * give);
            if (!forSale) return new Listing(holding.Lot, false, asking, lowest);

            // Owners who began too high come down after a while. What they would take in the end was never more than that.
            Fix off = Fix.Zero;
            for (int cut = 0; cut < 2; cut++)
            {
                bool cuts = rng.Chance(ask > Fix.One ? Fix.Ratio(45, 100) : Fix.Ratio(10, 100));
                long day = 25 + 32 * cut + rng.NextBelow(20), part = 15 + rng.NextBelow(26);
                if (cuts && days >= day) off += Fix.Ratio(part, 1_000);
            }
            Money now = off == Fix.Zero ? asking : Rounded(value * (ask - off));
            return new Listing(holding.Lot, true, now, Money.Min(lowest, now), days, asking - now);
        }

        /// <summary>True if a sign stands outside, without working out what the lot is worth.</summary>
        public bool HasSign(Holding holding) => IsFixed(holding.Lot) || SignOf(holding, out _, out _, out _);

        private bool SignOf(Holding holding, out Rng rng, out int days, out KnownOwner? known)
        {
            known = OwnerKnown?.Invoke(holding.Lot);
            if (known is KnownOwner owner && owner.Decides && owner.Sign != default)
            {
                days = (int)Math.Max(0, _today.DayNumber - owner.Sign.DayNumber);
                rng = Rng.ForStream(_seed, "sale:" + holding.Lot + ":on " + owner.Sign.DayNumber);
                return true;
            }
            long at = _today.DayNumber + holding.Lot * 37L % SaleDays;
            days = (int)(at % SaleDays);
            rng = Rng.ForStream(_seed, "sale:" + holding.Lot + ":" + at / SaleDays);
            GameDate since = known?.Since ?? holding.Since;
            bool newOwner = since != default && _today.DayNumber - since.DayNumber < 365;
            return rng.Chance(_map.IsRange(LotMaker.PlaceOf(holding.Lot)) ? RanchOnMarket : OnMarket) && days < DaysOnMarket && !newOwner && known?.Decides != true;
        }

        /// <summary>
        /// When a building was last sold and for how much. For a sale in the game only the year is known. What happened before it
        /// began follows from the seed, so that it never changes.
        /// </summary>
        /// <returns>Year 0 for land nobody has sold.</returns>
        public (int Year, Money Price) LastSaleOf(Holding holding)
        {
            if (OwnerKnown?.Invoke(holding.Lot) is KnownOwner known && known.Paid > Money.Zero) return (known.Since.Year, known.Paid);
            if (holding.Since != default) return (holding.Since.Year, Money.Zero);
            Lot lot = GroundOf(holding);
            if (lot.Building < 0) return (0, Money.Zero);
            Rng rng = Rng.ForStream(_seed, "sold:" + holding.Lot);
            int year = Math.Max(lot.YearBuilt, Lots.FirstYear - 1 - (int)rng.NextBelow(24));
            Fix luck = Fix.Ratio(88 + rng.NextBelow(25), 100), price = Market.FirstPriceOf(lot.Neighborhood, _map.Buildings[lot.Building].Use) * _map.Buildings[lot.Building].Luxury * (_map.SeaOf(lot)?.Price ?? Fix.One);
            Money sold = Total(price * PartOfCity(lot.Neighborhood, _map.Buildings[lot.Building]) * lot.Quality * luck, lot.Area);
            if (IsRange(lot)) sold += RangeValue(lot) * (luck * Market.FirstPriceOf(lot.Neighborhood, 0) / Market.Of(lot.Neighborhood, 0).Price);

            // Prices rose about four in a hundred each year.
            for (int back = Lots.FirstYear; back > year; back--) sold *= Fix.Ratio(962, 1_000);
            return (year, Rounded(sold));
        }

        /// <summary>Three leading digits, the way prices are written on a sign.</summary>
        public static Money Rounded(Money amount)
        {
            long step = 100_00;
            while (amount.Cents / step >= 1_000) step *= 10;
            return Money.FromCents(Math.Max(step, (amount.Cents + step / 2) / step * step));
        }

        /// <summary>The price at which the owner says yes at once: the one asked, or a lower one named in answer to an offer.</summary>
        public Money PriceNow(Listing listing)
        {
            foreach (Refusal item in _refusals)
            {
                if (item.Lot == listing.Lot) return Money.Min(item.Wants, listing.Asking);
            }
            return listing.Asking;
        }

        /// <summary>The same for someone who sits down with the owner. A company that sells its building names one price for all.</summary>
        public Money PriceNow(Listing listing, Fix visit)
        {
            Money price = PriceNow(listing);
            return visit == Fix.Zero || IsFixed(listing.Lot) ? price : Rounded(price * (Fix.One - visit));
        }

        private static Money LowestOf(Listing listing, Fix off) => Rounded(listing.Lowest * (Fix.One - off));

        /// <summary>A price that the owner should say yes to, guessed from below by somebody who knows the owners there.</summary>
        /// <param name="off">Everything that talking and visiting get off the price.</param>
        /// <param name="guess">How far above the lowest price the guess lies.</param>
        public Money LikelyPrice(Listing listing, Fix off, Fix guess)
        {
            Money price = PriceNow(listing, off);
            return !IsTalking(listing.Lot) ? price : Money.Min(price, Rounded(LowestOf(listing, off) * (Fix.One + guess)));
        }

        /// <summary>News moves all prices in a city overnight. Nobody stands by a price named before.</summary>
        public void MovePrices(int city, Fix move)
        {
            if (move == Fix.Zero) return;
            Market.MovePrices(city, move);
            _refusals.RemoveAll(item => CityOf(item.Lot) == city);
            foreach (Holding holding in _holdings) if (CityOf(holding.Lot) == city) holding.Offer = Money.Zero;
        }

        public int CityOf(int lot) => _map.Neighborhoods[LotMaker.PlaceOf(lot)].City;

        /// <summary>A new owner does not know what the last one said.</summary>
        public void ForgetTalks(int lot) => _refusals.RemoveAll(item => item.Lot == lot);

        public bool IsTalking(int lot) => !_refusals.Exists(item => item.Lot == lot);

        /// <summary>Puts an offer to an owner outside the game. After a no, or once a price was named, only that price or more will do for a while.</summary>
        /// <param name="talks">How much a good negotiator gets off, as a part of the price.</param>
        /// <param name="visit">What the owner takes off for someone who sits down with them, as a part of the price.</param>
        public OfferAnswer Ask(Holding holding, Money offer, Fix talks, Fix visit, out Money wants)
        {
            Listing listing = ListingOf(holding);
            wants = PriceNow(listing, visit);
            if (offer >= wants) return OfferAnswer.Accepted;
            if (!IsTalking(holding.Lot)) return OfferAnswer.NotTalking;
            Money lowest = Money.Min(wants, LowestOf(listing, talks + visit));
            if (offer >= lowest) return OfferAnswer.Accepted;

            // A fair offer gets a price in return, between the lowest and the one asked.
            bool isFair = offer >= listing.Asking * Fix.Ratio(85, 100);
            if (isFair) wants = Rounded((lowest + wants) * Half);

            // The price named is kept as it would be without a visit, so that it stays right for whoever comes later.
            _refusals.Add(new Refusal(holding.Lot, _today.AddDays(QuietDays), isFair && visit > Fix.Zero && !IsFixed(holding.Lot) ? wants * (Fix.One / (Fix.One - visit)) : isFair ? wants : listing.Asking));
            return isFair ? OfferAnswer.Counter : OfferAnswer.Refused;
        }

        // ---- Selling ---------------------------------------------------------------------------------------

        public Money QuickPrice(Holding holding) => ValueOf(holding) * QuickPart;

        /// <summary>How eager buyers are here, as a part of the price: above zero after a good year and below after a bad one.</summary>
        public Fix MoodAt(Holding holding)
        {
            BuildingKind? kind = KindOf(holding);
            Fix trend = Market.Of(LotMaker.PlaceOf(holding.Lot), kind?.Use ?? 0).Trend;
            return Fix.Clamp(trend * Fix.Ratio(3, 10), Fix.Ratio(-5, 100), Fix.Ratio(3, 100));
        }

        private void LookForBuyer(Holding holding, ActorId owner)
        {
            if (holding.Offer > Money.Zero && _today > holding.OfferUntil) holding.Offer = Money.Zero;
            if (!_rng.Chance(Fix.Ratio(35, 100))) return;
            Money offer = Rounded(ValueOf(holding) * (Fix.Ratio(96, 100) + MoodAt(holding) + _rng.NextNormal() * Fix.Ratio(4, 100)));
            if (offer >= holding.Asking)
            {
                Events.Add(new EstateEvent(EstateEventKind.SaleAgreed, holding, owner, holding.Asking));
                return;
            }
            if (offer <= holding.Offer || offer < holding.Asking * Fix.Ratio(85, 100)) return;
            holding.Offer = offer;
            holding.OfferUntil = _today.AddDays(OfferDays);
            Events.Add(new EstateEvent(EstateEventKind.OfferCame, holding, owner, offer));
        }

        // ---- Auctions --------------------------------------------------------------------------------------

        public Auction? AuctionOf(int lot) => _auctions.Find(item => item.Lot == lot);

        /// <summary>On the first of each month every city names the lots its banks will sell. There are more of them in bad years.</summary>
        private void DrawAuctions()
        {
            int spare = _macro.PublicGap < Fix.Ratio(-15, 1_000) ? 3 : 2;
            for (int c = 0; c < _map.Cities.Count; c++)
            {
                City city = _map.Cities[c];
                bool abroad = _map.IsAbroad(c);
                Rng rng = abroad ? _abroad : _rng;
                for (long left = 1 + rng.NextBelow(abroad ? Market.EconomyOf(c).Gap < Fix.Ratio(-15, 1_000) ? 3 : 2 : spare); left > 0; left--)
                {
                    IReadOnlyList<Lot> lots = Lots.In(city.First + (int)rng.NextBelow(MapSettings.PerCity));
                    Holding holding = Of(lots[(int)rng.NextBelow(lots.Count)]);
                    int day = FirstAuctionDay + (int)rng.NextBelow(AuctionDays);
                    if (holding.Owner != null || AuctionOf(holding.Lot) != null || IsFixed(holding.Lot) || day <= _today.Day || OwnerKnown?.Invoke(holding.Lot) != null) continue;
                    _auctions.Add(new Auction { Lot = holding.Lot, Day = GameDate.Of(_today.Year, _today.Month, day), Start = Rounded(ValueOf(holding) * Fix.Ratio(65, 100)), Forced = true });
                }
            }
        }

        /// <summary>Puts a person's lot up for auction in a month.</summary>
        public Auction PutUp(Holding holding, bool forced)
        {
            _auctions.RemoveAll(item => item.Lot == holding.Lot);
            var auction = new Auction { Lot = holding.Lot, Day = _today.AddDays(30), Start = Rounded(ValueOf(holding) * Fix.Ratio(forced ? 65 : 80, 100)), Forced = forced };
            _auctions.Add(auction);
            return auction;
        }

        public void CallOff(int lot) => _auctions.RemoveAll(item => item.Lot == lot);

        public void PlaceBid(Auction auction, ActorId person, Money most)
        {
            auction.Bids.RemoveAll(bid => bid.Person == person);
            if (most > Money.Zero) auction.Bids.Add(new Bid(person, most));
        }

        /// <summary>True if the person can pay what they bid for a lot. The world sets this.</summary>
        public Func<ActorId, int, Money, bool>? CanPay { get; set; }

        /// <summary>Somebody known by name who owns a lot, or null. The world sets this.</summary>
        public Func<int, KnownOwner?>? OwnerKnown { get; set; }

        /// <summary>What rivals bid where a person bids. The world sets this.</summary>
        public Func<Auction, Holding, List<NamedBid>>? RivalBids { get; set; }

        private void HoldAuctions()
        {
            for (int i = 0; i < _auctions.Count; i++)
            {
                Auction auction = _auctions[i];
                if (auction.Day > _today) continue;
                _auctions.RemoveAt(i--);
                Hold(auction);
            }
        }

        private void Hold(Auction auction)
        {
            Holding holding = Find(auction.Lot)!;
            Money value = ValueOf(holding), best = Money.Zero, second = Money.Zero;
            ActorId? winner = null;
            int rival = 0, beaten = 0;
            Money strongest = Money.Zero;
            for (long left = 2 + _rng.NextBelow(4); left > 0; left--)
                Take(null, value * (Fix.Ratio(87, 100) + MoodAt(holding) + _rng.NextNormal() * Fix.Ratio(6, 100)));
            foreach (Bid bid in auction.Bids)
            {
                if (bid.Person != holding.Owner && (CanPay == null || CanPay(bid.Person, auction.Lot, bid.Most))) Take(bid.Person, bid.Most);
            }
            if (auction.Bids.Count > 0 && RivalBids != null)
            {
                foreach (NamedBid bid in RivalBids(auction, holding))
                {
                    if (bid.Most >= auction.Start && bid.Most > strongest) (strongest, beaten) = (bid.Most, bid.Rival);
                    Take(null, bid.Most, bid.Rival);
                }
            }
            Money price = Money.Min(best, Money.Max(auction.Start, second + best * Fix.Ratio(1, 200)));
            bool sold = best >= auction.Start;
            if (!sold && auction.Forced && holding.Owner != null)
            {
                // The bank keeps what nobody wants, at the starting price.
                sold = true;
                winner = null;
                rival = 0;
                price = auction.Start;
            }
            foreach (Bid bid in auction.Bids)
            {
                if (!sold || bid.Person != winner) Events.Add(new EstateEvent(EstateEventKind.AuctionLost, holding, bid.Person, sold ? price : Money.Zero, rival: sold ? rival : 0));
            }
            if (!sold)
            {
                if (holding.Owner is ActorId seller) Events.Add(new EstateEvent(EstateEventKind.AuctionFailed, holding, seller, best));
                return;
            }
            if (holding.Owner is ActorId owner) Events.Add(new EstateEvent(EstateEventKind.SaleAgreed, holding, owner, price));
            if (winner is ActorId person) Events.Add(new EstateEvent(EstateEventKind.AuctionWon, holding, person, price, rival: beaten));

            void Take(ActorId? who, Money most, int named = 0)
            {
                if (most > best)
                {
                    second = best;
                    best = most;
                    winner = who;
                    rival = named;
                }
                else if (most > second) second = most;
            }
        }
    }
}
