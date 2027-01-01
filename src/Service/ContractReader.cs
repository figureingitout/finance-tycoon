using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the screens show of futures, currencies and other countries. Reads the world and never changes it.</summary>
    internal static class ContractReader
    {
        private const int DaysInYear = 365;
        private static readonly Fix OnePercent = Fix.Ratio(1, 100);

        public static AssetKind KindOf(Contract contract) => contract.HasEnd ? AssetKind.Future : AssetKind.Currency;

        /// <summary>How many micro contracts make one of the usual size. 1 for everything else.</summary>
        public static int FullOf(GameWorld world, int listing) => world.HasContracts && world.Contracts.At(listing) is Contract contract ? contract.Settings.Full : 1;

        public static QuoteView Quote(GameWorld world, Contract contract)
        {
            Listing listing = world.Exchange.Listings[contract.Listing];
            ContractSettings item = contract.Settings;
            return new QuoteView
            {
                Id = contract.Id, Name = world.Contracts.NameOf(contract), Ticker = contract.HasEnd ? item.Ticker + " " + contract.Ends.Month + "/" + contract.Ends.Year % 100 : item.Ticker,
                Kind = KindOf(contract), Contract = item.Kind, Size = item.Size, Full = item.Full, Step = item.Step, PricedPer = item.PricedPer, Ends = contract.Ends, Subject = SubjectOf(world, item), Price = listing.Last, PreviousClose = listing.PreviousClose,
                Worth = world.Broker.ValueOf(contract.Listing, listing.NormalVolume), MonthChange = MarketReader.MonthChange(listing), Held = MarketReader.Held(world, contract.Listing),
                Yield = contract.HasEnd ? Fix.Zero : world.Contracts.Foreign.Carry(item.Of),
            };
        }

        private static string SubjectOf(GameWorld world, ContractSettings item) => item.Kind == ContractKind.Good ? world.Goods.Settings.Goods[item.Of].Id : item.Kind == ContractKind.Currency ? world.Contracts.Foreign.Countries[item.Of].Settings.Id : item.FundId;

        public static ContractView Read(GameWorld world, Contract contract)
        {
            ContractSettings item = contract.Settings;
            Money full = world.Broker.ValueOf(contract.Listing, 1);
            var view = new ContractView
            {
                Kind = item.Kind, PricedPer = item.PricedPer, Covers = item.Covers, FullCovers = item.FullCovers, Full = full, ToOpen = full * item.ToOpen, ToKeep = full * item.ToKeep, ToOpenPart = item.ToOpen, ToKeepPart = item.ToKeep,
                OnePercent = full * OnePercent, Spot = Exchange.RoundPrice(world.Contracts.Spot(item)), Ends = contract.Ends, Most = world.Broker.MostOf(contract.Listing),
            };
            switch (item.Kind)
            {
                case ContractKind.Currency:
                    view.Country = Country(world, item.Of);
                    Fix gap = world.Contracts.Foreign.Carry(item.Of), fee = world.Contracts.Settings.CurrencyFee, day = Fix.Ratio(1, DaysInYear);
                    view.DayInterest = full * ((gap - fee) * day);
                    view.DayInterestShort = full * ((-gap - fee) * day);
                    break;
                case ContractKind.Good:
                    view.SubjectName = world.Goods.Settings.Goods[item.Of].Name;
                    break;
                case ContractKind.Fund:
                    Fund fund = world.Assets.FundAt(world.Assets.Find(item.FundId))!;
                    view.SubjectName = fund.Settings.Name;
                    break;
                case ContractKind.BaseRate:
                case ContractKind.LongRate:
                    view.Rate = Fix.Ratio(100 * 10_000 - world.Exchange.Listings[contract.Listing].Last, 100 * 10_000);
                    break;
            }
            foreach (Contract other in world.Contracts.Contracts)
            {
                if (other.Settings == item && other != contract) view.Others.Add(Quote(world, other));
            }
            view.Others.Sort((a, b) => a.Ends.CompareTo(b.Ends));
            return view;
        }

        public static List<ForeignCountryView> Countries(GameWorld world)
        {
            var all = new List<ForeignCountryView>();
            if (!world.HasContracts) return all;
            for (int i = 0; i < world.Contracts.Foreign.Countries.Count; i++) all.Add(Country(world, i));
            return all;
        }

        private static ForeignCountryView Country(GameWorld world, int index)
        {
            ForeignEngine foreign = world.Contracts.Foreign;
            Country country = foreign.Countries[index];
            var view = new ForeignCountryView
            {
                Id = country.Settings.Id, Name = country.Settings.Name, About = country.Settings.About, BaseRate = country.BaseRate, HomeRate = world.Macro.BaseRate, Inflation = country.PublicInflation,
                HomeInflation = world.Macro.PublicInflation, TradeBalance = country.PublicTradeBalance, Dearness = foreign.Dearness(country), NextDecision = ForeignEngine.NextDecision(index, world.Hour < ForeignEngine.DecisionHour ? world.Today.AddDays(-1) : world.Today),
                LastChange = country.LastRateChange, CanCrash = country.Settings.CrashChance > Fix.Zero,
            };
            foreach (Sim.Contracts.GoodLink link in country.Settings.Goods) view.Goods.Add(world.Goods.Settings.Goods[link.Good].Name);
            foreach (Contract contract in world.Contracts.Contracts)
            {
                if (contract.HasEnd || contract.Settings.Of != index) continue;
                Listing listing = world.Exchange.Listings[contract.Listing];
                view.CurrencyId = contract.Id;
                view.Currency = contract.Settings.Name;
                view.Price = listing.Last;
                view.MonthChange = MarketReader.MonthChange(listing);
            }
            return view;
        }

        public static PositionView Position(GameWorld world, BrokerAccount account, int listing, long shares)
        {
            Broker broker = world.Broker;
            ContractPosition item = broker.ContractOf(account, listing)!;
            Money now = broker.ValueOf(listing, shares), size = now < Money.Zero ? -now : now;
            Contract contract = world.Contracts.At(listing)!;
            Contract? next = world.Contracts.After(contract);
            RollResult? roll = world.PlanRoll(account, listing);
            return new PositionView
            {
                Rolls = broker.Rolls(account, listing), RollsTo = next == null ? null : Quote(world, next), RollShares = Math.Abs(roll?.Shares ?? 0), RollPrice = roll?.Opened ?? 0, RollDeposit = roll?.Needed ?? Money.Zero,
                Quote = MarketReader.Quote(world, listing), Shares = shares, Value = size, Cost = item.Entry < Money.Zero ? -item.Entry : item.Entry, Gain = now - item.Entry,
                Deposit = size * broker.OwnMoneyToKeep(listing, shares < 0), Interest = item.Interest, Unsettled = broker.UnsettledOf(account, item),
            };
        }

        /// <summary>The name on the day of a trade. A future that ended has left its place to the next one.</summary>
        public static string NameOn(GameWorld world, int listing, GameDate day) => world.IsContract(listing) ? ContractEngine.NameOn(world.Contracts.At(listing)!, day) : world.NameOf(listing);

        /// <summary>False if a trade was in a future that has ended since.</summary>
        public static bool IsSameNow(GameWorld world, int listing, GameDate day)
        {
            Contract? contract = world.HasContracts ? world.Contracts.At(listing) : null;
            return contract == null || !contract.HasEnd || ContractEngine.EndOf(contract.Slot, contract.Settings.Months, day) == contract.Ends;
        }

        // ---- Before an order -------------------------------------------------------------------------------

        /// <returns>Null without a brokerage account, or if there is no such thing.</returns>
        public static TradePreview? Preview(GameWorld world, string id, TradeSide side, long shares, long price, int firm)
        {
            // A business only buys what it can pay for, so it needs no warning.
            BrokerAccount? account = firm == GameWorld.FundNumber ? MarketReader.FundAccount(world) : firm == 0 ? world.PlayerBroker : null;
            int listing = account == null ? -1 : world.FindListing(id);
            if (account == null || listing < 0 || shares <= 0) return null;
            return Preview(world.Broker, account, listing, side, shares, price, world.Exchange.Listings[listing]);
        }

        private static TradePreview Preview(Broker broker, BrokerAccount account, int listing, TradeSide side, long shares, long price, Listing book)
        {
            bool contract = broker.IsContract(listing), buying = side == TradeSide.Buy || side == TradeSide.Cover, opening = side == TradeSide.Buy || side == TradeSide.Short;
            long size = book.Terms?.Size ?? 1, mark = book.Terms?.Mark ?? book.Last, held = broker.SharesOf(account, listing), after = held + (buying ? shares : -shares);
            decimal worth = (decimal)size * mark / 100, value = (decimal)size * price / 100 * shares; // In cents.
            var view = new TradePreview { Value = Clip(value) };
            view.OwnMoney = opening && (contract || account.Margin) ? Clip(value * broker.OwnMoneyFor(listing).ToDecimal()) : opening ? view.Value : Money.Zero;

            // In a margin account everything counts. Without one only cash stands behind contracts.
            bool counts = account.Margin || contract;
            decimal traded = (mark - price) * (decimal)size / 100 * (buying ? shares : -shares);
            decimal backing = broker.Backing(account).Cents + (counts ? traded : buying ? -value : value);
            decimal now = counts ? Math.Abs((decimal)held) * worth : 0;
            decimal keepOthers = broker.MustBack(account).Cents - now * broker.OwnMoneyToKeep(listing, held < 0).ToDecimal(), closeOthers = broker.ClosesBelow(account).Cents - now * broker.CloseAtFor(listing).ToDecimal();
            decimal part = counts ? broker.OwnMoneyToKeep(listing, after < 0).ToDecimal() : 0, full = Math.Abs((decimal)after) * worth;
            view.Backing = Clip(backing);
            view.MustKeep = Clip(keepOthers + full * part);
            view.PowerLeft = opening ? Money.Max(Money.Zero, broker.BuyingPower(account, listing) - view.Value) : broker.BuyingPower(account, listing);

            // Shares in a margin account only carry a danger if money is borrowed for them.
            decimal cash = broker.Cash(account).Cents - account.Loan.Cents - broker.ShortValue(account).Cents - (contract ? 0 : side == TradeSide.Buy ? value : side == TradeSide.Sell ? -value : 0);
            view.IsLeveraged = counts && after != 0 && (contract || after < 0 || cash < 0 || account.Contracts.Count > 0);
            if (!view.IsLeveraged) return view;
            view.Times = backing <= 0 ? Fix.Zero : Fix.FromRaw((long)(Math.Min(9_999m, full / backing) * Fix.Scale));
            view.CallPrice = PriceWhere(backing, keepOthers, part);
            view.ClosePrice = PriceWhere(backing, closeOthers, broker.CloseAtFor(listing).ToDecimal());
            return view;

            // Own money moves with the whole position, and what must stay moves with its value. This is where the two meet.
            long PriceWhere(decimal own, decimal others, decimal keep)
            {
                decimal units = (decimal)after * size / 100;
                decimal at = (others - own + units * mark) / (units - Math.Abs(units) * keep);
                return at <= 0 || at > Exchange.HighestPrice ? 0 : Exchange.RoundPrice((long)at);
            }
        }

        private static Money Clip(decimal cents) => Money.FromCents((long)Math.Max(-9e18m, Math.Min(9e18m, cents)));
    }
}
