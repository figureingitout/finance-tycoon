using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>Thousands of private investors and the hedge funds: when they come, when they trade, and what the news says of them.</summary>
    public sealed partial class GameWorld
    {
        private Investors? _investors;
        private HedgeFunds? _funds;

        /// <summary>By how many places everyone behind them moved up on the exchange while an old game was opened.</summary>
        private int _moved;

        public bool HasInvestors => _investors != null;
        public Investors Investors => _investors ?? throw new InvalidOperationException("This world has no private investors.");
        public HedgeFunds HedgeFunds => _funds ?? throw new InvalidOperationException("This world has no hedge funds.");

        /// <summary>They come when the market opens, or when a game from before them is opened again.</summary>
        /// <param name="at">Their first place on the exchange. Players' accounts are always behind them.</param>
        private void OpenInvestors(int at)
        {
            _investors = null;
            _funds = null;
            InvestorsSettings? settings = Settings.Investors;
            if (settings == null) return;
            int count = 1 + settings.Funds.Count;
            Exchange.MakeRoom(at, count);
            for (int i = 0; i < count; i++)
            {
                ActorId actor = _actors.Add(i == 0 ? "Private investors" : settings.Funds[i - 1].Name, Role.Ai);
                Exchange.TakePlace(at + i, actor, _ledger.Open(actor, AccountKind.Cash), i > 0);
            }
            MakeInvestors(settings);
            _investors!.Begin(at, CurrentTick);
            _funds!.Begin(at + 1, Today);
        }

        private void MakeInvestors(InvestorsSettings settings)
        {
            _investors = new Investors(settings, Exchange, Companies, _ledger, OutsideAccount, Rng.ForStream(Seed, "investors"));
            _funds = new HedgeFunds(settings, Exchange, Companies, Macro, _ledger, OutsideAccount, Rng.ForStream(Seed, "hedge funds"));
            _investors.Left = person => ForgetBuyer(HomeBuyers.CodeOfPerson(person));
            _funds.Closed = fund => ForgetBuyer(HomeBuyers.CodeOfFund(fund));
            Exchange.ForHolders = (change, listing, parts) =>
            {
                _investors.Hear(change, listing, parts);
                _funds.Hear(change, listing, parts);
            };
            _crowd!.HeldByOthers = listing => _investors.SharesOf(listing) + _funds.HeldTogether(listing);
        }

        private void SyncInvestors(StateSync s)
        {
            bool open = s.Value("open", HasInvestors);
            if (!open)
            {
                if (!s.Loading || Settings.Investors == null) return;

                // A game saved before them. They get their places in front of the players' accounts.
                int at = Math.Min(Exchange.ReportFrom, Exchange.Traders.Count);
                if (Exchange.Keeper >= 0) at = Math.Min(at, Exchange.Keeper);
                int before = Exchange.Traders.Count;
                OpenInvestors(at);
                _moved = Exchange.Traders.Count - before;
                Broker.MovePlaces(_moved);
                return;
            }
            if (!HasInvestors) throw new ArgumentException("This save has private investors, but these settings have none.");
            s.Group("people", Investors.Sync);
            s.Group("funds", HedgeFunds.Sync);
        }

        /// <summary>After an hour in which most people trade. They act one after the other, once the hour's prices are settled.</summary>
        private void TradePeople(TradingStretch stretch)
        {
            if (_investors == null || !stretch.IsMain) return;
            _investors.StepHour(CurrentTick);
        }

        /// <summary>The hedge funds trade for the same minutes as everybody else, just before them.</summary>
        private void TradeFunds(TradingStretch stretch, int until, IReadOnlyList<long>? only)
        {
            if (_funds == null || !stretch.IsMain) return;
            _funds.MinuteOf = ReachedBy;
            _funds.Trade(CurrentTick, stretch, until, only);
        }

        /// <summary>At the end of a day the news tells of one thing that a hedge fund did: the end or the start of one, or else its largest bet.</summary>
        private void TellOfFunds()
        {
            if (_funds == null || _funds.News.Count == 0) return;
            FundNews best = _funds.News[0];
            foreach (FundNews item in _funds.News) if (Weight(item) > Weight(best)) best = item;
            _funds.News.Clear();
            string name = _funds.NameOf(best.Fund);
            string text = best.Kind == FundNewsKind.Closing ? name + " closes after heavy losses"
                : best.Kind == FundNewsKind.Opened ? _funds.StyleOf(best.Fund).Founder + " starts a new hedge fund, " + name
                : best.Kind == FundNewsKind.Bought ? name + " now owns " + best.Part.ToDecimal().ToString("0%", CultureInfo.InvariantCulture).Replace(" ", "") + " of " + NameOf(best.Listing)
                : name + " bets on a fall of " + NameOf(best.Listing);
            _companyNews.Add(new CompanyNews(best.Listing, CompanyNewsKind.Fund, best.Kind == FundNewsKind.Shorted ? -best.Part : best.Part, text));
        }

        private static Fix Weight(FundNews item) => item.Kind == FundNewsKind.Closing || item.Kind == FundNewsKind.Opened ? Fix.One : item.Part;

        /// <summary>Midnight: savings and fees on the first of the month, and new plans before each workday.</summary>
        private void PeopleMorning()
        {
            if (_investors == null) return;
            _investors.StartDay();
            if (Today.Day == 1)
            {
                _investors.StepMonth(CurrentTick, Today.Month == 1);
                _funds!.StepMonth(Today);
            }
            if (!Today.IsWeekend) _funds!.StartDay(Today);
        }
    }
}
