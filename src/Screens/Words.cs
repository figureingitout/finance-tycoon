using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>Numbers and names the way every screen writes them.</summary>
    internal static class Words
    {
        public const string Disclaimer = "All companies are fictional. This is a game, not financial advice.";

        public const string CoinDisclaimer = "All coins are fictional. This is a game, not financial advice.";

        private static CultureInfo Plain => CultureInfo.InvariantCulture;

        private const int SquareFeetInAcre = Estate.SquareFeetInAcre;

        /// <summary>Money for lists: cents only below a thousand dollars.</summary>
        public static string Money(Money amount)
        {
            decimal dollars = Math.Abs(amount.Cents / 100m);
            string text = dollars >= 100_000_000m ? Big(dollars) : dollars.ToString(dollars < 1000 && amount.Cents % 100 != 0 ? "N2" : "N0", Plain);
            return (amount.Cents < 0 && text != "0" ? "-$" : "$") + text;
        }

        /// <summary>Money for figures where every cent counts, such as what one tick is worth.</summary>
        public static string Cents(Money amount) => (amount.Cents < 0 ? "-$" : "$") + Math.Abs(amount.Cents / 100m).ToString("N2", Plain);

        /// <summary>A number with the four digits that say the most, such as 1.12 or 0.7134.</summary>
        public static string Digits(decimal value) => value.ToString(value >= 100 ? "N0" : value >= 1 ? "0.00" : "0.00##", Plain);

        /// <summary>An amount of any money, rounded to what one remembers of it, such as 1.24 million.</summary>
        public static string Rounded(decimal amount)
        {
            decimal size = Math.Abs(amount);
            return size >= 1_000_000_000_000m ? (amount / 1_000_000_000_000m).ToString("0.00", Plain) + " trillion" : size >= 1_000_000_000m ? (amount / 1_000_000_000m).ToString("0.00", Plain) + " billion"
                : size >= 1_000_000m ? (amount / 1_000_000m).ToString("0.00", Plain) + " million" : amount.ToString("N0", Plain);
        }

        /// <summary>Large amounts in a few letters, such as $4.90T.</summary>
        public static string Short(Money amount)
        {
            decimal dollars = Math.Abs(amount.Cents / 100m);
            return (amount.Cents < 0 ? "-$" : "$") + (dollars >= 1_000_000m ? Big(dollars) : dollars.ToString("N0", Plain));
        }

        /// <summary>Like <see cref="Short"/>, with thousands as K from ten thousand up.</summary>
        public static string Tight(Money amount)
        {
            decimal dollars = Math.Abs(amount.Cents / 100m);
            return dollars < 10_000m || dollars >= 999_950m ? Short(amount) : (amount.Cents < 0 ? "-$" : "$") + (dollars / 1_000m).ToString("0.0", Plain) + "K";
        }

        private static string Big(decimal dollars) =>
            dollars >= 1_000_000_000_000m ? (dollars / 1_000_000_000_000m).ToString(dollars < 999_995_000_000_000m ? "N2" : "N0", Plain) + "T"
            : dollars >= 1_000_000_000m ? (dollars / 1_000_000_000m).ToString("0.00", Plain) + "B" : (dollars / 1_000_000m).ToString("0.0", Plain) + "M";

        public static Money Size(Money amount) => amount < Sim.Core.Money.Zero ? -amount : amount;

        /// <param name="price">In ten-thousandths of a dollar.</param>
        public static string Price(long price, bool exact = false) =>
            (price < 0 ? "-$" : "$") + (Math.Abs(price) / 10_000m).ToString(exact || Math.Abs(price) < 10_000 ? "#,0.00##" : "N2", Plain);

        /// <param name="quote">Something whose price may be for some power of ten of it, such as a coin. The price of one is what people know.</param>
        public static string Price(long price, QuoteView quote) => quote.IsCoin ? CoinEngine.PriceWords(price, quote.Power) : Price(price);
        public static string Price(long price, AssetKind kind, int power) => kind == AssetKind.Coin ? CoinEngine.PriceWords(price, power) : Price(price);

        /// <summary>The price of one coin as a player would type it, with five figures that count.</summary>
        public static string Typed(long price, QuoteView quote)
        {
            if (!quote.IsCoin) return Typed(price);
            decimal dollars = CoinEngine.CoinPrice(price, quote.Power);
            int digits = 5;
            for (decimal part = dollars; part > 0 && part < 0.1m && digits < 18; part *= 10) digits++;
            return dollars >= 1 ? dollars.ToString("0.00", Plain) : dollars.ToString("0.00" + new string('#', digits - 2), Plain);
        }

        /// <summary>Reads a price that a player typed for one of something, into what the exchange counts in.</summary>
        public static bool TryPrice(string text, QuoteView quote, out long price)
        {
            price = 0;
            if (!decimal.TryParse(text.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, Plain, out decimal typed) || typed <= 0 || typed > 10_000_000_000m) return false;
            decimal units = typed * 10_000m;
            for (int i = 0; i < quote.Power; i++) units *= 10;
            for (int i = quote.Power; i < 0; i++) units /= 10;
            if (units < 1 || units > Exchange.HighestPrice) return false;
            price = (long)units;
            return true;
        }

        /// <summary>Reads a number of coins, such as 0.25, into the units that the exchange counts in.</summary>
        public static bool TryCoins(string text, int power, out long units)
        {
            units = 0;
            if (!decimal.TryParse(text.Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, Plain, out decimal typed) || typed <= 0 || typed > 1_000_000_000_000_000_000m) return false;
            for (int i = 0; i < power; i++) typed /= 10;
            for (int i = power; i < 0; i++) typed *= 10;
            if (typed < 1 || typed > Exchange.MostShares) return false;
            units = (long)typed;
            return true;
        }

        /// <summary>A number of coins as a player would type it.</summary>
        public static string TypedCoins(long units, int power) => CoinEngine.Words(units, power).Replace(",", "");

        public static string Coins(long units, int power)
        {
            string text = CoinEngine.Words(Math.Abs(units), power);
            return text + (text == "1" ? " coin" : " coins");
        }

        /// <summary>How much of something there is, without a word for it.</summary>
        public static string Amount(long number, QuoteView quote) => quote.IsCoin ? CoinEngine.Words(number, quote.Power) : Number(number);

        /// <summary>A price without the sign, as a player would type it.</summary>
        public static string Typed(long price) => (price / 10_000m).ToString(price < 10_000 ? "0.00##" : "0.00", Plain);
        public static string Typed(Money amount) => (amount.Cents / 100m).ToString(amount.Cents % 100 == 0 ? "0" : "0.00", Plain);

        /// <summary>Reads an amount the player typed, such as 500 or $1,250.50.</summary>
        public static bool TryMoney(string text, out Money amount)
        {
            bool good = decimal.TryParse(text.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, Plain, out decimal typed) && typed > 0 && typed <= 90_000_000_000_000_000m;
            amount = good ? Sim.Core.Money.FromCents((long)(typed * 100)) : Sim.Core.Money.Zero;
            return good && amount.Cents > 0;
        }

        /// <summary>Reads a price for one share.</summary>
        public static bool TryPrice(string text, out long price)
        {
            bool good = decimal.TryParse(text.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, Plain, out decimal typed) && typed >= 0.01m && typed <= 10_000_000m;
            price = good ? (long)(typed * 10_000m) : 0;
            return good;
        }

        /// <summary>Reads a number of shares.</summary>
        public static bool TryCount(string text, out long number) => long.TryParse(text.Replace(",", "").Trim(), NumberStyles.None, Plain, out number) && number > 0;

        public const string BadMoney = "Enter an amount such as 500.";
        public static string Points(long index) => (index / 10_000m).ToString("N0", Plain);
        public static string Percent(Fix share, string format = "0.0") => (share.ToDecimal() * 100).ToString(format, Plain) + "%";

        /// <summary>The size of a move. An arrow or a word beside it says which way.</summary>
        public static string Move(Fix change) => (Math.Abs(change.ToDecimal()) * 100).ToString("0.0", Plain) + "%";
        public static string Signed(Fix change) => (change < Fix.Zero ? "-" : "+") + Move(change);
        public static string Times(Fix value) => value.ToDecimal().ToString("0.0", Plain);
        public static string Whole(Fix value) => decimal.Truncate(value.ToDecimal()).ToString(Plain);
        public static string Number(long value) => value.ToString("N0", Plain);
        public static string Count(long number, string thing) => Number(number) + " " + thing + (number == 1 ? "" : "s");

        /// <summary>The size of a piece of land. Floors inside buildings are in square feet.</summary>
        public static string Acres(long squareFeet)
        {
            decimal acres = squareFeet / (decimal)SquareFeetInAcre;
            string text = acres.ToString(acres < 100 ? "0.##" : "N0", Plain);
            return text + (text == "1" ? " acre" : " acres");
        }

        /// <summary>What an acre costs if this much land costs that much.</summary>
        public static Money AnAcre(Money price, long squareFeet) => Sim.Core.Money.FromCents(WideMath.MulDiv(price.Cents, SquareFeetInAcre, Math.Max(1, squareFeet)));

        public static string Units(long number, AssetKind kind) => Count(Math.Abs(number), UnitName(kind));
        public static string Units(long number, QuoteView quote) => Units(number, quote.Kind, quote.Full, quote.Power);
        public static string Units(long number, AssetKind kind, int full, int power = 0) => kind == AssetKind.Coin ? Coins(number, power) : kind == AssetKind.Future || kind == AssetKind.Currency ? Sim.Contracts.ContractEngine.Words(Math.Abs(number), full) : Units(number, kind);

        /// <summary>How much trades or waits in a market. Nobody counts the odd micro contract there.</summary>
        public static string Lots(long number, QuoteView quote) => quote.Full > 1 && number >= quote.Full ? Count(number / quote.Full, "contract") : Units(number, quote);
        public static string UnitName(AssetKind kind) => kind == AssetKind.Coin ? "coin" : kind == AssetKind.Bond ? "bond" : kind == AssetKind.Future || kind == AssetKind.Currency ? "contract" : "share";
        public static string Chance(Fix share) => share < Fix.Ratio(1, 100) ? "Under 1%" : decimal.Truncate(share.ToDecimal() * 100).ToString(Plain) + "%";

        public static Tone ToneOf(Fix change) => change > Fix.Zero ? Tone.Up : change < Fix.Zero ? Tone.Down : Tone.Quiet;
        public static Tone ToneOf(Money change) => change.Cents > 0 ? Tone.Up : change.Cents < 0 ? Tone.Down : Tone.Quiet;

        public static string Until(GameDate day, GameDate today)
        {
            long days = day.DayNumber - today.DayNumber;
            return days <= 0 ? "Today" : days == 1 ? "Tomorrow" : days < 7 ? "In " + days + " days" : day.Words;
        }

        /// <summary>Such as "Mon, Jan 4, 2027".</summary>
        public static string Day(GameDate date) => Weekdays[date.Weekday - 1] + ", " + date.Words;
        private static readonly string[] Weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        /// <summary>Such as "9:05 AM".</summary>
        public static string Minute(int hour, int minute) => Hour(hour).Replace(" ", ":" + minute.ToString("00", CultureInfo.InvariantCulture) + " ");

        /// <summary>What the stock market is doing. It never closes, but few people trade outside the main hours.</summary>
        public static string SessionName(MarketSession session, bool weekend) => weekend ? "Weekend trading" : session == MarketSession.Main ? "Market open"
            : session == MarketSession.Early ? "Early trading" : session == MarketSession.Late ? "Late trading" : "Night trading";

        /// <summary>Such as "9 AM".</summary>
        public static string Hour(int hour) => (hour % 12 == 0 ? 12 : hour % 12).ToString(CultureInfo.InvariantCulture) + (hour % 24 < 12 ? " AM" : " PM");

        public static string PlayTime(long milliseconds)
        {
            long minutes = milliseconds / 60_000;
            return minutes < 60 ? minutes + " min played" : minutes / 60 + " h " + minutes % 60 + " min played";
        }

        public static string SectorName(Sector sector)
        {
            switch (sector)
            {
                case Sector.ConsumerDiscretionary: return "Shopping and leisure";
                case Sector.ConsumerStaples: return "Everyday goods";
                case Sector.HealthCare: return "Health care";
                case Sector.RealEstate: return "Real estate";
                case Sector.Financials: return "Finance";
                case Sector.Industrials: return "Industry";
                default: return sector.ToString();
            }
        }

        /// <summary>What something on the exchange is, in a few words.</summary>
        /// <summary>What chart traders call what they saw, which way it speaks for, and when.</summary>
        public static string SetupName(QuoteView quote) =>
            (quote.Setup == SetupKind.StretchAndSnap ? "Stretch & Snap" : quote.Setup == SetupKind.CrossWithTrend ? "Averages crossed" : "Back from a band") + (quote.SetupSide > 0 ? ", for a rise" : ", for a fall") + " \u00B7 " + quote.SetupDay.Words.Split(',')[0];

        public static string KindName(QuoteView quote)
        {
            if (quote.Kind == AssetKind.Share) return quote.State == CompanyState.Failing ? "Bankrupt" : quote.State == CompanyState.BeingBought ? "Being bought" : SectorName(quote.Sector);
            if (quote.Kind == AssetKind.Bond) return quote.Rating == 0 ? "Government" : "Rated " + RatingName(quote.Rating);
            if (quote.Kind == AssetKind.Future) return "Until " + quote.Ends.Words;
            if (quote.IsCoin) return quote.IsDead ? "Gone" : quote.IsDown ? "Network down" : !quote.IsSmall ? "Main coin" : quote.IsNew ? "New small coin" : "Small coin";
            if (quote.Kind == AssetKind.Currency) return "Per " + quote.PricedPer;
            if (quote.Multiple < 0) return "Daily, the other way";
            if (quote.Multiple > 1) return "Daily, " + quote.Multiple + " times the move";
            if (quote.Fund == FundKind.Own) return "ETF";
            return quote.Fund == FundKind.Gold ? "Gold" : quote.Fund == FundKind.Shares ? quote.IsBroad ? "Index fund" : "Fund of shares" : "Fund of bonds";
        }

        /// <summary>From AAA, the safest, to D.</summary>
        public static string RatingName(CreditRating rating) => rating.ToString();

        public static string BandName(CreditBand band) => band == CreditBand.VeryGood ? "Very good" : band.ToString();

        public static string SideName(TradeSide side) => side == TradeSide.Buy ? "Buy" : side == TradeSide.Sell ? "Sell" : side == TradeSide.Short ? "Sell short" : "Buy back";
        public static string Did(TradeSide side) => side == TradeSide.Buy ? "Bought" : side == TradeSide.Sell ? "Sold" : side == TradeSide.Short ? "Sold short" : "Bought back";

        public static string ReasonName(TradeReason reason)
        {
            switch (reason)
            {
                case TradeReason.LooksCheap: return "Looked cheap";
                case TradeReason.Growing: return "Growing fast";
                case TradeReason.PriceTrend: return "Price was rising";
                case TradeReason.News: return "News";
                case TradeReason.Dividends: return "Dividends";
                case TradeReason.LongTerm: return "Long-term plan";
                case TradeReason.TakeProfit: return "Took the profit";
                case TradeReason.CutLoss: return "Cut the loss";
                case TradeReason.NeedMoney: return "Needed the money";
                case TradeReason.TryingItOut: return "Trying it out";
                case TradeReason.FallingPrice: return "Price was falling";
                case TradeReason.Interest: return "Interest";
                case TradeReason.Protects: return "As protection";
                default: return "No reason noted";
            }
        }

        public static IReadOnlyList<TradeReason> ReasonsFor(TradeSide side, AssetKind kind)
        {
            bool contract = kind == AssetKind.Future || kind == AssetKind.Currency;
            if (contract && side == TradeSide.Buy) return new[] { TradeReason.LooksCheap, TradeReason.PriceTrend, TradeReason.News, TradeReason.Interest, TradeReason.Protects, TradeReason.TryingItOut };
            if (contract && side == TradeSide.Short) return new[] { TradeReason.FallingPrice, TradeReason.News, TradeReason.Interest, TradeReason.Protects, TradeReason.TryingItOut };
            if (kind == AssetKind.Coin && side == TradeSide.Buy) return new[] { TradeReason.LooksCheap, TradeReason.PriceTrend, TradeReason.News, TradeReason.LongTerm, TradeReason.TryingItOut };
            switch (side)
            {
                case TradeSide.Buy:
                    return new[] { TradeReason.LooksCheap, TradeReason.Growing, TradeReason.PriceTrend, TradeReason.News, TradeReason.Dividends, TradeReason.LongTerm, TradeReason.TryingItOut };
                case TradeSide.Short: return new[] { TradeReason.FallingPrice, TradeReason.News, TradeReason.TryingItOut };
                default: return new[] { TradeReason.TakeProfit, TradeReason.CutLoss, TradeReason.NeedMoney, TradeReason.News, TradeReason.FallingPrice, TradeReason.LongTerm };
            }
        }
    }
}
