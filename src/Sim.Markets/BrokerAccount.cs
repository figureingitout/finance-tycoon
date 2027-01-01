using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    public enum TradeSide
    {
        Buy = 1,
        Sell = 2,

        /// <summary>Sell borrowed shares, hoping to buy them back for less.</summary>
        Short = 3,

        /// <summary>Buy back shares sold short.</summary>
        Cover = 4,
    }

    public enum TradeType
    {
        /// <summary>Trade now at the best prices on offer, whatever they are.</summary>
        Market = 1,

        /// <summary>Trade only at a named price or better.</summary>
        Limit = 2,

        /// <summary>Wait until the price reaches a named level, then trade at once.</summary>
        Stop = 3,

        /// <summary>Gets out of a position by itself: at a loss when the price reaches one level, or with a profit at another. Whichever comes first ends both.</summary>
        Exit = 4,

        /// <summary>
        /// Not an order to trade, but a standing one: before a future's last day the broker moves the whole position into the
        /// next one. It goes when the position does.
        /// </summary>
        Roll = 5,
    }

    /// <summary>A player's order until it is filled, cancelled or out of time.</summary>
    public sealed class PlayerOrder
    {
        public long Number { get; internal set; }
        public int Listing { get; internal set; }
        public TradeSide Side { get; internal set; }
        public TradeType Type { get; internal set; }
        public long Shares { get; internal set; }
        public long Filled { get; internal set; }

        /// <summary>The worst price it can trade at, or 0 for any price. A sleeping stop order sets this much aside.</summary>
        public long Limit { get; internal set; }

        /// <summary>The price that wakes a stop order, or 0.</summary>
        public long Stop { get; internal set; }

        /// <summary>
        /// The prices at which an exit order gets out, or 0 for no such price. An order that opens a position can carry them
        /// too, and then an exit order follows for everything it buys or sells short.
        /// </summary>
        public long ExitStop { get; internal set; }
        public long ExitTarget { get; internal set; }

        /// <summary>For exit orders, the number of the order that brought them along, or 0.</summary>
        public long ExitOf { get; internal set; }

        /// <summary>True if it stays until cancelled.</summary>
        public bool Lasting { get; internal set; }
        public GameDate Placed { get; internal set; }

        /// <summary>What the filled part cost or brought in.</summary>
        public Money Value { get; internal set; }
        internal long BookId;

        public long Remaining => Shares - Filled;
        public bool IsBuying => Side == TradeSide.Buy || Side == TradeSide.Cover;

        /// <summary>True if filling it makes a position bigger.</summary>
        public bool IsOpening => Side == TradeSide.Buy || Side == TradeSide.Short;
        public bool IsAsleep => (Type == TradeType.Stop || Type == TradeType.Exit) && BookId == 0;

        /// <summary>Each share became several, so a sleeping order now stands for more of them at lower prices.</summary>
        /// <param name="fine">True for things whose prices move in hundredths of a cent.</param>
        internal void Split(int parts, bool fine)
        {
            Shares *= parts;
            Filled *= parts;
            Limit = Less(Limit);
            Stop = Less(Stop);
            ExitStop = Less(ExitStop);
            ExitTarget = Less(ExitTarget);
            long Less(long price) => price == 0 ? 0 : fine ? Math.Max(Exchange.Tick, price / parts) : Exchange.RoundPrice(price / parts);
        }

        /// <summary>The same for units that were joined. Returns false if nothing is left to order.</summary>
        internal bool Join(int parts)
        {
            Shares /= parts;
            Filled /= parts;
            Limit = More(Limit);
            Stop = More(Stop);
            ExitStop = More(ExitStop);
            ExitTarget = More(ExitTarget);
            return Remaining > 0;
            long More(long price) => Math.Min(Exchange.HighestPrice, price * parts);
        }

        internal static PlayerOrder Sync(StateSync s, PlayerOrder o)
        {
            o ??= new PlayerOrder();
            o.Number = s.Value("number", o.Number);
            o.Listing = s.Value("listing", o.Listing);
            o.Side = (TradeSide)s.Value("side", (int)o.Side);
            o.Type = (TradeType)s.Value("type", (int)o.Type);
            o.Shares = s.Value("shares", o.Shares);
            o.Filled = s.Value("filled", o.Filled);
            o.Limit = s.Value("limit", o.Limit);
            o.Stop = s.Value("stop", o.Stop);
            o.ExitStop = s.Value("exit_stop", o.ExitStop);
            o.ExitTarget = s.Value("exit_target", o.ExitTarget);
            o.ExitOf = s.Value("exit_of", o.ExitOf);
            o.Lasting = s.Value("lasting", o.Lasting);
            o.Placed = s.Value("placed", o.Placed);
            o.Value = s.Value("value", o.Value);
            o.BookId = s.Value("book_id", o.BookId);
            return o;
        }
    }

    /// <summary>Shares bought or sold short together, kept apart so that tax can tell old from new.</summary>
    public sealed class Lot
    {
        public int Listing { get; internal set; }

        /// <summary>Below zero for shares sold short.</summary>
        public long Shares { get; internal set; }

        /// <summary>What was paid for them, or what selling them short brought in.</summary>
        public Money Cost { get; internal set; }
        public GameDate Opened { get; internal set; }

        internal static Lot Sync(StateSync s, Lot lot)
        {
            lot ??= new Lot();
            lot.Listing = s.Value("listing", lot.Listing);
            lot.Shares = s.Value("shares", lot.Shares);
            lot.Cost = s.Value("cost", lot.Cost);
            lot.Opened = s.Value("opened", lot.Opened);
            return lot;
        }
    }

    /// <summary>One order's trades within one hour, for the history screen.</summary>
    public sealed class TradeRecord
    {
        public GameDate Date { get; internal set; }
        public int Hour { get; internal set; }
        public long Order { get; internal set; }
        public int Listing { get; internal set; }
        public TradeSide Side { get; internal set; }
        public long Shares { get; internal set; }
        public Money Value { get; internal set; }

        /// <summary>Profit or loss on whatever this trade closed.</summary>
        public Money Gain { get; internal set; }

        /// <summary>The average price, in ten-thousandths of a dollar. For contracts it still has to be divided by their size.</summary>
        internal long Price => WideMath.MulDiv(Value.Cents, Exchange.Tick, Shares);

        internal static TradeRecord Sync(StateSync s, TradeRecord r)
        {
            r ??= new TradeRecord();
            r.Date = s.Value("date", r.Date);
            r.Hour = s.Value("hour", r.Hour);
            r.Order = s.Value("order", r.Order);
            r.Listing = s.Value("listing", r.Listing);
            r.Side = (TradeSide)s.Value("side", (int)r.Side);
            r.Shares = s.Value("shares", r.Shares);
            r.Value = s.Value("value", r.Value);
            r.Gain = s.Value("gain", r.Gain);
            return r;
        }
    }

    /// <summary>A bet on one contract, and what has not been paid out of it yet.</summary>
    public sealed class ContractPosition
    {
        public int Listing { get; internal set; }

        /// <summary>What the position was worth when it was last settled, plus what was bought and less what was sold since. Below zero when short.</summary>
        internal Money Carried;

        /// <summary>What the position was worth at the prices it was opened at. Below zero when short.</summary>
        public Money Entry { get; internal set; }
        public GameDate Opened { get; internal set; }

        /// <summary>Interest earned or paid while holding a currency.</summary>
        public Money Interest { get; internal set; }

        internal static ContractPosition Sync(StateSync s, ContractPosition p)
        {
            p ??= new ContractPosition();
            p.Listing = s.Value("listing", p.Listing);
            p.Carried = s.Value("carried", p.Carried);
            p.Entry = s.Value("entry", p.Entry);
            p.Opened = s.Value("opened", p.Opened);
            p.Interest = s.Value("interest", p.Interest);
            return p;
        }
    }

    public enum MarginState
    {
        Fine = 0,

        /// <summary>Close to a call. Nothing has to be done yet.</summary>
        Warned = 1,

        /// <summary>The player must add money or close positions before the deadline.</summary>
        Called = 2,

        /// <summary>The broker is closing positions.</summary>
        Selling = 3,
    }

    /// <summary>One player's account with the broker.</summary>
    public sealed class BrokerAccount
    {
        public ActorId Actor { get; internal set; }

        /// <summary>The account's place among the exchange's traders.</summary>
        public int Trader { get; internal set; }

        /// <summary>True if the player may borrow from the broker.</summary>
        public bool Margin { get; internal set; }
        public Money Loan { get; internal set; }

        /// <summary>Cash kept back for bids and offers that are still open. It cannot be spent or moved until they end.</summary>
        public Money SetAside { get; internal set; }
        public MarginState State { get; internal set; }

        /// <summary>What a loan costs a year above the base rate.</summary>
        public Fix Spread { get; internal set; } = Fix.Ratio(2, 100);

        /// <summary>True while everything is being sold for a bankruptcy.</summary>
        public bool ClosesAll { get; internal set; }

        /// <summary>A margin call must be met before the close of this day.</summary>
        public GameDate Deadline { get; internal set; }
        public List<PlayerOrder> Orders { get; } = new List<PlayerOrder>();
        public List<Lot> Lots { get; } = new List<Lot>();
        public List<ContractPosition> Contracts { get; } = new List<ContractPosition>();
        public List<TradeRecord> History { get; } = new List<TradeRecord>();

        /// <summary>Coins the owner keeps where the broker cannot reach them.</summary>
        public List<WalletCoins> Wallet { get; } = new List<WalletCoins>();

        /// <summary>Options held, and options sold that the player still answers for.</summary>
        public List<OptionPosition> Options { get; } = new List<OptionPosition>();
        public List<OptionOrder> OptionOrders { get; } = new List<OptionOrder>();
        public List<OptionRecord> OptionHistory { get; } = new List<OptionRecord>();

        /// <summary>Totals since the account opened.</summary>
        public Money GainsTaken { get; internal set; }
        public Money DividendsPaid { get; internal set; }
        public Money CostsPaid { get; internal set; }

        /// <summary>The number given to the newest order.</summary>
        public long LastOrder { get; internal set; }

        internal void Sync(StateSync s)
        {
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Trader = s.Value("trader", Trader);
            Margin = s.Value("margin", Margin);
            Loan = s.Value("loan", Loan);
            SetAside = s.Value("set_aside", SetAside);
            State = (MarginState)s.Value("state", (int)State);
            Spread = s.Value("spread", Spread);
            ClosesAll = s.Value("closes_all", ClosesAll);
            Deadline = s.Value("deadline", Deadline);
            GainsTaken = s.Value("gains_taken", GainsTaken);
            DividendsPaid = s.Value("dividends_paid", DividendsPaid);
            CostsPaid = s.Value("costs_paid", CostsPaid);
            LastOrder = s.Value("last_order", LastOrder);
            s.List("orders", Orders, PlayerOrder.Sync);
            s.List("lots", Lots, Lot.Sync);
            s.List("contracts", Contracts, ContractPosition.Sync);
            s.List("history", History, TradeRecord.Sync);
            s.List("wallet", Wallet, WalletCoins.Sync);
            s.List("options", Options, OptionPosition.Sync);
            s.List("option_orders", OptionOrders, OptionOrder.Sync);
            s.List("option_history", OptionHistory, OptionRecord.Sync);
        }
    }

    public enum BrokerEventKind
    {
        /// <summary>An order finished. The amount is what it cost or brought in.</summary>
        OrderFilled = 1,

        /// <summary>An order ran out of time or could no longer be paid for.</summary>
        OrderDropped = 2,

        /// <summary>Profit or loss on something held a year or less.</summary>
        ShortTermGain = 3,
        LongTermGain = 4,

        /// <summary>Below zero when the player was short and had to pay it.</summary>
        Dividend = 5,
        Warned = 6,
        Called = 7,
        CallMet = 8,
        SellingStarted = 9,
        SellingDone = 10,

        /// <summary>Everything was sold and this much is still owed to the broker.</summary>
        Shortfall = 11,

        /// <summary>A bond ended and was paid back. Below zero when the player was short.</summary>
        Repaid = 12,

        /// <summary>The day's gain or loss on a future or a currency, paid in cash.</summary>
        ContractGain = 13,

        /// <summary>A day of interest on a currency. Below zero for a cost.</summary>
        CurrencyInterest = 14,

        /// <summary>A future reached its last day. The amount is the whole gain or loss since it was opened.</summary>
        ContractEnded = 15,

        /// <summary>Coins came back to the broker, or are no longer locked up.</summary>
        CoinsArrived = 16,
        CoinsUnlocked = 17,

        /// <summary>New coins for coins that are locked up. The amount is what they were worth that day.</summary>
        Reward = 18,

        /// <summary>Thieves took coins that the broker kept.</summary>
        Stolen = 19,

        /// <summary>An order for options found its price, or was dropped.</summary>
        OptionsFilled = 20,
        OptionsDropped = 21,

        /// <summary>Options were used or paid out, or ended worthless.</summary>
        OptionsEnded = 22,
    }

    /// <summary>What became of moving a position in a future to a later last day.</summary>
    public readonly struct RollResult
    {
        public readonly TradeOutcome Outcome;

        /// <summary>What moves, which can be a part of what is held. Below zero when short.</summary>
        public readonly long Shares;
        public readonly long Closed;
        public readonly long Opened;

        /// <summary>What the new position needs as a deposit, and what there is for it.</summary>
        public readonly Money Needed;
        public readonly Money Room;

        public RollResult(TradeOutcome outcome, long shares, long closed, long opened, Money needed, Money room)
        {
            Outcome = outcome;
            Shares = shares;
            Closed = closed;
            Opened = opened;
            Needed = needed;
            Room = room;
        }
    }

    /// <summary>Something the rest of the game must hear about, such as a gain to tax.</summary>
    public readonly struct BrokerEvent
    {
        public readonly BrokerAccount Account;
        public readonly BrokerEventKind Kind;
        public readonly int Listing;
        public readonly Money Amount;
        public readonly PlayerOrder? Order;

        /// <summary>How many coins it is about. Zero for everything else.</summary>
        public readonly long Units;

        /// <summary>For orders of options, and for options that ended.</summary>
        public readonly OptionOrder? Options;
        public readonly OptionRecord? Record;

        public BrokerEvent(BrokerAccount account, BrokerEventKind kind, int listing, Money amount, PlayerOrder? order = null, long units = 0, OptionOrder? options = null, OptionRecord? record = null)
        {
            Options = options;
            Record = record;
            Units = units;
            Account = account;
            Kind = kind;
            Listing = listing;
            Amount = amount;
            Order = order;
        }
    }

    public enum TradeOutcome
    {
        Done = 0,
        BadAmount = 1,
        BadPrice = 2,
        NotEnoughMoney = 3,
        NotEnoughShares = 4,

        /// <summary>Shorting needs a margin account.</summary>
        NeedsMargin = 5,

        /// <summary>Nobody has more of these shares to lend.</summary>
        NothingToBorrow = 6,

        /// <summary>A share cannot be held and sold short at the same time.</summary>
        WrongWay = 7,
        BrokerIsSelling = 8,
        TooManyOrders = 9,
        NoSuchOrder = 10,
        StillBorrowing = 11,

        /// <summary>More of one contract than anyone may hold.</summary>
        TooLarge = 12,

        /// <summary>Trading in it is stopped for a while, so only orders with a price can wait.</summary>
        Halted = 13,

        /// <summary>Nobody sells one at a price that can be paid, or nobody buys.</summary>
        NobodyThere = 14,

        /// <summary>A stop-loss or profit target on the wrong side of the price.</summary>
        BadExit = 15,

        /// <summary>The shares stand behind calls that the player sold.</summary>
        BehindOptions = 16,
    }
}
