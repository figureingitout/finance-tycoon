using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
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
            view.Quotes.Capacity = world.Exchange.Listings.Count;
            view.Index = world.Index.Value;
            view.IndexBefore = world.Index.AtClose;
            view.IndexCandles = world.Index.Candles;
            for (int i = 0; i < world.Exchange.Listings.Count; i++)
            {
                if (world.IsListed(i)) view.Quotes.Add(Quote(world, i));
            }
            return view;
        }

        internal static QuoteView Quote(GameWorld world, int index)
        {
            Listing listing = world.Exchange.Listings[index];
            Company? issuer = world.Companies.At(index);
            if (world.IsContract(index)) return ContractReader.Quote(world, world.Contracts.At(index)!);
            if (issuer == null && world.HasCoins && world.Coins.At(index) is Coin coin) return CoinReader.Quote(world, coin, MonthChange(listing));
            if (issuer == null) return AssetQuote(world, index, listing);
            CompanySettings company = issuer.Settings;
            (ChartSetup setup, GameDate seen) = LatestSetup(world, index);
            return new QuoteView
            {
                Id = company.Id, Name = company.Name, Ticker = company.Ticker, Sector = company.Sector, Price = listing.Last,
                PreviousClose = listing.PreviousClose, Worth = Exchange.Cost(listing.Last, listing.Shares),
                IsHot = issuer.IsHot, IsWild = company.Hype > Fix.Zero, MonthChange = MonthChange(listing), Busy = Busy(listing), Setup = setup.Kind, SetupSide = setup.Side, SetupDay = seen,
                Held = Held(world, index), IsSmall = world.Companies.IsSmall(issuer), State = issuer.State,
                Halt = listing.IsHalted ? world.HaltWords(index) : "", NotOpenYet = listing.Halted == HaltKind.NotOpenYet, CountsAs = CountsAs(world, index),
            };
        }

        /// <summary>The busier of the last two days of trading, so that a quiet morning does not hide a wild day before it.</summary>
        private static Fix Busy(Listing listing)
        {
            System.Collections.Generic.IReadOnlyList<Candle> days = listing.Candles.Daily;
            long most = 0;
            for (int i = System.Math.Max(0, days.Count - 2); i < days.Count; i++) most = System.Math.Max(most, days[i].Volume);
            return Fix.Ratio(most, System.Math.Max(1, listing.NormalVolume));
        }

        /// <summary>How many days of trading a sign on a chart stays worth a look.</summary>
        private const int SetupDays = 3;

        private static (ChartSetup Setup, GameDate Seen) LatestSetup(GameWorld world, int index)
        {
            // Today only counts once the closing bell has rung.
            GameDate day = MarketHours.TradingDay(world.Today, world.Hour);
            for (int i = 0; i < SetupDays; i++)
            {
                do day = day.AddDays(-1);
                while (day.IsWeekend);
                ChartSetup setup = world.SetupOn(index, day);
                if (setup.Kind != SetupKind.None) return (setup, day);
            }
            return default;
        }

        public static AssetKind KindOf(GameWorld world, int listing) => world.Companies.At(listing) != null ? AssetKind.Share : world.IsCoin(listing) ? AssetKind.Coin : world.IsContract(listing) ? ContractReader.KindOf(world.Contracts.At(listing)!)
            : world.Assets.FundAt(listing) != null ? AssetKind.Fund : AssetKind.Bond;

        internal static long Held(GameWorld world, int index) => world.PlayerBroker == null ? 0 : world.Broker.SharesOf(world.PlayerBroker, index);

        private static QuoteView AssetQuote(GameWorld world, int index, Listing listing)
        {
            Fund? fund = world.Assets.FundAt(index);
            Bond? bond = world.Assets.BondAt(index);
            var quote = new QuoteView
            {
                Id = world.IdOf(index), Name = world.NameOf(index), Ticker = fund == null ? bond!.Settings.Ticker : fund.Settings.Ticker, Kind = fund == null ? AssetKind.Bond : AssetKind.Fund,
                Price = listing.Last, PreviousClose = listing.PreviousClose, Worth = Exchange.Cost(listing.Last, listing.Shares), MonthChange = MonthChange(listing), Held = Held(world, index),
                Yield = fund == null ? BondMath.YieldAt(listing.Last, bond!.Coupon, bond.PaymentsLeft, world.Assets.ToNext(bond)) : world.Assets.YieldOf(fund),
                Halt = listing.IsHalted ? world.HaltWords(index) : "", NotOpenYet = listing.Halted == HaltKind.NotOpenYet,
            };
            if (fund != null)
            {
                quote.Fund = fund.Settings.Kind;
                quote.Multiple = fund.Settings.Multiple;
                quote.IsBroad = fund.Settings.Kind == FundKind.Shares && fund.Settings.Multiple == 1 && fund.Settings.Sectors.Count == 0;
                return quote;
            }
            quote.Ends = bond!.Matures.NextWorkday();
            quote.Interest = bond.Coupon;
            if (!bond.IsGovernment) quote.Rating = world.Companies.At(bond.Issuer)!.Rating;
            return quote;
        }

        private static long CountsAs(GameWorld world, int index)
        {
            long fair = world.Exchange.FairPrice(index, Held(world, index) >= 0);
            return fair == world.Exchange.Listings[index].Last ? 0 : fair;
        }

        public static EstimateView? Estimate(GameWorld world, PlaceOrder order)
        {
            if (!world.HasMarket || order.Shares <= 0 || order.Shares > Exchange.MostShares) return null;
            int listing = world.FindListing(order.Company);
            if (listing < 0) return null;
            Listing book = world.Exchange.Listings[listing];
            SweepPlan plan = world.EstimateOrder(listing, order);
            var view = new EstimateView { Shares = plan.Shares, Value = plan.Value, LastPrice = plan.LastPrice == 0 ? book.Last : plan.LastPrice };
            view.Move = Fix.Ratio(view.LastPrice - book.Last, book.Last);
            (view.Pauses, view.Suspends) = world.WouldHalt(listing, view.LastPrice);
            return view;
        }

        internal static Fix MonthChange(Listing listing)
        {
            int daysInMonth = listing.NeverCloses ? 30 : 21;
            System.Collections.Generic.IReadOnlyList<Candle> days = listing.Candles.Daily;
            if (days.Count == 0) return Fix.Zero;
            long before = days[System.Math.Max(0, days.Count - 1 - daysInMonth)].Close;
            return Fix.Ratio(listing.Last - before, before);
        }

        /// <summary>Returns null if no such company is listed.</summary>
        public static CompanyView? Company(GameWorld world, string id, int firm)
        {
            CompanyView? view = Company(world, id);
            if (view == null) return view;
            int listing = world.FindListing(id);
            if (listing >= 0 && FundAccount(world) is BrokerAccount fund)
            {
                long shares = world.Broker.SharesOf(fund, listing);
                if (shares != 0) view.HeldByFirms.Add((GameWorld.FundNumber, world.FundOf(world.Player)!.Name, shares));
                if (firm == GameWorld.FundNumber)
                {
                    view.Quote.Held = shares;
                    view.BuyingPower = world.Broker.BuyingPower(fund, listing);
                }
            }
            if (!world.HasFirms) return view;
            foreach (Firm mine in world.Firms.Firms)
            {
                if (mine.Owner != world.Player) continue;
                BrokerAccount? account = world.Broker.AccountOf(mine.Actor);
                long shares = account == null || listing < 0 ? 0 : world.Broker.SharesOf(account, listing);
                if (shares > 0) view.HeldByFirms.Add((mine.Number, mine.Name, shares));
                if (mine.Number != firm) continue;
                view.Quote.Held = shares;
                view.BuyingPower = world.Firms.CashOf(mine) + (account == null ? Money.Zero : world.Broker.FreeCash(account));
            }
            return view;
        }

        /// <summary>The account of the player's own hedge fund, or null.</summary>
        internal static BrokerAccount? FundAccount(GameWorld world) => world.MayHaveFunds && world.FundOf(world.Player) is OwnFund fund ? world.Broker.AccountOf(fund.Actor) : null;

        private static CompanyView? Company(GameWorld world, string id)
        {
            if (!world.HasMarket) return null;
            Company? company = world.Companies.Find(id) ?? world.Companies.FindGone(id);
            if (company != null) return Company(world, company);
            if (world.HasCoins && world.Coins.Find(id) is Coin coin && coin.Listing >= 0)
            {
                CompanyView page = CoinReader.Read(world, coin);
                AddTrading(world, coin.Listing, world.Exchange.Listings[coin.Listing], page);
                return page;
            }
            int index = world.HasAssets ? world.Assets.Find(id) : -1;
            if (index >= 0) return Asset(world, index);
            index = world.HasContracts ? world.Contracts.Find(id) : -1;
            if (index < 0) return null;
            Listing listing = world.Exchange.Listings[index];
            Contract contract = world.Contracts.At(index)!;
            var view = new CompanyView { Quote = Quote(world, index), Business = contract.Settings.About, VolumeToday = listing.VolumeToday, NormalVolume = listing.NormalVolume, Contract = ContractReader.Read(world, contract) };
            AddTrading(world, index, listing, view);
            return view;
        }

        private static CompanyView Company(GameWorld world, Company company)
        {
            int index = company.Listing;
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
                Rating = company.Rating,
                BondId = BondOf(world, index),
                Dividend = company.Dividend,
                DividendYield = Fix.Ratio(company.Dividend * 4, listing.Last),
                NextDividend = company.NextDividend,
                DividendDeclared = company.NextDividend < world.Companies.NextResultsDay(company, world.Today),
                NextReport = world.Companies.NextResultsDay(company, world.Today),
                Story = StoryReader.Of(world, company),
            };
            if (world.HasGoods)
            {
                foreach (GoodUse use in company.Settings.Uses) view.Uses.Add(new GoodLink(world.Goods.Settings.Goods[use.Good].Id, world.Goods.Settings.Goods[use.Good].Name, use.Share));
                foreach (GoodUse use in company.Settings.Makes) view.Makes.Add(new GoodLink(world.Goods.Settings.Goods[use.Good].Id, world.Goods.Settings.Goods[use.Good].Name, use.Share));
                FreightSettings freight = world.Goods.Settings.Freight;
                foreach (GoodUse use in company.Settings.Carries)
                    view.Carries.Add(use.Good < freight.Ways.Count ? new GoodLink(freight.Ways[use.Good].Id, freight.Ways[use.Good].Name + " freight", use.Share) : new GoodLink("storage", "Storage", use.Share));
                GoodsReader.SortByShare(view.Uses);
                GoodsReader.SortByShare(view.Makes);
            }
            DealReader.AddOwners(world, company, view);
            AddTrading(world, index, listing, view);
            for (int i = company.Statements.Count - 1; i >= 0; i--) view.Statements.Add(company.Statements[i]);
            return view;
        }

        private static string BondOf(GameWorld world, int company)
        {
            if (!world.HasAssets) return "";
            foreach (Bond bond in world.Assets.Bonds)
            {
                if (bond.Issuer == company) return bond.Settings.Id;
            }
            return "";
        }

        private static CompanyView Asset(GameWorld world, int index)
        {
            Listing listing = world.Exchange.Listings[index];
            var view = new CompanyView { Quote = Quote(world, index), VolumeToday = listing.VolumeToday, NormalVolume = listing.NormalVolume, Shares = listing.Shares };
            Fund? fund = world.Assets.FundAt(index);
            if (fund != null)
            {
                view.Business = fund.Settings.About;
                view.Fund = Fund(world, fund, listing.Last);
            }
            else view.Bond = Bond(world, world.Assets.BondAt(index)!);
            AddTrading(world, index, listing, view);
            return view;
        }

        private static FundView Fund(GameWorld world, Fund fund, long price)
        {
            const int Shown = 10;
            var view = new FundView
            {
                Kind = fund.Settings.Kind, Multiple = fund.Settings.Multiple, Fee = fund.Settings.Fee, Value = fund.Value, PaysOut = fund.PaysOut, Collected = fund.Collected,
                NextPayout = fund.NextPayout, Companies = fund.Companies.Count,
            };
            if (fund.Made != null)
            {
                view.IsMade = true;
                view.IsOwn = fund.IsListed && world.MayHaveManagers && world.ManagerOf(world.Player) != null && fund.Made.Owner == world.Player;
                view.House = fund.Made.House;
                view.Born = fund.Made.Born;
                view.IsClosing = fund.Made.IsClosing;
                view.HasEnded = !fund.IsListed;
                view.PaysOut = fund.IsListed && fund.PaysOut;
                if (view.HasEnded) return view;
                view.Income = world.Assets.YieldOf(fund);
                view.Largest.AddRange(ManagerReader.Parts(world, fund, Shown));
                return view;
            }
            if (fund.Settings.Kind != FundKind.Shares)
            {
                view.Income = world.Assets.YieldOf(fund);
                return view;
            }
            for (int i = 0; i < fund.Companies.Count; i++)
            {
                int at = (int)fund.Companies[i];
                Company company = world.Companies.At(at)!;
                Fix share = world.Assets.ShareOf(fund, i);
                if (fund.PaysOut) view.Income += share * Fix.Ratio(company.Dividend * 4, world.Exchange.Listings[at].Last);
                int place = view.Largest.Count;
                while (place > 0 && view.Largest[place - 1].Share < share) place--;
                if (place < Shown) view.Largest.Insert(place, new FundPart(company.Settings.Id, company.Settings.Name, share));
                if (view.Largest.Count > Shown) view.Largest.RemoveAt(Shown);
            }
            return view;
        }

        private static BondView Bond(GameWorld world, Bond bond)
        {
            Fix passed = Fix.One - world.Assets.ToNext(bond);
            var view = new BondView
            {
                Issuer = "The government", Interest = bond.Coupon, Payment = bond.Payment, NextPayment = bond.NextPayment.NextWorkday(), PaymentsLeft = bond.PaymentsLeft,
                Ends = bond.Matures.NextWorkday(), BuiltUp = WideMath.MulDiv(bond.Payment, passed.Raw, Fix.Scale),
            };
            if (bond.IsGovernment) return view;
            Company company = world.Companies.At(bond.Issuer)!;
            view.IssuerId = company.Settings.Id;
            view.Issuer = company.Settings.Name;
            view.Rating = company.Rating;
            return view;
        }

        /// <summary>What everything on the exchange has in common.</summary>
        private static void AddTrading(GameWorld world, int index, Listing listing, CompanyView view)
        {
            if (!world.IsContract(index))
            {
                view.SharesToBorrow = world.Broker.SharesToBorrow(index);
                view.BorrowFee = world.Broker.BorrowFee(index);
            }
            view.OwnMoney = world.Broker.OwnMoneyFor(index);
            if (world.PlayerBroker != null) view.BuyingPower = world.Broker.BuyingPower(world.PlayerBroker, index);
            view.Candles = listing.Candles;
            view.YearHigh = view.YearLow = listing.Last;
            foreach (Candle candle in listing.Candles.For(ChartRange.Year))
            {
                view.YearHigh = Math.Max(view.YearHigh, candle.High);
                view.YearLow = Math.Min(view.YearLow, candle.Low);
            }
            for (int i = 0; i < listing.BuyOrders && view.Buys.Count <= LevelsShown; i++) AddLevel(view.Buys, listing.BuyAt(i));
            for (int i = 0; i < listing.SellOrders && view.Sells.Count <= LevelsShown; i++) AddLevel(view.Sells, listing.SellAt(i));
            if (view.Buys.Count > LevelsShown) view.Buys.RemoveAt(LevelsShown);
            if (view.Sells.Count > LevelsShown) view.Sells.RemoveAt(LevelsShown);
        }

        private static void AddLevel(List<BookLevel> levels, BookOrder order)
        {
            int last = levels.Count - 1;
            if (last >= 0 && levels[last].Price == order.Price) levels[last] = new BookLevel(order.Price, levels[last].Shares + order.Shares);
            else levels.Add(new BookLevel(order.Price, order.Shares));
        }

        /// <param name="number">One of the player's businesses, <see cref="GameWorld.FundNumber"/> for their hedge fund, or 0 for the player.</param>
        public static PortfolioView Portfolio(GameWorld world, int number = 0)
        {
            if (number == GameWorld.FundNumber)
            {
                var own = new PortfolioView();
                if (FundAccount(world) is BrokerAccount held) AddAccount(world, held, own);
                return own;
            }
            Firm? firm = number == 0 || !world.HasFirms ? null : world.Firms.Find(number);
            if (firm != null && firm.Owner != world.Player) firm = null;
            var view = new PortfolioView { BankCash = firm == null ? world.GetAccount(world.PlayerCash).Balance : world.Firms.CashOf(firm), HasAccount = firm != null && world.HasMarket };
            if (number != 0 && firm == null) return new PortfolioView();
            BrokerAccount? account = firm == null ? world.PlayerBroker : world.HasMarket ? world.Broker.AccountOf(firm.Actor) : null;
            if (account != null) AddAccount(world, account, view);
            return view;
        }

        private static void AddAccount(GameWorld world, BrokerAccount account, PortfolioView view)
        {
            Broker broker = world.Broker;
            view.HasAccount = true;
            view.Cash = broker.Cash(account);
            view.HeldValue = broker.HeldValue(account);
            view.WalletValue = broker.WalletValue(account);
            view.ShortValue = broker.ShortValue(account);
            view.Loan = account.Loan;
            view.Equity = broker.Equity(account);
            view.BuyingPower = broker.BuyingPower(account);
            view.FreeCash = broker.FreeCash(account);
            view.SetAside = account.SetAside;
            view.Margin = account.Margin;
            view.LoanRate = Broker.LoanRate(account, world.Macro.BaseRate);
            view.Backing = broker.Backing(account);
            view.MustKeep = broker.MustBack(account);
            view.ContractValue = broker.ContractValue(account);
            view.ContractDeposit = broker.ContractDeposit(account, false);
            view.Unsettled = broker.Unsettled(account);
            view.State = account.State;
            view.Deadline = account.Deadline;
            view.GainsTaken = account.GainsTaken;
            view.Dividends = account.DividendsPaid;
            view.CostsPaid = account.CostsPaid;

            for (int i = 0; i < world.Exchange.Listings.Count; i++)
            {
                long shares = broker.SharesOf(account, i);
                if (shares == 0) continue;
                if (world.IsContract(i))
                {
                    view.Positions.Add(ContractReader.Position(world, account, i, shares));
                    continue;
                }
                long price = world.Exchange.Listings[i].Last;
                QuoteView quote = Quote(world, i);
                quote.Held = shares;
                var position = new PositionView { Quote = quote, Shares = shares, Value = Exchange.Cost(price, Math.Abs(shares)) };
                foreach (Lot lot in account.Lots)
                {
                    if (lot.Listing != i) continue;
                    position.Cost += lot.Cost;
                    if (lot.Shares > 0 && world.Today.DayNumber - lot.Opened.DayNumber > 365) position.LongTermGain += Exchange.Cost(price, lot.Shares) - lot.Cost;
                }
                position.Gain = shares > 0 ? position.Value - position.Cost : position.Cost - position.Value;
                view.Positions.Add(position);
            }
            AddToday(world, account, view);
            foreach (PlayerOrder order in account.Orders)
            {
                if (order.Type == TradeType.Roll) continue; // It shows as a switch on the position.
                view.Orders.Add(new OrderView
                {
                    Number = order.Number, CompanyId = world.IdOf(order.Listing), Company = world.NameOf(order.Listing), Kind = KindOf(world, order.Listing), Full = ContractReader.FullOf(world, order.Listing), Power = CoinReader.PowerOf(world, order.Listing), Side = order.Side, Type = order.Type, Shares = order.Shares,
                    Filled = order.Filled, Price = order.Type == TradeType.Stop ? order.Stop : order.Limit, Lasting = order.Lasting, ExitStop = order.ExitStop, ExitTarget = order.ExitTarget,
                });
            }
            OptionReader.Add(world, account, view);
        }

        /// <summary>
        /// Today's result of one thing: what is held is worth now, less what was held at the start of the day at that price,
        /// and all that was paid and received in between. So it does not matter what was sold when.
        /// </summary>
        private static void AddToday(GameWorld world, BrokerAccount account, PortfolioView view)
        {
            for (int i = 0; i < world.Exchange.Listings.Count; i++)
            {
                long now = world.Broker.SharesOf(account, i), before = now;
                Money gain = Money.Zero;
                bool traded = false;
                for (int t = account.History.Count - 1; t >= 0 && account.History[t].Date == world.Today; t--)
                {
                    TradeRecord trade = account.History[t];
                    if (trade.Listing != i) continue;
                    traded = true;
                    bool paid = trade.Side == TradeSide.Buy || trade.Side == TradeSide.Cover;
                    before += paid ? -trade.Shares : trade.Shares;
                    gain += paid ? -trade.Value : trade.Value;
                }
                if (now == 0 && !traded) continue;
                QuoteView quote = Quote(world, i);
                gain += Worth(quote, quote.Price, now) - Worth(quote, quote.PreviousClose, before);
                view.Today.Add((quote.Id, gain));
                view.GainToday += gain;
            }
        }

        /// <summary>What is owed for shares sold short counts below zero.</summary>
        private static Money Worth(QuoteView quote, long price, long shares) => shares < 0 ? -quote.Cost(price, -shares) : quote.Cost(price, shares);
    }
}
