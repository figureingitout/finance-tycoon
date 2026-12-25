using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the market and portfolio screens show. Reads the world and never changes it.</summary>
    internal static class MarketReader
    {
        private const int LevelsShown = 5;

        public static MarketView Market(GameWorld world)
        {
            var view = new MarketView { Exists = world.HasMarket, Open = world.IsStockMarketOpen };
            if (!world.HasMarket) return view;
            view.Index = world.Index.Value;
            view.IndexBefore = world.Index.AtClose;
            view.IndexCandles = world.Index.Candles;
            for (int i = 0; i < world.Exchange.Listings.Count; i++) view.Quotes.Add(Quote(world, i));
            return view;
        }

        private static QuoteView Quote(GameWorld world, int index)
        {
            CompanySettings company = world.Companies.Companies[index].Settings;
            Listing listing = world.Exchange.Listings[index];
            return new QuoteView
            {
                Id = company.Id, Name = company.Name, Ticker = company.Ticker, Sector = company.Sector, Price = listing.Last,
                PreviousClose = listing.PreviousClose, Worth = Exchange.Cost(listing.Last, listing.Shares),
                IsHot = world.Companies.Companies[index].IsHot, IsWild = company.Hype > Fix.Zero, MonthChange = MonthChange(listing),
                Held = world.PlayerBroker == null ? 0 : world.Broker.SharesOf(world.PlayerBroker, index),
            };
        }

        private static Fix MonthChange(Listing listing)
        {
            const int TradingDays = 21;
            System.Collections.Generic.IReadOnlyList<Candle> days = listing.Candles.Daily;
            if (days.Count == 0) return Fix.Zero;
            long before = days[System.Math.Max(0, days.Count - 1 - TradingDays)].Close;
            return Fix.Ratio(listing.Last - before, before);
        }

        /// <summary>Returns null if no such company is listed.</summary>
        public static CompanyView? Company(GameWorld world, string id)
        {
            if (!world.HasMarket) return null;
            for (int i = 0; i < world.Companies.Companies.Count; i++)
            {
                if (world.Companies.Companies[i].Settings.Id == id) return Company(world, i);
            }
            return null;
        }

        private static CompanyView Company(GameWorld world, int index)
        {
            Company company = world.Companies.Companies[index];
            Listing listing = world.Exchange.Listings[index];
            QuoteView quote = Quote(world, index);
            Money profit = company.YearProfit();
            var view = new CompanyView
            {
                Quote = quote,
                Business = company.Settings.Business,
                VolumeToday = listing.VolumeToday,
                NormalVolume = listing.NormalVolume,
                Shares = company.Shares,
                YearProfit = profit,
                PriceToProfit = profit <= Money.Zero ? Fix.Zero : Fix.Min(Fix.FromInt(9_999), Fix.Ratio(quote.Worth.Cents, Math.Max(profit.Cents, quote.Worth.Cents / 9_999))),
                Dividend = company.Dividend,
                DividendYield = Fix.Ratio(company.Dividend * 4, listing.Last),
                NextDividend = company.NextDividend,
                DividendDeclared = company.NextDividend < world.Companies.NextResultsDay(index, world.Today),
                NextReport = world.Companies.NextResultsDay(index, world.Today),
                SharesToBorrow = world.Broker.SharesToBorrow(index),
                BorrowFee = world.Broker.BorrowFee(index),
                Candles = listing.Candles,
                YearHigh = listing.Last,
                YearLow = listing.Last,
            };
            foreach (Candle candle in listing.Candles.For(ChartRange.Year))
            {
                view.YearHigh = Math.Max(view.YearHigh, candle.High);
                view.YearLow = Math.Min(view.YearLow, candle.Low);
            }
            for (int i = company.Statements.Count - 1; i >= 0; i--) view.Statements.Add(company.Statements[i]);
            for (int i = 0; i < listing.BuyOrders && view.Buys.Count <= LevelsShown; i++) AddLevel(view.Buys, listing.BuyAt(i));
            for (int i = 0; i < listing.SellOrders && view.Sells.Count <= LevelsShown; i++) AddLevel(view.Sells, listing.SellAt(i));
            if (view.Buys.Count > LevelsShown) view.Buys.RemoveAt(LevelsShown);
            if (view.Sells.Count > LevelsShown) view.Sells.RemoveAt(LevelsShown);
            return view;
        }

        private static void AddLevel(List<BookLevel> levels, BookOrder order)
        {
            int last = levels.Count - 1;
            if (last >= 0 && levels[last].Price == order.Price) levels[last] = new BookLevel(order.Price, levels[last].Shares + order.Shares);
            else levels.Add(new BookLevel(order.Price, order.Shares));
        }

        public static PortfolioView Portfolio(GameWorld world)
        {
            var view = new PortfolioView { BankCash = world.GetAccount(world.PlayerCash).Balance };
            BrokerAccount? account = world.PlayerBroker;
            if (account == null) return view;
            Broker broker = world.Broker;
            view.HasAccount = true;
            view.Cash = broker.Cash(account);
            view.HeldValue = broker.HeldValue(account);
            view.ShortValue = broker.ShortValue(account);
            view.Loan = account.Loan;
            view.Equity = broker.Equity(account);
            view.BuyingPower = broker.BuyingPower(account);
            view.FreeCash = broker.FreeCash(account);
            view.Margin = account.Margin;
            view.LoanRate = Broker.LoanRate(account, world.Macro.BaseRate);
            view.MustKeep = broker.MustKeep(account);
            view.State = account.State;
            view.Deadline = account.Deadline;
            view.GainsTaken = account.GainsTaken;
            view.Dividends = account.DividendsPaid;
            view.CostsPaid = account.CostsPaid;

            for (int i = 0; i < world.Exchange.Listings.Count; i++)
            {
                long shares = broker.SharesOf(account, i);
                if (shares == 0) continue;
                long price = world.Exchange.Listings[i].Last;
                var position = new PositionView { Quote = Quote(world, i), Shares = shares, Value = Exchange.Cost(price, Math.Abs(shares)) };
                foreach (Lot lot in account.Lots)
                {
                    if (lot.Listing != i) continue;
                    position.Cost += lot.Cost;
                    if (lot.Shares > 0 && world.Today.DayNumber - lot.Opened.DayNumber > 365) position.LongTermGain += Exchange.Cost(price, lot.Shares) - lot.Cost;
                }
                position.Gain = shares > 0 ? position.Value - position.Cost : position.Cost - position.Value;
                view.Positions.Add(position);
            }
            foreach (PlayerOrder order in account.Orders)
            {
                view.Orders.Add(new OrderView
                {
                    Number = order.Number, CompanyId = world.Companies.Companies[order.Listing].Settings.Id, Company = world.Companies.Companies[order.Listing].Settings.Name, Side = order.Side, Type = order.Type, Shares = order.Shares,
                    Filled = order.Filled, Price = order.Type == TradeType.Stop ? order.Stop : order.Limit, Lasting = order.Lasting,
                });
            }
            return view;
        }
    }
}
