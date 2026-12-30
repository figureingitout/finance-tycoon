using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// The players' broker. It checks that an order can be paid for, keeps lots for tax, lends money and shares, and
    /// closes positions when a loan is no longer safe. Its orders go into the same books as everyone else's.
    /// </summary>
    public sealed partial class Broker
    {
        public const int MostOrders = 50;
        public const int HistoryKept = 500;

        /// <summary>With less <see cref="Backing"/> than this the broker closes positions at once, without a call.</summary>
        public Money ClosesBelow(BrokerAccount account)
        {
            Money total = ContractDeposit(account, false) * HopelessContracts;
            if (account.Options.Count > 0)
            {
                OptionNeeds needs = NeedsOf(account);
                total += needs.Worth + (needs.Keep - needs.Worth) * HopelessContracts;
            }
            if (!account.Margin) return total;
            Positions(account, out Money held, out Money shorted);
            return total + (held + shorted) * HopelessAt;
        }

        /// <summary>What one position adds to <see cref="ClosesBelow"/>, as a part of its value.</summary>
        public Fix CloseAtFor(int listing) => TermsOf(listing) is ContractTerms terms ? terms.ToKeep * HopelessContracts : HopelessAt;

        /// <summary>The share of a new position that must be the player's own money.</summary>
        public static readonly Fix ToOpen = Fix.Ratio(50, 100);

        /// <summary>The share that must stay the player's own money.</summary>
        public static readonly Fix ToKeepLong = Fix.Ratio(25, 100);
        public static readonly Fix ToKeepShort = Fix.Ratio(30, 100);

        /// <summary>How much more than its own price a sleeping stop order to buy sets aside.</summary>
        private static readonly Fix StopReach = Fix.Ratio(10, 100);
        private static readonly Fix ForcedReach = Fix.Ratio(15, 100);
        private static readonly Fix WarnAt = Fix.Ratio(12, 10);
        private static readonly Fix HopelessAt = Fix.Ratio(5, 100);
        private static readonly Fix HopelessContracts = Fix.Ratio(20, 100);

        /// <summary>The most of a company's shares that can be sold short at once.</summary>
        public static readonly Fix MostShorted = Fix.Ratio(20, 100);
        private static readonly Fix LowestBorrowFee = Fix.Ratio(5, 1000);
        private static readonly Fix HighestBorrowFee = Fix.Ratio(25, 100);

        private readonly LedgerBook _ledger;
        private readonly Exchange _exchange;
        private readonly AccountId _lender;
        private readonly List<BrokerAccount> _accounts = new List<BrokerAccount>();
        private GameDate _today;
        private int _hour;
        private PlayerOrder? _placing;

        /// <summary>Nobody may hold more of one contract than trades in this many normal days.</summary>
        public const int MostDaysOfTrade = 20;

        /// <param name="lender">The account that loans come from, and that contracts are settled with. It may go below zero.</param>
        public Broker(LedgerBook ledger, Exchange exchange, AccountId lender)
        {
            _ledger = ledger;
            _exchange = exchange;
            _lender = lender;
            exchange.BeforeFill = BeforeFill;
            exchange.AfterFill = AfterFill;
        }

        public IReadOnlyList<BrokerAccount> Accounts => _accounts;

        /// <summary>What happened since the game world last looked. It clears this after reading.</summary>
        public List<BrokerEvent> Events { get; } = new List<BrokerEvent>();

        public BrokerAccount Open(ActorId actor, AccountId cash)
        {
            var account = new BrokerAccount { Actor = actor, Trader = _exchange.AddTrader(actor, cash, false) };
            _accounts.Add(account);
            _exchange.ReportFrom = _accounts[0].Trader;
            return account;
        }

        public BrokerAccount? AccountOf(ActorId actor) => _accounts.Find(item => item.Actor == actor);

        public void SetTime(GameDate today, int hour)
        {
            _today = today;
            _hour = hour;
        }

        // ---- What an account is worth ----------------------------------------------------------------------

        public long SharesOf(BrokerAccount account, int listing) => _exchange.Traders[account.Trader].SharesOf(listing);
        public Money Cash(BrokerAccount account) => _exchange.CashOf(account.Trader);

        private ContractTerms? TermsOf(int listing) => _exchange.Listings[listing].Terms;
        public bool IsContract(int listing) => TermsOf(listing) != null;

        /// <summary>What a number of shares or contracts is worth. For contracts it is the full value, not the deposit.</summary>
        public Money ValueOf(int listing, long shares) => CostOf(listing, TermsOf(listing)?.Mark ?? _exchange.Listings[listing].Last, shares);

        /// <summary>What lenders count for a position. A price that players pushed there themselves does not count until it has held.</summary>
        private Money SafeValueOf(int listing, long shares) => CostOf(listing, TermsOf(listing)?.Mark ?? _exchange.FairPrice(listing, shares > 0), Math.Abs(shares));
        private Money CostOf(int listing, long price, long shares) => Exchange.Cost(price, checked(shares * (TermsOf(listing)?.Size ?? 1)));

        /// <summary>The average price of a finished order or trade, in ten-thousandths of a dollar.</summary>
        public long PriceOf(int listing, Money value, long shares) => shares == 0 ? 0 : WideMath.MulDiv(value.Cents, Exchange.Tick, shares * (TermsOf(listing)?.Size ?? 1));
        public long PriceOf(TradeRecord trade) => PriceOf(trade.Listing, trade.Value, trade.Shares);
        public ContractPosition? ContractOf(BrokerAccount account, int listing) => account.Contracts.Find(item => item.Listing == listing);

        /// <summary>The most of one contract that one player may hold.</summary>
        public long MostOf(int listing) => _exchange.Listings[listing].NormalVolume * MostDaysOfTrade;

        /// <summary>Gains and losses on contracts since they were last settled in cash.</summary>
        public Money Unsettled(BrokerAccount account)
        {
            Money total = Money.Zero;
            foreach (ContractPosition item in account.Contracts) total += UnsettledOf(account, item);
            return total;
        }

        public Money UnsettledOf(BrokerAccount account, ContractPosition item) => ValueOf(item.Listing, SharesOf(account, item.Listing)) - item.Carried;

        /// <summary>The full value of everything traded on a deposit, whichever way the bet goes.</summary>
        public Money ContractValue(BrokerAccount account)
        {
            Money total = Money.Zero;
            foreach (ContractPosition item in account.Contracts) total += ValueOf(item.Listing, Math.Abs(SharesOf(account, item.Listing)));
            return total;
        }

        /// <summary>The deposit for contracts held now: what opening them takes, or what must stay.</summary>
        public Money ContractDeposit(BrokerAccount account, bool opening)
        {
            Money total = Money.Zero;
            foreach (ContractPosition item in account.Contracts)
            {
                ContractTerms terms = TermsOf(item.Listing)!;
                total += ValueOf(item.Listing, Math.Abs(SharesOf(account, item.Listing))) * (opening ? terms.ToOpen : terms.ToKeep);
            }
            return total;
        }

        /// <summary>
        /// What stands behind loans, contracts and options that were sold. In a margin account that is everything but options,
        /// which can lose all they are worth in days. Without one, shares are paid for in full and stay out of it, so only cash counts.
        /// </summary>
        public Money Backing(BrokerAccount account) => account.Margin ? Equity(account) - OptionValue(account) : Cash(account) + Unsettled(account) - account.Loan;

        /// <summary>The least <see cref="Backing"/> the broker accepts.</summary>
        public Money MustBack(BrokerAccount account) => account.Margin ? MustKeep(account) : ContractDeposit(account, false) + OptionDeposit(account);

        /// <summary>The share of a new position that must be the player's own money in a margin account.</summary>
        public Fix OwnMoneyFor(int listing) => ToOpenFor(listing);
        public Fix OwnMoneyToKeep(int listing, bool shorted) => ToKeepFor(listing, shorted);

        /// <summary>The share of a position that must be the player's own money. Funds that swing harder need more.</summary>
        private Fix Needs(int listing, Fix ordinary) => Fix.Min(Fix.One, ordinary * Fix.FromInt(_exchange.Listings[listing].Weight));
        private Fix ToOpenFor(int listing) => TermsOf(listing)?.ToOpen ?? Needs(listing, ToOpen);
        private Fix ToKeepFor(int listing, bool shorted) => TermsOf(listing)?.ToKeep ?? Needs(listing, shorted ? ToKeepShort : ToKeepLong);

        /// <summary>The player's own money that opening everything held now would take.</summary>
        private Money MustOpen(BrokerAccount account)
        {
            Money total = OptionDeposit(account);
            Trader trader = _exchange.Traders[account.Trader];
            for (int i = 0; i < _exchange.Listings.Count; i++)
            {
                long shares = Beside(account, i, trader.SharesOf(i));
                if (shares != 0) total += SafeValueOf(i, shares) * ToOpenFor(i);
            }
            return total;
        }

        /// <summary>Shares, funds, bonds and coins at the broker. Contracts are not owned and nothing was borrowed for them.</summary>
        private void Positions(BrokerAccount account, out Money held, out Money shorted)
        {
            held = shorted = Money.Zero;
            Trader trader = _exchange.Traders[account.Trader];
            for (int i = 0; i < _exchange.Listings.Count; i++)
            {
                long shares = Beside(account, i, trader.SharesOf(i));
                if (shares == 0 || IsContract(i)) continue;
                if (shares > 0) held += SafeValueOf(i, shares);
                else shorted += SafeValueOf(i, shares);
            }
        }

        public Money HeldValue(BrokerAccount account)
        {
            Positions(account, out Money held, out _);
            return held;
        }

        /// <summary>What it would cost today to buy back everything sold short.</summary>
        public Money ShortValue(BrokerAccount account)
        {
            Positions(account, out _, out Money shorted);
            return shorted;
        }

        /// <summary>What would be left if every position closed at the last price lenders count and the loan was paid back.</summary>
        public Money Equity(BrokerAccount account)
        {
            Positions(account, out Money held, out Money shorted);
            return Cash(account) + held - shorted - account.Loan + Unsettled(account) + OptionValue(account);
        }

        /// <summary>The least equity the broker accepts for the positions as they are now.</summary>
        public Money MustKeep(BrokerAccount account)
        {
            Money total = OptionDeposit(account);
            Trader trader = _exchange.Traders[account.Trader];
            for (int i = 0; i < _exchange.Listings.Count; i++)
            {
                long shares = Beside(account, i, trader.SharesOf(i));
                if (shares != 0) total += SafeValueOf(i, shares) * ToKeepFor(i, shares < 0);
            }
            return total;
        }

        /// <summary>How much more can be bought or sold short right now, after everything already ordered.</summary>
        /// <param name="listing">What to buy. Below zero for an ordinary share.</param>
        public Money BuyingPower(BrokerAccount account, int listing = -1)
        {
            Money ordered = Ordered(account, true);
            if (!account.Margin && (listing < 0 || !IsContract(listing))) return Money.Max(Money.Zero, RoomForShares(account) - ordered);
            Money room = RoomToOpen(account) - ordered;
            Fix part = listing < 0 ? ToOpen : ToOpenFor(listing);
            return Money.Max(Money.Zero, Money.Min(MostPower, Money.FromCents(WideMath.MulDiv(Money.Min(room, MostPower).Cents, Fix.Scale, part.Raw))));
        }

        /// <summary>Far more than all the money in the world, so that sums stay inside a number.</summary>
        private static readonly Money MostPower = Money.FromUnits(500_000_000_000_000);

        /// <summary>Money that waiting orders need.</summary>
        private Money Ordered(BrokerAccount account, bool atLast)
        {
            Money ordered = account.SetAside;
            foreach (PlayerOrder order in account.Orders)
            {
                if (!order.IsOpening) continue;
                Money cost = CostOf(order.Listing, Math.Max(order.Limit, order.IsBuying || !atLast ? 0 : _exchange.Listings[order.Listing].Last), order.Remaining);
                ordered += account.Margin || IsContract(order.Listing) ? cost * ToOpenFor(order.Listing) : cost;
            }
            return ordered;
        }

        private Money RoomToOpen(BrokerAccount account) => Backing(account) - (account.Margin ? MustOpen(account) : ContractDeposit(account, true) + OptionDeposit(account));

        /// <summary>Without a margin account shares are paid for with cash that no contract needs. Gains count once they are paid.</summary>
        private Money RoomForShares(BrokerAccount account) => Money.Min(Cash(account), RoomToOpen(account));

        /// <summary>Money that can be moved out without borrowing or leaving an order unpaid.</summary>
        public Money FreeCash(BrokerAccount account)
        {
            if (account.Loan > Money.Zero || account.State >= MarginState.Called) return Money.Zero;
            Money free = Cash(account) - ShortValue(account);
            Money power = BuyingPower(account);
            return Money.Max(Money.Zero, Money.Min(free, account.Margin ? power * ToOpen : power));
        }

        /// <summary>The yearly rate on this account's loan. The part above the base rate follows the player's credit score.</summary>
        public static Fix LoanRate(BrokerAccount account, Fix baseRate) => baseRate + account.Spread;

        public void SetSpread(BrokerAccount account, Fix spread) => account.Spread = spread;

        /// <summary>What lenders of a share ask on top when many expect it to fall, such as shares of a company that may fail.</summary>
        public Func<int, Fix>? ExtraBorrowFee { get; set; }

        /// <summary>True for shares that everybody expects to crash, so that no owner lends them.</summary>
        public Func<int, bool>? NobodyLends { get; set; }

        /// <summary>The yearly fee for borrowing a share. It climbs as the shares left to borrow run out.</summary>
        public Fix BorrowFee(int listing)
        {
            Listing book = _exchange.Listings[listing];
            Fix used = Fix.Min(Fix.One, Fix.Ratio(book.Shorted, Math.Max(1, book.Shares)) / MostShorted);
            return LowestBorrowFee + (HighestBorrowFee - LowestBorrowFee) * used * used + (ExtraBorrowFee == null ? Fix.Zero : ExtraBorrowFee(listing));
        }

        public long SharesToBorrow(int listing)
        {
            Listing book = _exchange.Listings[listing];
            if (NobodyLends != null && NobodyLends(listing)) return 0;
            return Math.Max(0, WideMath.MulDiv(book.Shares, MostShorted.Raw, Fix.Scale) - book.Shorted);
        }

        // ---- Orders ----------------------------------------------------------------------------------------

        /// <summary>Checks an order and sends it to the exchange.</summary>
        /// <param name="price">The limit or stop price in ten-thousandths of a dollar. Not used for market and exit orders.</param>
        /// <param name="exitStop">Where to get out at a loss, for exit orders and for orders that open a position. 0 for nowhere.</param>
        /// <param name="exitTarget">Where to get out with a profit.</param>
        public TradeOutcome Place(BrokerAccount account, int listing, TradeSide side, TradeType type, long shares, long price, bool lasting, out PlayerOrder? order, long exitStop = 0, long exitTarget = 0)
        {
            order = null;
            if (shares <= 0 || shares > Exchange.MostShares) return TradeOutcome.BadAmount;
            if (type != TradeType.Market && type != TradeType.Exit && (price < Exchange.Tick || price > Exchange.HighestPrice || price % _exchange.StepOf(listing, price) != 0)) return TradeOutcome.BadPrice;
            if (account.State == MarginState.Selling) return TradeOutcome.BrokerIsSelling;
            if (account.Orders.Count >= MostOrders) return TradeOutcome.TooManyOrders;

            long last = _exchange.Listings[listing].Last;
            bool buying = side == TradeSide.Buy || side == TradeSide.Cover;
            if (type == TradeType.Stop && (buying ? price <= last : price >= last)) return TradeOutcome.BadPrice;
            if (exitStop % _exchange.StepOf(listing, exitStop) != 0 || exitTarget % _exchange.StepOf(listing, exitTarget) != 0) return TradeOutcome.BadPrice;
            if (!ExitsFit(side, type, type == TradeType.Limit || type == TradeType.Stop ? price : last, exitStop, exitTarget)) return TradeOutcome.BadExit;
            if (type == TradeType.Market && _exchange.Listings[listing].IsHalted) return TradeOutcome.Halted;
            long limit = type == TradeType.Limit ? price : type == TradeType.Market || type == TradeType.Exit ? 0 : Reach(listing, price, buying, StopReach);
            var wanted = new PlayerOrder
            {
                Listing = listing,
                Side = side,
                Type = type,
                Shares = shares,
                Limit = limit,
                Stop = type == TradeType.Stop ? price : 0,
                ExitStop = exitStop,
                ExitTarget = exitTarget,
                Lasting = type == TradeType.Exit || (lasting && type != TradeType.Market),
                Placed = _today,
            };

            long held = SharesOf(account, listing);
            long waiting = 0;
            foreach (PlayerOrder other in account.Orders)
            {
                if (other.Listing != listing) continue;
                if (other.Side == side)
                {
                    // Exit orders give way when the player gets out by hand, so they only count among themselves.
                    if ((other.Type == TradeType.Exit) == (type == TradeType.Exit)) waiting += other.Remaining;
                }
                else if (IsLong(other.Side) != IsLong(side)) return TradeOutcome.WrongWay;
            }
            switch (side)
            {
                case TradeSide.Buy:
                    if (held < 0) return TradeOutcome.WrongWay;
                    break;
                case TradeSide.Sell:
                    if (shares > Beside(account, listing, held) - waiting) return TradeOutcome.NotEnoughShares;
                    if (shares > Beside(account, listing, held) - waiting - LockedByOptions(account, listing)) return TradeOutcome.BehindOptions;
                    break;
                case TradeSide.Short:
                    if (!account.Margin && !IsContract(listing)) return TradeOutcome.NeedsMargin;
                    if (held > 0) return TradeOutcome.WrongWay;
                    if (!IsContract(listing) && shares > SharesToBorrow(listing) - waiting) return TradeOutcome.NothingToBorrow;
                    break;
                default:
                    if (shares > -held - waiting) return TradeOutcome.NotEnoughShares;
                    break;
            }
            if (wanted.IsOpening)
            {
                if (account.State == MarginState.Called) return TradeOutcome.NotEnoughMoney;
                long worst = Math.Max(limit, buying && type != TradeType.Market ? 0 : last);
                if (IsContract(listing) && shares > MostOf(listing) - Math.Abs(held) - waiting) return TradeOutcome.TooLarge;
                if (shares > long.MaxValue / (worst / Exchange.Tick) / (TermsOf(listing)?.Size ?? 1)) return TradeOutcome.BadAmount;
                if (CostOf(listing, worst, shares) > BuyingPower(account, listing)) return TradeOutcome.NotEnoughMoney;
            }

            if (type == TradeType.Market && Estimate(account, listing, side, 1, 0).Shares == 0) return TradeOutcome.NobodyThere;

            wanted.Number = ++account.LastOrder;
            account.Orders.Add(wanted);
            order = wanted;
            if (type == TradeType.Market || type == TradeType.Limit) Send(account, wanted);
            return TradeOutcome.Done;
        }

        /// <summary>A stop-loss lies on the losing side of a price and a target on the winning side.</summary>
        private static bool ExitsFit(TradeSide side, TradeType type, long price, long stop, long target)
        {
            if (stop == 0 && target == 0) return type != TradeType.Exit;
            bool opens = side == TradeSide.Buy || side == TradeSide.Short;
            if (opens == (type == TradeType.Exit)) return false;
            if (stop < 0 || target < 0 || stop > Exchange.HighestPrice || target > Exchange.HighestPrice) return false;
            return IsLong(side) ? stop < price && (target == 0 || target > price) : (stop == 0 || stop > price) && target < price;
        }

        /// <summary>An order that carried a stop-loss or a target has traded. An exit order now stands behind what it opened.</summary>
        private void AddExit(BrokerAccount account, PlayerOrder opened, long shares)
        {
            PlayerOrder? exit = account.Orders.Find(item => item.Type == TradeType.Exit && item.ExitOf == opened.Number);
            if (exit != null)
            {
                exit.Shares += shares;
                return;
            }
            account.Orders.Add(new PlayerOrder
            {
                Number = ++account.LastOrder, Listing = opened.Listing, Side = opened.Side == TradeSide.Buy ? TradeSide.Sell : TradeSide.Cover, Type = TradeType.Exit, Shares = shares,
                ExitStop = opened.ExitStop, ExitTarget = opened.ExitTarget, ExitOf = opened.Number, Lasting = true, Placed = _today,
            });
        }

        /// <summary>Exit orders never close more than is still there. The oldest ones give way first.</summary>
        private void TrimExits(BrokerAccount account)
        {
            for (int i = account.Orders.Count - 1; i >= 0; i--)
            {
                PlayerOrder order = account.Orders[i];
                if (order.Type != TradeType.Exit) continue;
                long held = AtBroker(account, order.Listing), left = order.Side == TradeSide.Sell ? held - LockedByOptions(account, order.Listing) : -held;
                for (int newer = i + 1; newer < account.Orders.Count; newer++)
                {
                    PlayerOrder other = account.Orders[newer];
                    if (other.Type == TradeType.Exit && other.Listing == order.Listing) left -= other.Remaining;
                }
                if (order.Remaining > left) order.Shares = order.Filled + Math.Max(0, left);
                if (order.Remaining <= 0) account.Orders.RemoveAt(i);
            }
        }

        private static bool IsLong(TradeSide side) => side == TradeSide.Buy || side == TradeSide.Sell;

        private long Reach(int listing, long price, bool buying, Fix distance)
        {
            long moved = WideMath.MulDiv(price, (buying ? Fix.One + distance : Fix.One - distance).Raw, Fix.Scale);
            return Math.Min(Exchange.HighestPrice, Exchange.RoundTo(_exchange.StepOf(listing, moved), moved));
        }

        private void Send(BrokerAccount account, PlayerOrder order)
        {
            // An order with a price waits for it. Any other order trades now, for as much as there is, and never waits.
            bool waits = order.Type == TradeType.Limit;
            if (order.Type == TradeType.Stop) order.Limit = 0;
            else if (order.Limit > 0) order.Limit = _exchange.Fit(order.Listing, order.IsBuying, order.Limit); // An older game may have placed it between two steps.
            _placing = order;
            order.BookId = _exchange.Sweep(order.Listing, account.Trader, order.IsBuying, order.Limit, order.Remaining, BudgetFor(account, order.Listing, order.Side, waits), order.Lasting, waits);
            _placing = null;

            // Too few may take the other side, or none at the price of a target. The rest goes back to sleep and tries again.
            if (order.Type == TradeType.Exit && order.Remaining > 0) order.BookId = 0;
            else if (!waits && order.Remaining > 0)
            {
                account.Orders.Remove(order);
                if (account.State != MarginState.Selling) Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, order.Listing, order.Value, order));
            }
            FinishOrders(account);
            TidyLoan(account);
        }

        /// <summary>The most an order may spend, or null where money cannot run out: when the price is fixed, for sellers, and for contracts.</summary>
        private Money? BudgetFor(BrokerAccount account, int listing, TradeSide side, bool priced) =>
            priced || side != TradeSide.Buy || IsContract(listing) ? (Money?)null : BuyingPower(account, listing);

        /// <summary>What an order would do if it went out now: how much trades, for how much, and where that leaves the price.</summary>
        /// <param name="limit">The worst price, or 0 for a market order.</param>
        public SweepPlan Estimate(BrokerAccount account, int listing, TradeSide side, long shares, long limit) =>
            _exchange.Plan(listing, account.Trader, side == TradeSide.Buy || side == TradeSide.Cover, limit, shares, BudgetFor(account, listing, side, limit > 0));

        public TradeOutcome Cancel(BrokerAccount account, long number)
        {
            PlayerOrder? order = account.Orders.Find(item => item.Number == number);
            if (order == null) return TradeOutcome.NoSuchOrder;
            if (order.BookId != 0) _exchange.Cancel(order.Listing, order.BookId);
            account.Orders.Remove(order);
            return TradeOutcome.Done;
        }

        public TradeOutcome SetMargin(BrokerAccount account, bool on)
        {
            if (!on)
            {
                if (account.Loan > Money.Zero || ShortValue(account) > Money.Zero || account.Orders.Exists(item => item.Side == TradeSide.Short && !IsContract(item.Listing))) return TradeOutcome.StillBorrowing;
                account.Margin = false;
                if ((account.Contracts.Count > 0 && RoomToOpen(account) < Money.Zero) || (account.Options.Count > 0 && (RoomToOpen(account) < Money.Zero || NeedsOf(account).Bare > 0)))
                {
                    account.Margin = true;
                    return TradeOutcome.StillBorrowing;
                }

                // Orders placed on borrowed money may now be too big.
                DropUnpaidOrders(account);
            }
            account.Margin = on;
            _exchange.SetMayShort(account.Trader, on);
            return TradeOutcome.Done;
        }

        // ---- Fills -----------------------------------------------------------------------------------------

        private void BeforeFill(Fill fill)
        {
            BrokerAccount? buyer = _accounts.Find(item => item.Trader == fill.Buyer);
            if (buyer == null || IsContract(fill.Listing)) return;
            Money free = Cash(buyer);
            if (buyer.Margin)
            {
                long covered = Math.Min(fill.Shares, Math.Max(0, -SharesOf(buyer, fill.Listing)));
                free = Money.Max(Money.Zero, free - ShortValue(buyer) + ValueOf(fill.Listing, covered));
            }
            if (fill.Value > free) Lend(buyer, fill.Value - free);
        }

        private void AfterFill(Fill fill)
        {
            BrokerAccount? buyer = _accounts.Find(item => item.Trader == fill.Buyer);
            BrokerAccount? seller = _accounts.Find(item => item.Trader == fill.Seller);
            if (buyer != null) Record(buyer, fill, fill.BuyOrder, true);
            if (seller != null) Record(seller, fill, fill.SellOrder, false);
        }

        private void Record(BrokerAccount account, Fill fill, long bookId, bool bought)
        {
            PlayerOrder? order = account.Orders.Find(item => item.BookId == bookId) ?? _placing;
            Money gain = IsContract(fill.Listing) ? ChangeContract(account, fill.Listing, bought ? fill.Shares : -fill.Shares, fill.Value) : bought ? ChangeLots(account, fill.Listing, fill.Shares, fill.Value) : ChangeLots(account, fill.Listing, -fill.Shares, fill.Value);
            long number = 0;
            TradeSide side = bought ? TradeSide.Buy : TradeSide.Sell;
            if (order != null)
            {
                order.Filled += fill.Shares;
                order.Value += fill.Value;
                number = order.Number;
                side = order.Side;
                if (order.IsOpening && (order.ExitStop > 0 || order.ExitTarget > 0)) AddExit(account, order, fill.Shares);
            }
            if (!IsContract(fill.Listing)) account.GainsTaken += gain;

            List<TradeRecord> history = account.History;
            TradeRecord? last = history.Count == 0 ? null : history[history.Count - 1];
            if (last == null || last.Order != number || last.Date != _today || last.Hour != _hour || last.Listing != fill.Listing)
            {
                last = new TradeRecord { Date = _today, Hour = _hour, Order = number, Listing = fill.Listing, Side = side };
                history.Add(last);
                if (history.Count > HistoryKept) history.RemoveAt(0);
            }
            last.Shares += fill.Shares;
            last.Value += fill.Value;
            last.Gain += gain;
        }

        /// <summary>Closes the oldest lots first, then opens a new one with whatever is left. Returns the profit on what closed.</summary>
        private Money ChangeLots(BrokerAccount account, int listing, long change, Money value)
        {
            Money gain = Money.Zero;
            long left = change;
            Money valueLeft = value;
            for (int i = 0; i < account.Lots.Count && left != 0;)
            {
                Lot lot = account.Lots[i];
                if (lot.Listing != listing || lot.Shares > 0 == left > 0)
                {
                    i++;
                    continue;
                }
                long closed = Math.Min(Math.Abs(lot.Shares), Math.Abs(left));
                Money cost = closed == Math.Abs(lot.Shares) ? lot.Cost : Money.FromCents(WideMath.MulDiv(lot.Cost.Cents, closed, Math.Abs(lot.Shares)));
                Money part = closed == Math.Abs(left) ? valueLeft : Money.FromCents(WideMath.MulDiv(valueLeft.Cents, closed, Math.Abs(left)));
                bool wasShort = lot.Shares < 0;
                Money profit = wasShort ? cost - part : part - cost;
                gain += profit;
                bool old = !wasShort && _today.DayNumber - lot.Opened.DayNumber > 365;
                Events.Add(new BrokerEvent(account, old ? BrokerEventKind.LongTermGain : BrokerEventKind.ShortTermGain, listing, profit));
                lot.Cost -= cost;
                valueLeft -= part;
                lot.Shares += wasShort ? closed : -closed;
                left += left > 0 ? -closed : closed;
                if (lot.Shares == 0) account.Lots.RemoveAt(i);
            }
            if (left == 0) return gain;

            // Shares bought on the same day at the same broker count as one lot.
            Lot? same = account.Lots.Find(item => item.Listing == listing && item.Opened == _today && item.Shares > 0 == left > 0);
            if (same == null)
            {
                same = new Lot { Listing = listing, Opened = _today };
                account.Lots.Add(same);
            }
            same.Shares += left;
            same.Cost += valueLeft;
            return gain;
        }

        /// <summary>
        /// For tax, whoever inherits shares or options counts as having bought them at today's price, long ago. The account's own record of
        /// gains stays the same.
        /// </summary>
        public void StepUp(BrokerAccount account)
        {
            foreach (Lot lot in account.Lots)
            {
                if (lot.Shares <= 0) continue;
                Money worth = ValueOf(lot.Listing, lot.Shares);
                account.GainsTaken += worth - lot.Cost;
                lot.Cost = worth;
                if (_today.DayNumber - lot.Opened.DayNumber <= 366) lot.Opened = _today.AddDays(-367);
            }
            foreach (OptionPosition item in account.Options)
            {
                Money worth = ValueOf(item);
                account.GainsTaken += item.Contracts > 0 ? worth - item.Cost : item.Cost + worth;
                item.Cost = item.Contracts > 0 ? worth : -worth;
                if (item.Contracts > 0 && _today.DayNumber - item.Opened.DayNumber <= 366) item.Opened = _today.AddDays(-367);
            }
        }

        // ---- Contracts -------------------------------------------------------------------------------------

        /// <summary>Counts a trade in a contract. The exchange has already changed the position. Returns the gain on what was closed.</summary>
        private Money ChangeContract(BrokerAccount account, int listing, long change, Money value)
        {
            ContractPosition? item = ContractOf(account, listing);
            if (item == null)
            {
                item = new ContractPosition { Listing = listing, Opened = _today };
                account.Contracts.Add(item);
            }
            Money signed = change > 0 ? value : -value, gain = Money.Zero;
            item.Carried += signed;
            long now = SharesOf(account, listing), before = now - change;
            if (before == 0 || before > 0 == change > 0) item.Entry += signed;
            else
            {
                // Orders to close never close more than is there.
                Money part = Money.FromCents(WideMath.MulDiv(item.Entry.Cents, Math.Abs(change), Math.Abs(before)));
                gain = -signed - part;
                item.Entry -= part;
            }
            if (now == 0)
            {
                Settle(account, item);
                account.Contracts.Remove(item);
            }
            return gain;
        }

        /// <summary>Pays out what a position gained or lost since the last time.</summary>
        private void Settle(BrokerAccount account, ContractPosition item)
        {
            Money gain = UnsettledOf(account, item);
            if (gain == Money.Zero) return;
            item.Carried += gain;
            Pay(account, gain);
            Events.Add(new BrokerEvent(account, BrokerEventKind.ContractGain, item.Listing, gain));
        }

        /// <summary>Money from or to the clearing house. What the player cannot pay becomes a broker loan.</summary>
        private void Pay(BrokerAccount account, Money gain)
        {
            AccountId cash = _exchange.Traders[account.Trader].Cash;
            account.GainsTaken += gain;
            if (gain > Money.Zero)
            {
                _ledger.Transfer(_lender, cash, gain);
                return;
            }
            if (Cash(account) < -gain) Lend(account, -gain - Cash(account));
            _ledger.Transfer(cash, _lender, -gain);
        }

        /// <summary>After every close, at the marks the game world has just set.</summary>
        public void SettleContracts()
        {
            foreach (BrokerAccount account in _accounts)
            {
                foreach (ContractPosition item in account.Contracts) Settle(account, item);
                TidyLoan(account);
            }
        }

        /// <summary>One day of interest on a currency, as parts of its value. Below zero for a cost.</summary>
        public void PayCurrencyInterest(int listing, Fix toHolders, Fix toShorts)
        {
            foreach (BrokerAccount account in _accounts)
            {
                ContractPosition? item = ContractOf(account, listing);
                if (item == null) continue;
                long shares = SharesOf(account, listing);
                Money amount = ValueOf(listing, Math.Abs(shares)) * (shares > 0 ? toHolders : toShorts);
                if (amount == Money.Zero) continue;
                item.Interest += amount;
                Pay(account, amount);
                TidyLoan(account);
                Events.Add(new BrokerEvent(account, BrokerEventKind.CurrencyInterest, listing, amount));
            }
        }

        /// <summary>A future's last day: everything is settled at its last mark and all positions are gone.</summary>
        public void EndContract(int listing)
        {
            foreach (BrokerAccount account in _accounts)
            {
                DropOrders(account, listing);
                ContractPosition? item = ContractOf(account, listing);
                if (item == null) continue;
                long shares = SharesOf(account, listing);
                Money value = ValueOf(listing, shares), gain = value - item.Entry;
                Settle(account, item);
                account.Contracts.Remove(item);
                account.History.Add(new TradeRecord { Date = _today, Hour = _hour, Listing = listing, Side = shares > 0 ? TradeSide.Sell : TradeSide.Cover, Shares = Math.Abs(shares), Value = shares > 0 ? value : -value, Gain = gain });
                if (account.History.Count > HistoryKept) account.History.RemoveAt(0);
                Events.Add(new BrokerEvent(account, BrokerEventKind.ContractEnded, listing, gain));
                TidyLoan(account);
            }
            _exchange.EndContract(listing);
        }

        private void FinishOrders(BrokerAccount account)
        {
            for (int i = 0; i < account.Orders.Count;)
            {
                PlayerOrder order = account.Orders[i];
                if (order.Remaining > 0)
                {
                    // The exchange withdraws an order that meets the player's own order on the other side.
                    if (order.BookId == 0 || _exchange.Remaining(order.Listing, order.BookId) > 0)
                    {
                        i++;
                        continue;
                    }
                    account.Orders.RemoveAt(i);
                    Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, order.Listing, order.Value, order));
                    continue;
                }
                Events.Add(new BrokerEvent(account, BrokerEventKind.OrderFilled, order.Listing, order.Value, order));
                account.Orders.RemoveAt(i);
            }
            TrimExits(account);
        }

        // ---- Loans -----------------------------------------------------------------------------------------

        private void Lend(BrokerAccount account, Money amount)
        {
            if (amount <= Money.Zero) return;
            _ledger.Transfer(_lender, _exchange.Traders[account.Trader].Cash, amount);
            account.Loan += amount;
        }

        /// <summary>Cash from selling short stays as security. Any other cash pays the loan down by itself.</summary>
        private void TidyLoan(BrokerAccount account)
        {
            if (account.Loan <= Money.Zero && !account.Margin) return;
            Money free = Cash(account) - ShortValue(account);
            if (free < Money.Zero)
            {
                Lend(account, -free);
                return;
            }
            Money pay = Money.Min(free, account.Loan);
            if (pay > Money.Zero && _ledger.Transfer(_exchange.Traders[account.Trader].Cash, _lender, pay) == TransferOutcome.Done) account.Loan -= pay;
        }

        /// <summary>Called after money moves in or out by hand.</summary>
        public void CashMoved(BrokerAccount account)
        {
            TidyLoan(account);
            if (account.State != MarginState.Selling) CheckMargin(account);
        }

        /// <summary>One day of interest on loans and fees on borrowed shares, added to what is owed.</summary>
        public void ChargeInterest(Fix baseRate)
        {
            foreach (BrokerAccount account in _accounts)
            {
                Money cost = account.Loan * (LoanRate(account, baseRate) * Fix.Ratio(1, 365));
                for (int i = 0; i < _exchange.Listings.Count; i++)
                {
                    long shares = SharesOf(account, i);
                    if (shares < 0 && !IsContract(i)) cost += ValueOf(i, -shares) * (BorrowFee(i) * Fix.Ratio(1, 365));
                }
                if (cost <= Money.Zero) continue;
                account.Loan += cost;
                account.CostsPaid += cost;
                TidyLoan(account);
            }
        }

        // ---- Each hour -------------------------------------------------------------------------------------

        /// <summary>
        /// After each stretch of trading. Between the bells it also wakes stop orders, checks every loan and closes positions
        /// if it must. A few odd trades at night do none of that, as with real brokers. Stop orders for things that trade day
        /// and night wake at any hour.
        /// </summary>
        public void StepHour(bool main)
        {
            foreach (BrokerAccount account in _accounts)
            {
                FinishOrders(account);
                TidyLoan(account);
                if (account.State != MarginState.Selling && account.Orders.Count > 0) WakeStops(account, main);
                if (!main) continue;
                if (account.OptionOrders.Count > 0 && account.State != MarginState.Selling) StepOptionOrders(account);
                if (account.State != MarginState.Selling) CheckMargin(account);
                if (account.State == MarginState.Selling) CloseSome(account);
            }
        }

        private void WakeStops(BrokerAccount account, bool main)
        {
            foreach (PlayerOrder order in account.Orders.ToArray())
            {
                if (!order.IsAsleep || !account.Orders.Contains(order) || _exchange.Listings[order.Listing].IsHalted) continue;
                if (!main && !_exchange.Listings[order.Listing].NeverCloses) continue;
                long last = _exchange.Listings[order.Listing].Last;
                if (order.Type == TradeType.Exit)
                {
                    bool lost = order.ExitStop > 0 && (order.IsBuying ? last >= order.ExitStop : last <= order.ExitStop);
                    bool won = order.ExitTarget > 0 && (order.IsBuying ? last <= order.ExitTarget : last >= order.ExitTarget);
                    if (!lost && !won) continue;
                    order.Limit = lost ? 0 : order.ExitTarget;
                    Send(account, order);
                    continue;
                }
                if (order.IsBuying ? last < order.Stop : last > order.Stop) continue;
                Send(account, order);
            }
        }

        private void CheckMargin(BrokerAccount account)
        {
            Positions(account, out _, out Money shorted);
            Money hopeless = ClosesBelow(account);
            if (account.Loan <= Money.Zero && shorted <= Money.Zero && account.Contracts.Count == 0 && !account.Options.Exists(item => item.Contracts < 0))
            {
                if (account.State == MarginState.Called) Events.Add(new BrokerEvent(account, BrokerEventKind.CallMet, -1, Money.Zero));
                account.State = MarginState.Fine;
                return;
            }
            Money equity = Backing(account), keep = MustBack(account);
            if (equity < hopeless || (account.State == MarginState.Called && equity < keep && LastChance(account)))
            {
                StartSelling(account);
                return;
            }
            if (equity < keep)
            {
                if (account.State == MarginState.Called) return;
                account.State = MarginState.Called;
                account.Deadline = _today.AddDays(1).NextWorkday();
                Events.Add(new BrokerEvent(account, BrokerEventKind.Called, -1, keep - equity));
                return;
            }
            if (account.State == MarginState.Called) Events.Add(new BrokerEvent(account, BrokerEventKind.CallMet, -1, Money.Zero));
            if (equity >= keep * WarnAt) account.State = MarginState.Fine;
            else
            {
                if (account.State == MarginState.Fine) Events.Add(new BrokerEvent(account, BrokerEventKind.Warned, -1, equity - keep));
                account.State = MarginState.Warned;
            }
        }

        private bool LastChance(BrokerAccount account) =>
            _today > account.Deadline || (_today == account.Deadline && _hour >= GameClock.MarketCloseHour - 1);

        private void StartSelling(BrokerAccount account)
        {
            foreach (PlayerOrder order in account.Orders.ToArray()) Cancel(account, order.Number);
            account.OptionOrders.Clear();
            account.State = MarginState.Selling;
            Events.Add(new BrokerEvent(account, BrokerEventKind.SellingStarted, -1, Money.Zero));
        }

        /// <summary>For a bankruptcy: closes everything, however safe the loan is. Returns false if there is nothing to close.</summary>
        public bool CloseEverything(BrokerAccount account)
        {
            foreach (PlayerOrder order in account.Orders.ToArray()) Cancel(account, order.Number);
            account.OptionOrders.Clear();
            EmptyWallet(account);
            TidyLoan(account);
            if (IsEmpty(account)) return false;
            account.ClosesAll = true;
            if (account.State != MarginState.Selling) StartSelling(account);
            return true;
        }

        public bool IsEmpty(BrokerAccount account)
        {
            Positions(account, out Money held, out Money shorted);
            return held + shorted <= Money.Zero && account.Contracts.Count == 0 && account.Options.Count == 0 && account.Loan <= Money.Zero;
        }

        /// <summary>Closes the largest positions first, no faster than the market can take them, until the loan is safe again.</summary>
        private void CloseSome(BrokerAccount account)
        {
            for (int i = 0; i < account.Orders.Count;)
            {
                if (account.Orders[i].BookId != 0) _exchange.Cancel(account.Orders[i].Listing, account.Orders[i].BookId);
                account.Orders.RemoveAt(i);
            }
            if (account.Options.Count > 0)
            {
                CloseOptions(account, account.ClosesAll);

                // Shares stay as long as sold calls lean on them. That ends with the next bell at the latest.
                if (account.Options.Exists(item => item.Contracts < 0) && (account.ClosesAll || Backing(account) < MustBack(account) * WarnAt)) return;
            }
            var done = new bool[_exchange.Listings.Count];
            for (int round = 0; round < done.Length; round++)
            {
                Positions(account, out Money held, out Money shorted);
                Money equity = Backing(account), wanted = MustBack(account) * WarnAt;
                bool nothingLeft = held + shorted <= Money.Zero && account.Contracts.Count == 0 && account.Options.Count == 0;
                if (nothingLeft || (!account.ClosesAll && equity >= wanted && equity > Money.Zero))
                {
                    StopSelling(account, nothingLeft);
                    return;
                }
                int biggest = Biggest(account, done);
                if (biggest < 0) return;
                done[biggest] = true;
                if (_exchange.Listings[biggest].IsHalted) continue;
                long shares = AtBroker(account, biggest);
                Listing book = _exchange.Listings[biggest];
                bool buying = shares < 0;

                // Closing this much frees what is missing, with a little extra because the price will move against it.
                Fix freed = !account.Margin && !IsContract(biggest) ? Fix.One : ToKeepFor(biggest, buying) * WarnAt;
                long needed = WideMath.MulDiv((wanted - equity).Cents, Fix.Scale, freed.Raw);
                long most = Math.Max(1, book.NormalVolume / 4);
                if (!account.ClosesAll) most = Math.Min(most, needed / Math.Max(1, ValueOf(biggest, 1).Cents) * 11 / 10 + 1);
                var order = new PlayerOrder
                {
                    Number = ++account.LastOrder,
                    Listing = biggest,
                    Side = buying ? TradeSide.Cover : TradeSide.Sell,
                    Type = TradeType.Market,
                    Shares = Math.Min(Math.Abs(shares), most),
                    Limit = Reach(biggest, book.Last, buying, ForcedReach),
                    Placed = _today,
                };
                account.Orders.Add(order);
                Send(account, order);
            }
        }

        /// <summary>The largest position not yet dealt with this hour, or -1. Contracts go first, because they can lose the most.</summary>
        private int Biggest(BrokerAccount account, bool[] done)
        {
            var values = new List<KeyValuePair<long, int>>();
            bool contracts = account.Contracts.Exists(item => !done[item.Listing]);
            for (int i = 0; i < _exchange.Listings.Count; i++)
            {
                long shares = AtBroker(account, i);
                if (shares != 0 && !done[i] && IsContract(i) == contracts) values.Add(new KeyValuePair<long, int>(ValueOf(i, Math.Abs(shares)).Cents, i));
            }
            if (values.Count == 0) return -1;
            values.Sort((a, b) => a.Key != b.Key ? b.Key.CompareTo(a.Key) : a.Value.CompareTo(b.Value));
            return values[0].Value;
        }

        private void StopSelling(BrokerAccount account, bool nothingLeft)
        {
            TidyLoan(account);
            account.State = MarginState.Fine;
            account.ClosesAll = false;
            Events.Add(new BrokerEvent(account, BrokerEventKind.SellingDone, -1, Equity(account)));
            if (!nothingLeft || account.Loan <= Money.Zero) return;

            // The rest becomes an ordinary debt, which the player pays off over time.
            Events.Add(new BrokerEvent(account, BrokerEventKind.Shortfall, -1, account.Loan));
            account.Loan = Money.Zero;
        }

        /// <summary>At the closing bell: orders for today only are over. For things that trade day and night that is at midnight.</summary>
        public void EndDay(bool aroundTheClock = false)
        {
            foreach (BrokerAccount account in _accounts)
            {
                FinishOrders(account);
                for (int i = 0; i < account.Orders.Count;)
                {
                    PlayerOrder order = account.Orders[i];
                    if (order.Lasting || _exchange.Listings[order.Listing].NeverCloses != aroundTheClock)
                    {
                        i++;
                        continue;
                    }
                    if (order.BookId != 0) _exchange.Cancel(order.Listing, order.BookId);
                    account.Orders.RemoveAt(i);
                    if (account.State != MarginState.Selling) Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, order.Listing, order.Value, order));
                }
                TidyLoan(account);
            }
        }

        /// <summary>Early every morning: withdraws the newest orders until the account can pay for what is left.</summary>
        public void StartDay()
        {
            foreach (BrokerAccount account in _accounts) DropUnpaidOrders(account);
        }

        private void DropUnpaidOrders(BrokerAccount account)
        {
            for (int i = account.Orders.Count - 1; i >= 0 && Overcommitted(account); i--)
            {
                PlayerOrder order = account.Orders[i];
                if (!order.IsOpening) continue;
                Cancel(account, order.Number);
                Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, order.Listing, order.Value, order));
            }
        }

        private bool Overcommitted(BrokerAccount account)
        {
            Money ordered = Ordered(account, false);
            if (ordered <= Money.Zero) return false;
            return ordered > (account.Margin ? RoomToOpen(account) : RoomForShares(account));
        }

        // ---- What companies do -----------------------------------------------------------------------------

        public void RecordDividend(int trader, int listing, Money amount)
        {
            BrokerAccount? account = _accounts.Find(item => item.Trader == trader);
            if (account == null) return;
            if (amount < Money.Zero && Cash(account) < -amount) Lend(account, -amount - Cash(account));
            account.DividendsPaid += amount;
            Events.Add(new BrokerEvent(account, BrokerEventKind.Dividend, listing, amount));
        }

        /// <summary>A bond was paid back, or part of a position was too small for a merger. It counts as a sale.</summary>
        /// <param name="held">Below zero if the trader was short and pays instead.</param>
        public void RecordClosing(int trader, int listing, long held, Money amount, bool repaid)
        {
            BrokerAccount? account = _accounts.Find(item => item.Trader == trader);
            if (account == null) return;
            if (repaid || !_exchange.Listings[listing].NeverCloses) DropOrders(account, listing);
            if (held < 0 && Cash(account) < amount) Lend(account, amount - Cash(account));
            Money gain = ChangeLots(account, listing, -held, amount);
            account.GainsTaken += gain;
            account.History.Add(new TradeRecord { Date = _today, Hour = _hour, Listing = listing, Side = held > 0 ? TradeSide.Sell : TradeSide.Cover, Shares = Math.Abs(held), Value = amount, Gain = gain });
            if (account.History.Count > HistoryKept) account.History.RemoveAt(0);
            if (repaid) account.Wallet.RemoveAll(item => item.Listing == listing);
            if (repaid) Events.Add(new BrokerEvent(account, BrokerEventKind.Repaid, listing, held < 0 ? -amount : amount));
        }

        /// <summary>Keeps cash back for a bid, or lets it go again with an amount below zero.</summary>
        public void SetAside(BrokerAccount account, Money change) => account.SetAside = Money.Max(Money.Zero, account.SetAside + change);

        /// <summary>Shares that did not come from a trade on the exchange. The money moves separately.</summary>
        public void Receive(BrokerAccount account, int listing, long shares, Money cost, GameDate since)
        {
            if (since == _today)
            {
                ChangeLots(account, listing, shares, cost);
                account.History.Add(new TradeRecord { Date = _today, Hour = _hour, Listing = listing, Side = TradeSide.Buy, Shares = shares, Value = cost });
                if (account.History.Count > HistoryKept) account.History.RemoveAt(0);
            }
            else account.Lots.Add(new Lot { Listing = listing, Shares = shares, Cost = cost, Opened = since });
        }

        /// <summary>Several units became one. Call after the leftovers were closed.</summary>
        public void RecordMerge(int listing, int parts)
        {
            foreach (BrokerAccount account in _accounts)
            {
                WalletOf(account, listing)?.Join(parts);
                Tidy(account);
                if (_exchange.Listings[listing].NeverCloses) KeepOrders(account, listing, order => order.Join(parts));
                else DropOrders(account, listing);

                // Lots share out the new units in order, so that none are lost to rounding. A lot left empty gives its cost to the next.
                long before = 0, given = 0;
                Money cost = Money.Zero;
                for (int i = 0; i < account.Lots.Count;)
                {
                    Lot lot = account.Lots[i];
                    if (lot.Listing != listing)
                    {
                        i++;
                        continue;
                    }
                    before += lot.Shares;
                    cost += lot.Cost;
                    long now = before / parts - given;
                    given += now;
                    if (now == 0)
                    {
                        account.Lots.RemoveAt(i);
                        continue;
                    }
                    lot.Shares = now;
                    lot.Cost = cost;
                    cost = Money.Zero;
                    i++;
                }
                foreach (TradeRecord trade in account.History)
                {
                    if (trade.Listing == listing) trade.Shares = Math.Max(1, trade.Shares / parts);
                }
            }
        }

        /// <summary>Ends everyone's orders for one listing, because what it stood for is gone.</summary>
        public void DropOrders(int listing)
        {
            foreach (BrokerAccount account in _accounts) DropOrders(account, listing);
        }

        private void DropOrders(BrokerAccount account, int listing, bool keepAsleep = false)
        {
            for (int i = account.Orders.Count - 1; i >= 0; i--)
            {
                PlayerOrder order = account.Orders[i];
                if (order.Listing != listing || (keepAsleep && order.IsAsleep)) continue;
                account.Orders.RemoveAt(i);
                Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, listing, order.Value, order));
            }
        }

        /// <summary>
        /// Units of a coin are split and joined only to keep their price handy, which must not end anyone's order. The exchange
        /// has already withdrawn them all, and those with a price of their own line up again.
        /// </summary>
        private void KeepOrders(BrokerAccount account, int listing, Func<PlayerOrder, bool> change)
        {
            foreach (PlayerOrder order in account.Orders.ToArray())
            {
                if (order.Listing != listing) continue;
                bool waits = !order.IsAsleep;
                if (change(order) && (!waits || (order.BookId = _exchange.Place(listing, account.Trader, order.IsBuying, order.Limit, order.Remaining, order.Lasting)) != 0)) continue;
                account.Orders.Remove(order);
                Events.Add(new BrokerEvent(account, BrokerEventKind.OrderDropped, listing, order.Value, order));
            }
        }

        public void RecordSplit(int listing, int parts)
        {
            foreach (BrokerAccount account in _accounts)
            {
                WalletOf(account, listing)?.Split(parts);
                foreach (Lot lot in account.Lots)
                {
                    if (lot.Listing == listing) lot.Shares *= parts;
                }
                foreach (TradeRecord trade in account.History)
                {
                    if (trade.Listing == listing) trade.Shares *= parts;
                }
                if (_exchange.Listings[listing].NeverCloses)
                {
                    KeepOrders(account, listing, order =>
                    {
                        order.Split(parts, true);
                        return true;
                    });
                    continue;
                }
                foreach (PlayerOrder order in account.Orders)
                {
                    if (order.Listing == listing && order.IsAsleep) order.Split(parts, false);
                }
                DropOrders(account, listing, true);
                SplitOptions(account, listing, parts);
            }
        }

        public void Sync(StateSync s)
        {
            _today = s.Value("today", _today);
            _hour = s.Value("hour", _hour);
            s.List("accounts", _accounts, (x, account) =>
            {
                account ??= new BrokerAccount();
                account.Sync(x);
                return account;
            });
            _exchange.OptionMaker = _maker = s.Value("option_maker", _maker);
            _exchange.ReportFrom = _accounts.Count == 0 ? int.MaxValue : _accounts[0].Trader;
        }
    }
}
