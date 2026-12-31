using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Reads what the app answers with sounds and scenes. It is asked for every drawing, so it stays quick.</summary>
    internal static class PulseReader
    {
        /// <summary>The achievement that each moment is about. An achievement is saved, so a moment never comes twice.</summary>
        internal static string AchievementOf(MomentKind kind) => kind == MomentKind.FirstMillion ? "worth_1m" : kind == MomentKind.FirstSkyscraper ? "skyscraper" : "went_public";

        private static readonly MomentKind[] Kinds = (MomentKind[])Enum.GetValues(typeof(MomentKind));

        public static PulseView Read(GameWorld world, RunMarks marks)
        {
            var view = new PulseView { Worth = marks.Worth, Trade = LastTrade(world) };
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (lot.Owner == world.Player) view.Lots++;
            foreach (MomentKind kind in Kinds)
            {
                // Achievements are only looked at once a day. A scene should not wait for the evening.
                string id = AchievementOf(kind);
                if (marks.Earned.Exists(earned => earned.Id == id) || Honors.Find(id)!.IsEarned(world, marks)) view.Reached.Add(kind);
            }
            return view;
        }

        private static LastTradeView? LastTrade(GameWorld world)
        {
            List<TradeRecord>? history = world.PlayerBroker?.History;
            if (history == null || history.Count == 0) return null;
            TradeRecord trade = history[history.Count - 1];
            var view = new LastTradeView
            {
                Id = trade.Order != 0 ? "order " + trade.Order.ToString(CultureInfo.InvariantCulture) : string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2}", trade.Date.DayNumber, trade.Hour, trade.Listing),
                WasOrdered = trade.Order != 0, Name = ContractReader.NameOn(world, trade.Listing, trade.Date), Side = trade.Side, Shares = trade.Shares, Gain = trade.Gain,
                IsOpen = trade.Order != 0 && world.PlayerBroker!.Orders.Exists(order => order.Number == trade.Order),
            };
            if (trade.Gain == Money.Zero || world.IsContract(trade.Listing)) return view;
            Money cost = trade.Side == TradeSide.Sell ? trade.Value - trade.Gain : trade.Value + trade.Gain;
            if (cost > Money.Zero) view.Return = Fix.Ratio(trade.Gain.Cents, cost.Cents);
            return view;
        }

        /// <summary>Null if what it is about is gone again.</summary>
        public static MomentView? Moment(GameWorld world, MomentKind kind)
        {
            var view = new MomentView { Kind = kind, Today = world.Today, Days = world.Today.DayNumber - world.Started.DayNumber };
            switch (kind)
            {
                case MomentKind.FirstMillion:
                    view.Amount = world.NetWorthOf(world.PlayerPerson);
                    return view;
                case MomentKind.FirstSkyscraper:
                    if (!world.HasEstate) return null;
                    foreach (Holding lot in world.Estate.Holdings)
                    {
                        if (lot.Owner != world.Player || !Honors.IsSkyscraper(world, lot)) continue;
                        LotQuote quote = EstateReader.QuoteOf(world, lot.Lot);
                        view.Name = quote.Address;
                        view.Place = quote.Town + ", " + quote.City;
                        view.Amount = lot.Paid > Money.Zero ? lot.Paid : quote.Value;
                        view.Floors = Honors.FloorsOf(world, lot);
                        return view;
                    }
                    return null;
                default:
                    if (!world.HasMarket) return null;
                    foreach (Company company in world.Companies.Companies)
                    {
                        if (company.Founder != world.Player.Value || company.State != CompanyState.Listed) continue;
                        view.Name = company.Settings.Name;
                        view.Price = world.Exchange.Listings[company.Listing].Last;
                        view.Amount = Exchange.Cost(view.Price, company.Shares);
                        view.Part = world.PartOf(world.Player, company);
                        return view;
                    }
                    return null;
            }
        }
    }
}
