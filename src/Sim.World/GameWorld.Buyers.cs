using System;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>The private investors and hedge funds as owners of homes and buildings, and what the player hears of them.</summary>
    public sealed partial class GameWorld
    {
        private HomeBuyers? _buyers;

        public bool HasBuyers => _buyers != null;
        public HomeBuyers Buyers => _buyers ?? throw new InvalidOperationException("Nobody known by name owns a home in this world.");

        private void MakeBuyers()
        {
            _buyers = null;
            if (_estate == null || _investors == null || !Settings.Investors!.Kinds.Exists(kind => kind.Lots != null)) return;
            _buyers = new HomeBuyers(Settings.Investors, _estate, _investors, _funds!, () => _macro.PriceLevel, MayChangeHands, Rng.ForStream(Seed, "home buyers"));
        }

        private void OpenBuyers()
        {
            MakeBuyers();
            _buyers?.Begin(Today, PlayerPerson.City);
        }

        private void SyncBuyers(StateSync s)
        {
            bool open = s.Value("open", HasBuyers);
            if (!s.Loading)
            {
                _buyers?.Sync(s);
                return;
            }
            if (!open)
            {
                // A game saved before them. They have had their homes for years, and nobody ever asked whose they were.
                OpenBuyers();
                return;
            }
            MakeBuyers();
            if (_buyers == null) throw new ArgumentException("This save has owners of homes, but these settings have none.");
            _buyers.Sync(s);
        }

        /// <summary>True for a building that somebody outside the books could sell today.</summary>
        private bool MayChangeHands(Holding holding) =>
            holding.Owner == null && holding.Building >= 0 && Estate.AuctionOf(holding.Lot) == null && Estate.LeasebackOf(holding.Lot) == null && JobOn(holding.Lot) == null && (!HasRivals || RivalAt(holding.Lot) == null);

        private bool IsKnownOwner(int lot) => _buyers != null && _buyers.Find(lot) != null;

        /// <summary>Somebody gave up, or a fund closed. Their buildings go, and their offers to the player with them.</summary>
        private void ForgetBuyer(int who)
        {
            if (_buyers == null) return;
            _buyers.Forget(who);
            foreach (Holding holding in Estate.Holdings)
            {
                if (holding.OfferBy == who) (holding.OfferBy, holding.Offer) = (0, Money.Zero);
            }
        }

        private void StepBuyers()
        {
            if (_buyers == null || !(_buyers.StepDay(Today, PlayerPerson.City) is LotDeal lost) || !(Estate.Find(lost.Lot) is Holding holding)) return;
            Tell(Player, NoticeKind.Info, NameOfBuyer(lost.Buyer) + " bought " + AddressOf(holding) + " in " + CityOf(holding) + " for " + lost.Price + ". You had made an offer for it.", NoticeTopic.Property, default, lost.Lot);
        }

        // ---- Names -----------------------------------------------------------------------------------------

        /// <summary>The name that belongs to the number of a private investor's name.</summary>
        public string InvestorName(int number)
        {
            RichSettings? names = Settings.Rich;
            if (names == null || names.FirstNames.Count == 0 || names.LastNames.Count == 0) return "Investor " + number;
            return names.FirstNames[number % names.FirstNames.Count] + " " + names.LastNames[number / names.FirstNames.Count % names.LastNames.Count];
        }

        /// <summary>The name of somebody who owns homes or buildings, as <see cref="OwnedLot.Who"/> counts them.</summary>
        public string NameOfBuyer(int who) =>
            who == HomeBuyers.You ? "You" : HomeBuyers.IsPerson(who) ? InvestorName(Investors.NameOf(HomeBuyers.PersonOf(who))) : HomeBuyers.IsFund(who) ? HedgeFunds.NameOf(HedgeFunds.Funds[HomeBuyers.FundOf(who)]) : "somebody";

        private string OfferFrom(Holding holding, Money offer)
        {
            holding.OfferBy = _buyers?.BuyerFor(holding, offer) ?? 0;
            return holding.OfferBy == 0 ? "A buyer offers " : NameOfBuyer(holding.OfferBy) + " offers ";
        }

        /// <summary>Who got a lot at an auction that the player lost. Whoever it is owns it from now on.</summary>
        private string WinnerOf(Holding holding, Money price)
        {
            int who = holding.Owner != null ? 0 : _buyers?.BuyerFor(holding, price) ?? 0;
            if (who == 0) return "somebody else";
            _buyers!.Sold(holding.Lot, price, who, 0, Today);
            return NameOfBuyer(who);
        }
    }
}
