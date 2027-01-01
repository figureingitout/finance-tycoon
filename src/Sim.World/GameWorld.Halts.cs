using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// What happens when a price moves too far too fast. The exchange pauses a share for an hour, whoever moved it. The market
    /// regulator steps in only when somebody's own orders pushed a price very far, and then for two weeks.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int PauseMinutes = 60;
        public const int SuspensionDays = 10;
        private const int MinutesPerDay = GameClock.TicksPerDay * 60;

        /// <summary>A move this large within an hour pauses an ordinary share. Shares that always swing more get up to twice the room.</summary>
        public static readonly Fix PauseAt = Fix.Ratio(15, 100);

        /// <summary>The regulator steps in at three times the price from before, or a third of it.</summary>
        public const int SuspendAt = 3;

        private long Now => Today.DayNumber * (long)MinutesPerDay + Hour * 60 + Minute;

        /// <summary>How far a share may move in an hour before trading in it pauses.</summary>
        public static Fix PauseAtFor(Company company) => PauseAt * Fix.Clamp(company.Settings.Risk, Fix.One, Fix.FromInt(2));

        /// <summary>When trading in something goes on again. The time is only of use while it is halted.</summary>
        public (GameDate Date, int Hour, int Minute) HaltEnds(int listing)
        {
            long until = Exchange.Listings[listing].HaltedUntil;
            return (Today.AddDays((int)(until / MinutesPerDay - Today.DayNumber)), (int)(until % MinutesPerDay / 60), (int)(until % 60));
        }

        /// <summary>Says that trading is stopped, and until when.</summary>
        public string HaltWords(int listing)
        {
            (GameDate date, int hour, int minute) = HaltEnds(listing);
            if (Exchange.Listings[listing].Halted == HaltKind.NotOpenYet) return NameOf(listing) + " starts trading on " + date.Words + " at 9:30 AM.";
            string time = (hour % 12 == 0 ? 12 : hour % 12) + ":" + minute.ToString("00", CultureInfo.InvariantCulture) + (hour < 12 ? " AM" : " PM");
            return Exchange.Listings[listing].Halted == HaltKind.Suspension
                ? "The SEC has stopped trading in " + NameOf(listing) + " until " + date.Words + "."
                : "Trading in " + NameOf(listing) + " is paused until " + time + (date == Today ? "." : " tomorrow.");
        }

        /// <summary>What a player's order would do right now. A business may pay with all the cash it has.</summary>
        public SweepPlan EstimateOrder(int listing, PlaceOrder order)
        {
            Firm? firm = order.Firm <= 0 ? null : _firms?.Find(order.Firm);
            BrokerAccount? account = firm != null ? Broker.AccountOf(firm.Actor) : order.Firm == FundNumber && FundOf(Player) is OwnFund fund ? Broker.AccountOf(fund.Actor) : PlayerBroker;
            long limit = order.Type == TradeType.Limit ? order.Price : 0;
            if (firm == null && account != null) return Broker.Estimate(account, listing, order.Side, order.Shares, limit);
            bool buys = order.Side == TradeSide.Buy || order.Side == TradeSide.Cover;
            Money? most = firm == null || !buys ? (Money?)null : Firms.CashOf(firm) + (account == null ? Money.Zero : Broker.FreeCash(account));
            return Exchange.Plan(listing, account?.Trader ?? -1, buys, limit, order.Shares, most);
        }

        /// <summary>Whether a price would make the exchange pause a share, or bring in the regulator.</summary>
        public (bool Pauses, bool Suspends) WouldHalt(int listing, long price)
        {
            if (!(Companies.At(listing) is Company company)) return (false, false);
            Listing book = Exchange.Listings[listing];
            long from = book.PushedFrom > 0 ? book.PushedFrom : book.Last;
            bool suspends = price > book.Last ? price / SuspendAt >= from : price < book.Last && price <= from / SuspendAt;
            Fix most = PauseAtFor(company), moved = book.HourStart <= 0 ? Fix.Zero : Fix.Ratio(price - book.HourStart, book.HourStart);
            return (!suspends && Session == MarketSession.Main && (moved >= most || moved <= -most), suspends);
        }

        /// <summary>How far apart the prices are at which others are asked. Very many people trade what is not a single share.</summary>
        private Fix StepAway(int listing) => Companies.At(listing) != null ? Fix.Ratio(1, 1_000) : LargeOrders.StepOf(_coins?.At(listing) is Coin coin ? _coinTraders!.DailySwing(coin) : _contracts?.At(listing) is Contract contract ? ContractEngine.DailySwing(contract.Settings) : _assetTraders!.DailySwing(listing));

        /// <summary>Who else would deal with a player, one step further from the last price.</summary>
        private void AskOthers(int listing, bool selling, long from, long price, List<HiddenOffer> offers)
        {
            Fix busy = MarketHours.CrowdIn(Session);
            if (Companies.At(listing) is Company company) _crowd!.Others(company, selling, from, price, busy, offers);
            else if (_coins?.At(listing) is Coin coin) _coinTraders!.Others(coin, from, price, offers);
            else if (_contracts?.At(listing) is Contract contract) _contractTraders!.Others(contract, from, price, MarketHours.DepthIn(Session), offers);
            else _assetTraders!.Others(listing, from, price, MarketHours.DepthIn(Session), offers);
        }

        /// <summary>Looks at every share after a stretch of trading, or at one after a player's order.</summary>
        private void CheckMoves(int only = -1)
        {
            bool main = Session == MarketSession.Main;
            foreach (Company company in Companies.Companies)
            {
                int listing = company.Listing;
                if ((only >= 0 && listing != only) || !IsListed(listing)) continue;
                Listing book = Exchange.Listings[listing];
                if (book.Halted == HaltKind.Suspension) continue;
                if (PushedVeryFar(book)) Suspend(book, listing);
                else if (main && !book.IsHalted) PauseIfWild(company, book);
            }
        }

        private static long OpeningOn(GameDate day) => day.DayNumber * (long)MinutesPerDay + MarketHours.OpenHour * 60 + MarketHours.OpenMinute;

        private static bool PushedVeryFar(Listing book) =>
            book.PushedFrom > 0 && (book.Push > Fix.Zero ? book.Last / SuspendAt >= book.PushedFrom && book.Push >= Fix.One : book.Last <= book.PushedFrom / SuspendAt && book.Push <= -Fix.Ratio(1, 2));

        private void Suspend(Listing book, int listing)
        {
            GameDate back = Today;
            for (int days = 0; days < SuspensionDays; days++) back = back.AddDays(1).NextWorkday();
            Exchange.Halt(listing, HaltKind.Suspension, OpeningOn(back));
            Fix moved = Fix.Ratio(book.Last - book.PushedFrom, book.PushedFrom);
            _companyNews.Add(new CompanyNews(listing, CompanyNewsKind.Halted, moved, "The SEC stops trading in " + NameOf(listing) + " until " + back.Words + ", after very large orders " + (moved > Fix.Zero ? "drove its price up" : "crushed its price")));
            foreach (BrokerAccount account in Broker.Accounts)
            {
                if (Broker.SharesOf(account, listing) != 0)
                    Tell(account.Actor, NoticeKind.Urgent, "The SEC stopped all trading in " + NameOf(listing) + " until " + back.Words + ". You keep your shares, but cannot sell or buy any before then.", NoticeTopic.Orders, Money.Zero, listing);
            }
        }

        private void PauseIfWild(Company company, Listing book)
        {
            if (book.HourStart <= 0) return;
            Fix moved = Fix.Ratio(book.Last - book.HourStart, book.HourStart), most = PauseAtFor(company);
            if (moved < most && moved > -most) return;
            Exchange.Halt(company.Listing, HaltKind.Pause, Now + PauseMinutes);
            string size = Math.Abs(moved.ToDecimal()).ToString("0%", CultureInfo.InvariantCulture).Replace(" ", "");
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Halted, moved, "Trading in " + NameOf(company.Listing) + " is paused for an hour after its price " + (moved > Fix.Zero ? "jumped " : "fell ") + size));
        }

        /// <summary>Trading goes on in everything whose time is over, beginning with one price for all who waited.</summary>
        /// <param name="now">The minute that trading has reached.</param>
        /// <param name="watched">True to look only at what trades minute by minute.</param>
        /// <param name="auction">False when everything is about to open together anyway.</param>
        private void EndHalts(long now, bool watched, bool auction)
        {
            List<long>? over = null;
            foreach (Company company in Companies.Companies)
            {
                Listing book = Exchange.Listings[company.Listing];
                if (!book.IsHalted || book.HaltedUntil > now || (watched && !_watched.Contains(company.Listing))) continue;
                Exchange.EndHalt(company.Listing);
                (over ??= new List<long>()).Add(company.Listing);
            }
            if (_assets != null)
            {
                // A new fund needs no auction of its own. Its makers know what it is worth from what is inside.
                foreach (Fund fund in _assets.Made)
                {
                    Listing book = Exchange.Listings[fund.Listing];
                    if (book.IsHalted && book.HaltedUntil <= now && (!watched || _watched.Contains(fund.Listing))) Exchange.EndHalt(fund.Listing);
                }
            }
            if (over == null || !auction) return;
            HoldAuction(over, Fix.Max(MarketHours.NewsPace, MarketHours.At(Today.IsWeekend, Hour, Minute).Pace), Minute);
        }
    }
}
