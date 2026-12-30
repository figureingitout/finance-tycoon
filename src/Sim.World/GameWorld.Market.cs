using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>The stock market's place in the world: its daily timetable, and what a player's orders do.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>The last hour of trading, when professionals bring their shares in line with the options they answer for.</summary>
        private const int HedgeHour = GameClock.MarketCloseHour - 1;
        private const int BillsHour = GameClock.MarketOpenHour + 1;
        private const int InterestHour = GameClock.MarketCloseHour + 1;

        /// <summary>A share dearer than $1,500 is split, so that ordinary people can buy one. Companies that began above this never do that.</summary>
        private const long SplitFrom = 15_000_000;
        private const long PriceAfterSplit = 2_000_000;
        private const int MovesExplained = 2, NewShareDays = 5;
        private static readonly Fix BigMove = Fix.Ratio(5, 100), BigDay = Fix.Ratio(25, 1000);
        private static readonly Fix ResultsMatter = Fix.Ratio(1, 2);
        private const long MergeSharesBelow = 10_000;

        /// <summary>Small companies may stay penny stocks until a share costs less than two cents.</summary>
        private const long MergePennyBelow = 200, PennyCompany = 300_000_000;

        /// <summary>Below this a share that never splits stays as it is, so that no price can outgrow the exchange.</summary>
        private const long NeverSplitBelow = 50_000_000_000;

        private CompanyEngine? _companies;
        private Exchange? _exchange;
        private Broker? _broker;
        private TraderCrowd? _crowd;
        private MarketIndex _index = new MarketIndex();
        private readonly List<CompanyNews> _companyNews = new List<CompanyNews>();

        /// <summary>False in worlds made without listed companies.</summary>
        public bool HasMarket => _exchange != null;
        public CompanyEngine Companies => _companies ?? throw NoMarket();
        public Exchange Exchange => _exchange ?? throw NoMarket();
        public Broker Broker => _broker ?? throw NoMarket();
        public MarketIndex Index => _index;

        // Everybody wants to bet against a company that may fail, so its shares are dear to borrow: ratings CCC, CC and C.
        private static readonly Fix[] WeakFees = { Fix.Ratio(65, 100), Fix.Ratio(170, 100), Fix.Ratio(300, 100) };

        /// <summary>A year of them, for fees that are worked out for each day.</summary>
        private static readonly Fix Workdays = Fix.FromInt(250);

        /// <summary>Weak companies, and shares in a craze: lenders ask about what everybody expects them to lose.</summary>
        private Fix FeeForWeakness(int listing)
        {
            Company? company = _companies!.At(listing);
            if (company == null && _coins?.At(listing) is Coin coin) return coin.IsSmall ? SmallCoinFee : Fix.Zero;
            if (company == null) return Fix.Zero;
            Fix weak = company.Rating < CreditRating.CCC ? Fix.Zero : WeakFees[Math.Min((int)(company.Rating - CreditRating.CCC), WeakFees.Length - 1)];
            return weak + CompanyEngine.CrazeFalls(company) * Workdays;
        }

        private static InvalidOperationException NoMarket() => new InvalidOperationException("This world has no stock market.");

        private void OpenMarket(CompaniesSettings settings)
        {
            Func<string, ActorId> register = name => _actors.Add(name, Role.Ai);
            _companies = new CompanyEngine(settings, Rng.ForStream(Seed, "companies"), Rng.ForStream(Seed, "stories"), _ledger, _macro, OutsideAccount, GovernmentCash,
                () => _taxes.Rules.Corporate, register, Today) { CanBeBought = CanBeBought, BuyerFor = BuyerFor };
            _exchange = new Exchange(_ledger);
            _exchange.AskOthers = AskOthers;
            _crowd = new TraderCrowd(_exchange, _companies, _ledger, OutsideAccount, Rng.ForStream(Seed, "traders"), register);
            ActorId lender = register("Brokerage firm");
            _broker = WithOptions(new Broker(_ledger, _exchange, _ledger.Open(lender, AccountKind.Outside)) { ExtraBorrowFee = FeeForWeakness });
            _index = new MarketIndex();
            PriceHistory.Fill(_exchange, _companies, _index, Rng.ForStream(Seed, "history"), Today);
            _assets = null;
            OpenDeals();
            _contracts = null;
            if (Settings.Assets != null) OpenAssets(Settings.Assets);
            if (HasAssets && HasGoods && Settings.Contracts != null) OpenContracts(Settings.Contracts);
            SetMarketTime();
            _coins = null;
            if (Settings.Coins != null) OpenCoins(Settings.Coins);
            if (_life.IsPerson(Player) && PlayerPerson.HasBrokerage) _broker.Open(Player, PlayerPerson.Brokerage);
            HoldAuction(null, MarketHours.NewsPace, Minute);
            RequoteCoins();
        }

        private void SyncMarket(StateSync s)
        {
            bool open = s.Value("open", HasMarket);
            if (!open)
            {
                // A game saved before there was a stock market. It opens now, at today's size of the economy.
                if (s.Loading && Settings.Companies != null) OpenMarket(Settings.Companies);
                return;
            }
            if (!HasMarket) throw new ArgumentException("This save has a stock market, but these settings have no companies.");
            s.Group("companies", Companies.Sync);
            s.Group("exchange", Exchange.Sync);
            s.Group("broker", Broker.Sync);
            s.Group("traders", _crowd!.Sync);
            s.Group("index", _index.Sync);
            s.Group("assets", SyncAssets);
            s.Group("deals", SyncDeals);
            s.Group("contracts", SyncContracts);
            s.Group("coins", SyncCoins);
            s.Group("hours", SyncHours);
            if (!s.Loading) return;
            ListMissing();
            if (_coinsReact) SetMarketTime();
            RequoteCoins();
        }

        /// <summary>Companies that came with a later version of the game join a game saved before them.</summary>
        private void ListMissing()
        {
            List<Company> missing = Companies.OpenMissing(Today);
            if (missing.Count > 0) _crowd!.DropOldBuybacks();
            foreach (Company company in missing)
            {
                _crowd!.List(company, company.Shares);
                PriceHistory.Fill(Exchange, company, Rng.ForStream(Seed, "history of " + company.Settings.Id), Today);
            }
        }

        private void SetMarketTime()
        {
            Exchange.SetTime(Today, Hour);
            Exchange.SetPace(MarketHours.At(Today.IsWeekend, Hour, 0).Pace);
            Broker.SetTime(Today, Hour);
        }

        // ---- The daily timetable ---------------------------------------------------------------------------

        /// <summary>What people who read charts saw in something when a day of trading was over. Nothing on a day without a trade.</summary>
        public ChartSetup SetupOn(int listing, GameDate day)
        {
            IReadOnlyList<Candle> days = Exchange.Listings[listing].Candles.Daily;
            int at = days.Count - 1;
            while (at > 0 && days[at].Date > day) at--;
            return at < 0 || days[at].Date != day ? default : ChartSetup.Find(days, at);
        }

        private void StepMarket()
        {
            if (_exchange == null) return;
            SetMarketTime();
            Exchange.StartHour();
            bool weekday = !Today.IsWeekend;
            if (Hour == 0)
            {
                Broker.EndDay(true);
                Exchange.StartDay();
                if (Today.Day == 1) _crowd!.StepMonth();
            }
            else if (Hour == CompanyEngine.ResultsHour)
            {
                Companies.StepDay(Today, _companyNews);
                if (weekday) StepCourt();
                if (weekday) CompanyMorning();
                AssetMorning(weekday);
                ContractMorning();
                if (weekday) StepBuyouts();
                StepLaunches();
                StepOffers();
                StepControl();
                CountHiring();
                AnnounceCompanies();
                Broker.StartDay();
                _usualMoves.Clear();
                _allReact = true;
            }
            else if (Hour == InterestHour)
            {
                foreach (BrokerAccount account in Broker.Accounts) SetSpread(account);
                Broker.ChargeInterest(_macro.BaseRate);
                BringMoneyBack();
                PayCurrencyInterest();
                Companies.CalmDown();
                if (weekday) Companies.StepEvening(Today, _companyNews);
                AnnounceCompanies();
            }
            else if (weekday && Hour == HedgeHour) Broker.HedgeOptions();
            else if (weekday && Hour == BillsHour) SellForBills();
            else if (weekday && Hour == GameClock.MarketCloseHour)
            {
                Exchange.Close(TraderCrowd.MakerCount);
                _index.Refresh(Exchange.Listings);
                ExplainMoves();
                foreach (Company company in Companies.Companies)
                {
                    ChartSetup setup = SetupOn(company.Listing, Today);
                    Companies.Follow(company, (int)setup.Kind, setup.Side);
                }
                Broker.EndDay();
                CloseOptions();
                CloseContracts();
                CloseAssets();
                EndShares();
                CloseLaunches();
                CloseOffers();
                AnnounceCompanies();
                _index.Rebase(Exchange.Listings, IsShare);
                _usualMoves.Clear();
                foreach (Company company in Companies.Companies)
                {
                    if (company.State <= CompanyState.Failing && !Exchange.Listings[company.Listing].IsHalted) _crowd!.QuoteLate(company);
                }
            }
            if (Hour == CoinNewsHour) CoinDay();
            ReactToNews();
            RequoteCoins();
            HandleBrokerEvents();
        }

        /// <summary>After the close: a big day for the whole market, and the two shares that moved furthest without any news of their own.</summary>
        private void ExplainMoves()
        {
            Fix whole = Fix.Ratio(_index.Value - _index.AtClose, _index.AtClose);
            if (whole >= BigDay || whole <= -BigDay)
            {
                string size = Math.Abs(whole.ToDecimal()).ToString("0.0%", CultureInfo.InvariantCulture).Replace(" ", "");
                _companyNews.Add(new CompanyNews(-1, CompanyNewsKind.Moved, whole, (whole > Fix.Zero ? "Shares rise " : "Shares fall ") + size + " in one day " + (MarketNewsToday() is string about ? "after the news about " + about : whole > Fix.Zero ? "as investors feel braver" : "as investors get nervous")));
            }
            for (int pick = 0, last = -1; pick < MovesExplained; pick++)
            {
                Company? furthest = null;
                Fix most = Fix.Zero;
                foreach (Company company in Companies.Companies)
                {
                    if (company.State != CompanyState.Listed || company.LastNews == Today || company.Listing == last) continue;
                    Fix move = MoveToday(company.Listing), distance = Fix.Max(move, -move);
                    if (distance < BigMove || distance <= most) continue;
                    most = distance;
                    furthest = company;
                }
                if (furthest == null) break;
                last = furthest.Listing;
                Fix moved = MoveToday(last);
                _companyNews.Add(new CompanyNews(last, CompanyNewsKind.Moved, moved, Companies.WhyMoved(furthest, moved, Exchange.Listings[last].Candles.Daily.Count <= NewShareDays)));
            }
            Companies.RememberClose();
        }

        private Fix MoveToday(int listing) => Fix.Ratio(Exchange.Listings[listing].Last - Exchange.Listings[listing].PreviousClose, Exchange.Listings[listing].PreviousClose);

        /// <summary>Dividends and splits happen before trading starts.</summary>
        private void CompanyMorning()
        {
            foreach (Company company in Companies.Companies)
            {
                int i = company.Listing;
                if (company.State != CompanyState.Listed) continue;
                if (Today >= company.NextDividend)
                {
                    Money paid = company.Dividend > 0
                        ? Exchange.PayDividend(i, company.Account, company.Dividend, (trader, amount) => Broker.RecordDividend(trader, i, amount)) : Money.Zero;
                    _assets?.RecordDividend(i, company.Dividend);
                    Companies.RecordDividend(company, paid, Today);
                }
                // In court it is already settled what one share will be worth, so their number must not change.
                if (company.InCourt) continue;
                long price = Exchange.Listings[i].Last;
                if (price < MergeSharesBelow && (price < MergePennyBelow || Markets.Exchange.Cost(price, Exchange.Listings[i].Shares) >= Money.FromUnits(PennyCompany) * _macro.Size)) MergeShares(company);
                if (price < SplitFrom || (company.Settings.Price >= SplitFrom && price < NeverSplitBelow)) continue;
                int parts = (int)Math.Min(20, price / PriceAfterSplit);
                Exchange.Split(i, parts);
                Broker.RecordSplit(i, parts);
                Companies.RecordSplit(company, parts);
                _index.Split(i, parts);
                SplitStakes(i, parts, false);
                _assets?.RecordCompanySplit(i, parts);
                _companyNews.Add(new CompanyNews(i, CompanyNewsKind.Split, Fix.FromInt(parts)));
                if (PlayerBroker != null && Broker.SharesOf(PlayerBroker, i) != 0)
                    Tell(Player, NoticeKind.Info, "Each of your " + NameOf(i) + " shares became " + parts + " shares, each worth that much less. Your total is the same.", NoticeTopic.Orders, Money.Zero, i);
            }
        }

        /// <summary>Ten shares become one, as the exchange asks of companies whose shares have become too cheap.</summary>
        private void MergeShares(Company company)
        {
            int listing = company.Listing;
            bool holds = PlayerBroker != null && Broker.SharesOf(PlayerBroker, listing) != 0;
            Broker.PayOutOptions(listing, null);
            Exchange.Merge(listing, MergeParts, OutsideAccount, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, false));
            Broker.RecordMerge(listing, MergeParts);
            Companies.RecordMerge(company, MergeParts, Exchange.Listings[listing].Shares);
            _index.Merge(listing, MergeParts);
            SplitStakes(listing, MergeParts, true);
            _assets?.RecordCompanyMerge(listing, MergeParts);
            _companyNews.Add(new CompanyNews(listing, CompanyNewsKind.Merged, Fix.FromInt(MergeParts)));
            if (holds) Tell(Player, NoticeKind.Info, "Every " + MergeParts + " of your " + NameOf(listing) + " shares became 1 share worth " + MergeParts + " times as much. Any left over were paid out.", NoticeTopic.Orders, Money.Zero, listing);
        }

        /// <summary>False once a company's shares have ended.</summary>
        public bool IsListed(int listing) => Companies.At(listing) is Company company ? company.State <= CompanyState.Failing : _coins?.At(listing)?.State != CoinState.Dead;

        private bool IsShare(int listing) => Companies.At(listing) != null;

        private void AnnounceCompanies()
        {
            foreach (CompanyNews item in _companyNews)
            {
                if (item.Listing >= 0 && item.Kind != CompanyNewsKind.Moved && Companies.At(item.Listing) is Company named)
                {
                    named.LastNews = Today;
                    if (item.Kind != CompanyNewsKind.JoinedFund && item.Kind != CompanyNewsKind.LeftFund && item.Kind != CompanyNewsKind.Halted)
                    {
                        _reactTo.Add(item.Listing);
                        if (item.Kind != CompanyNewsKind.Split && item.Kind != CompanyNewsKind.Merged) Companies.Excite(named, item.Kind == CompanyNewsKind.Results ? item.Size * ResultsMatter : item.Size);
                    }
                }
                string about = item.Text ?? NameOf(item.Listing);
                if (item.Kind == CompanyNewsKind.BeingBought) about = (Companies.At(item.Listing)!.Buyer is int buyer && buyer >= 0 ? NameOf(buyer) : "A group of investors") + " is buying " + about;
                if (item.Kind == CompanyNewsKind.JoinedFund || item.Kind == CompanyNewsKind.LeftFund)
                    about += (item.Kind == CompanyNewsKind.JoinedFund ? " joins the " : " leaves the ") + NameOf((int)(item.Size.Raw / Fix.Scale));
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.CompanyNews, default, -1, about, default, item));
            }
            _companyNews.Clear();
        }

        /// <summary>The name of anything by its place on the exchange.</summary>
        public string NameOf(int listing) => Companies.At(listing)?.Settings.Name ?? _coins?.At(listing)?.Settings.Name ?? (_contracts?.At(listing) is Contract contract ? _contracts.NameOf(contract) : _assets!.NameOf(listing)!);

        /// <summary>The place on the exchange of anything that can be ordered, or -1.</summary>
        public int FindListing(string id)
        {
            int listing = Companies.Find(id)?.Listing ?? -1;
            if (listing < 0 && _assets != null) listing = _assets.Find(id);
            if (listing < 0 && _coins?.Find(id) is Coin coin) return coin.State == CoinState.Dead ? -1 : coin.Listing;
            return listing < 0 && _contracts != null ? _contracts.Find(id) : listing;
        }

        /// <summary>The ID that orders use for anything on the exchange.</summary>
        public string IdOf(int listing) => Companies.At(listing)?.Settings.Id ?? _coins?.At(listing)?.Settings.Id ?? _contracts?.At(listing)?.Id ?? _assets!.IdOf(listing)!;

        /// <summary>Turns what the broker did into tax records, debts and messages.</summary>
        private void HandleBrokerEvents()
        {
            if (_broker == null) return;
            Money stolen = Money.Zero;
            foreach (BrokerEvent item in Broker.Events)
            {
                ActorId actor = item.Account.Actor;
                if (FirmBehind(actor) is Firm firm && CountForFirm(firm, item)) continue;
                if (!_taxes.Has(actor)) continue;
                TaxYear year = _taxes.FileOf(actor).Year;
                switch (item.Kind)
                {
                    case BrokerEventKind.ShortTermGain:
                        year.ShortGains += item.Amount;
                        break;
                    case BrokerEventKind.LongTermGain:
                        year.LongGains += item.Amount;
                        break;
                    case BrokerEventKind.ContractGain:
                        AddContractGain(year, item.Amount);
                        break;
                    case BrokerEventKind.CurrencyInterest:
                        year.ShortGains += item.Amount;
                        break;
                    case BrokerEventKind.ContractEnded:
                        Tell(actor, item.Amount < Money.Zero ? NoticeKind.Payment : NoticeKind.Income, NameOf(item.Listing) + " reached its last day. " + (item.Amount < Money.Zero ? "You lost " + -item.Amount : "You made " + item.Amount)
                            + " on it in all.", NoticeTopic.Orders, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.Dividend:
                        // Dividends owed on borrowed shares count as a trading loss.
                        if (item.Amount < Money.Zero)
                        {
                            year.ShortGains += item.Amount;
                            Tell(actor, NoticeKind.Payment, "You paid " + -item.Amount + " because " + NameOf(item.Listing) + (PaysInterest(item.Listing) ? " paid interest while" : " paid a dividend while") + " you were short.", NoticeTopic.Dividends, item.Amount, item.Listing);
                            break;
                        }
                        if (PaysInterest(item.Listing))
                        {
                            year.Interest += item.Amount;
                            Tell(actor, NoticeKind.Income, NameOf(item.Listing) + " paid you interest of " + item.Amount + ".", NoticeTopic.Interest, item.Amount, item.Listing);
                            break;
                        }
                        year.Dividends += item.Amount;
                        Tell(actor, NoticeKind.Income, NameOf(item.Listing) + " paid you a dividend of " + item.Amount + ".", NoticeTopic.Dividends, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.OrderFilled:
                        Tell(actor, NoticeKind.Info, (item.Order!.Type != TradeType.Exit ? "" : item.Order.Limit > 0 ? "Profit target reached. " : "Stop-loss reached. ") + Describe(item.Order, item.Order.Filled) + ".", NoticeTopic.Orders, item.Order!.Value, item.Listing);
                        break;
                    case BrokerEventKind.OrderDropped:
                        PlayerOrder order = item.Order!;
                        Tell(actor, NoticeKind.Info, order.Filled > 0
                            ? Describe(order, order.Filled) + ". The other " + Count(order.Remaining, order.Listing) + " did not trade, and the order has ended."
                            : "Your order for " + Count(order.Shares, order.Listing) + " " + NameOf(order.Listing) + " ended without trading.", NoticeTopic.Orders, order.Value, item.Listing);
                        break;
                    case BrokerEventKind.OptionsFilled:
                        Tell(actor, NoticeKind.Info, OptionWords(item.Options!.Legs, item.Options.Sets, true) + (item.Amount < Money.Zero ? ", which brought in " + -item.Amount : " for " + item.Amount) + ".", NoticeTopic.Orders, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.OptionsDropped:
                        Tell(actor, NoticeKind.Info, "Your order for " + OptionWords(item.Options!.Legs, item.Options.Sets, false) + " ended without trading.", NoticeTopic.Orders, Money.Zero, item.Listing);
                        break;
                    case BrokerEventKind.OptionsEnded:
                        Tell(actor, NoticeKind.Info, EndWords(item.Record!), NoticeTopic.Orders, item.Record!.Gain, item.Listing);
                        break;
                    case BrokerEventKind.CoinsArrived:
                        Tell(actor, NoticeKind.Info, CoinWords(item) + " arrived at your broker. You can sell them now.", NoticeTopic.Orders, Money.Zero, item.Listing);
                        break;
                    case BrokerEventKind.CoinsUnlocked:
                        Tell(actor, NoticeKind.Info, CoinWords(item) + " are free again in your wallet.", NoticeTopic.Orders, Money.Zero, item.Listing);
                        break;
                    case BrokerEventKind.Reward:
                        year.Interest += item.Amount;
                        Tell(actor, NoticeKind.Quiet, "You earned " + CoinWords(item) + ", worth " + item.Amount + ", for coins you locked up.", NoticeTopic.Interest, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.Stolen:
                        if (actor == Player) stolen += item.Amount;
                        break;
                    case BrokerEventKind.Repaid when IsCoin(item.Listing):
                        Tell(actor, NoticeKind.Info, NameOf(item.Listing) + " is dead and worth nothing. " + (item.Amount < Money.Zero ? "" : "The loss counts against your gains for tax."), NoticeTopic.Orders, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.Repaid when Companies.At(item.Listing) != null && item.Amount == Money.Zero:
                        Tell(actor, NoticeKind.Info, "The shares of " + NameOf(item.Listing) + " have ended and are worth nothing. The loss counts against your gains for tax.", NoticeTopic.Orders, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.Repaid:
                        if (item.Amount < Money.Zero) Tell(actor, NoticeKind.Payment, NameOf(item.Listing) + " ended while you were short. You paid back " + -item.Amount + ".", NoticeTopic.Orders, item.Amount, item.Listing);
                        else Tell(actor, NoticeKind.Income, NameOf(item.Listing) + " ended. You were paid back " + item.Amount + ".", NoticeTopic.Orders, item.Amount, item.Listing);
                        break;
                    case BrokerEventKind.Warned:
                        Tell(actor, NoticeKind.Info, "The money behind your positions is running low. You have " + item.Amount + " of room before a margin call.", NoticeTopic.Margin);
                        break;
                    case BrokerEventKind.Called:
                        Tell(actor, NoticeKind.Urgent, "Margin call: add " + item.Amount + " or close positions before the market closes on " + item.Account.Deadline.Words
                            + ". After that your broker sells for you.", NoticeTopic.Margin);
                        break;
                    case BrokerEventKind.CallMet:
                        Tell(actor, NoticeKind.Info, "Your margin call is settled.", NoticeTopic.Margin);
                        break;
                    case BrokerEventKind.SellingStarted:
                        Tell(actor, NoticeKind.Urgent, "Your broker is closing positions, because too little of your own money was left behind them.", NoticeTopic.Margin);
                        break;
                    case BrokerEventKind.SellingDone:
                        Tell(actor, NoticeKind.Info, "Your broker has finished closing positions. You can trade again.", NoticeTopic.Margin);
                        break;
                    case BrokerEventKind.Shortfall:
                        _life.AddBrokerDebt(_life.PersonOf(actor), item.Amount, Broker.LoanRate(item.Account, _macro.BaseRate) + Fix.Ratio(4, 100), Today);
                        Tell(actor, NoticeKind.Urgent, "Closing your positions did not cover your broker loan. The last " + item.Amount + " is now a debt you pay off each month.", NoticeTopic.Debts, item.Amount);
                        break;
                }
            }
            Broker.Events.Clear();
            if (stolen < Money.Zero) Tell(Player, NoticeKind.Urgent, "Thieves broke into your broker's vault and took crypto of yours worth " + -stolen + ". No insurance pays for this. Coins in your own wallet are safe.", NoticeTopic.Orders, stolen);
        }

        private void Tell(ActorId actor, NoticeKind kind, string text, NoticeTopic topic, Money amount = default, int listing = -1)
        {
            // What a business did is told to whoever decides about it.
            if (FirmBehind(actor) is Firm firm) _notices.Add(new Notice(firm.Owner!.Value, kind, firm.Name + ": " + LowerYou(text), topic, amount, listing));
            else _notices.Add(new Notice(actor, kind, text, topic, amount, listing));
        }

        private string Count(long shares, int listing)
        {
            if (_contracts?.At(listing) is Contract contract) return ContractEngine.Words(shares, contract.Settings.Full);
            if (_coins?.At(listing) is Coin coin) return CoinEngine.Words(shares, coin.UnitPower);
            string one = _assets?.BondAt(listing) == null ? " share" : " bond";
            return shares.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + one + (shares == 1 ? "" : "s");
        }

        private static string PriceText(long price) => price > 0 && price < Markets.Exchange.FinerBelow && price % Markets.Exchange.Tick != 0
            ? "$0." + price.ToString("D4", CultureInfo.InvariantCulture) : Money.FromCents((price + Markets.Exchange.Tick / 2) / Markets.Exchange.Tick).ToString();

        /// <summary>The same for a listing whose price may stand for more or less than one of it.</summary>
        private string PriceText(long price, int listing) => _coins?.At(listing) is Coin coin ? CoinEngine.PriceWords(price, coin.UnitPower) : PriceText(price);

        private string CoinWords(BrokerEvent item) => Count(item.Units, item.Listing) + " " + NameOf(item.Listing);

        private string Describe(PlayerOrder order, long shares)
        {
            string did = order.Side == TradeSide.Buy ? "Bought " : order.Side == TradeSide.Sell ? "Sold " : order.Side == TradeSide.Short ? "Sold short " : "Bought back ";
            return did + Count(shares, order.Listing) + " of " + NameOf(order.Listing) + (IsContract(order.Listing) ? " at " + PriceText(Broker.PriceOf(order.Listing, order.Value, shares)) : " for " + order.Value);
        }

        // ---- What players can do ---------------------------------------------------------------------------

        /// <summary>Everything one person owns less everything they owe, with shares at their last price.</summary>
        public Money NetWorthOf(Person person)
        {
            Money total = _life.NetWorth(person, Today) + BusinessWorth(person) + BankWorth(person) + GoodsWorth(person) + EstateWorth(person);
            BrokerAccount? account = _broker?.AccountOf(person.Actor);
            return account == null ? total : total + Broker.HeldValue(account) + Broker.WalletValue(account) - Broker.ShortValue(account) + Broker.OptionValue(account) + Broker.Unsettled(account) - account.Loan;
        }

        /// <summary>The player's own account with the broker, or null before it is opened.</summary>
        public BrokerAccount? PlayerBroker => _broker?.AccountOf(Player);

        private CommandCode ApplyOpenBrokerage(Person person, OpenBrokerage command, out string message)
        {
            CommandCode code = CodeOf(_life.OpenBrokerage(person, command.Deposit, out message));
            if (code == CommandCode.Accepted && _broker != null) SetSpread(_broker.Open(person.Actor, person.Brokerage));
            return code;
        }

        private bool FindAccount(Person person, out BrokerAccount account, out string message)
        {
            account = _broker?.AccountOf(person.Actor)!;
            message = account == null ? "Open a brokerage account first." : "";
            return account != null;
        }

        private CommandCode ApplyOrder(Person person, PlaceOrder command, out string message)
        {
            if (!FindPayer(person, command.Firm, command.Side == TradeSide.Buy, out BrokerAccount account, out Firm? payer, out message)) return CommandCode.NotAvailable;
            int listing = FindListing(command.Company);
            if (listing < 0)
            {
                message = "That is not listed.";
                return CommandCode.NotAvailable;
            }
            if (command.Side < TradeSide.Buy || command.Side > TradeSide.Cover || command.Type < TradeType.Market || command.Type > TradeType.Exit)
            {
                message = "That kind of order does not exist.";
                return CommandCode.OutOfRange;
            }
            if (payer != null && (command.Side == TradeSide.Short || command.Side == TradeSide.Cover || IsContract(listing)))
            {
                message = "A business can buy and sell shares, funds, bonds and crypto. It cannot sell short or trade futures and currencies.";
                return CommandCode.NotAvailable;
            }
            if (MayNotTrade(person.Actor, listing, out message)) return CommandCode.NotAvailable;
            if (payer != null && command.Side == TradeSide.Buy && command.Shares > 0 && command.Shares <= Markets.Exchange.MostShares) SendToBroker(payer, account, CostAtMost(listing, command));
            TradeOutcome outcome = Broker.Place(account, listing, command.Side, command.Type, command.Shares, command.Price, command.Lasting, out PlayerOrder? order, command.ExitStop, command.ExitTarget);
            if (payer != null) BringBack(payer);
            if (outcome != TradeOutcome.Done) return Refuse(outcome, account, payer, listing, command, out message);

            CheckMoves(listing);
            bool now = order!.Type == TradeType.Market, buying = order.IsBuying;
            if (order.Remaining == 0) message = Describe(order, order.Filled) + ".";
            else if (now)
                message = Describe(order, order.Filled) + ". The other " + Count(order.Remaining, listing) + " did not trade, because " + (!buying ? "nobody buys any more." : payer == null && order.Side == TradeSide.Buy && Broker.BuyingPower(account, listing) < Broker.ValueOf(listing, 2) ? "your money ran out." : payer != null ? "the money ran out or nobody sells any more." : "nobody sells any more.");
            else if (order.Type == TradeType.Exit) message = "Set. " + ExitWords(order.ExitStop, order.ExitTarget, listing);
            else if (order.IsAsleep) message = "Your stop order is set.";
            else if (order.Filled > 0) message = Describe(order, order.Filled) + ". The other " + Count(order.Remaining, order.Listing) + " are waiting for a price.";
            else message = "Your order is waiting for a price.";
            if (order.IsOpening && (order.ExitStop > 0 || order.ExitTarget > 0)) message += (order.Filled > 0 ? " " : " Once it trades: ") + ExitWords(order.ExitStop, order.ExitTarget, listing);

            // The answer already says what happened, so there is no need to say it again.
            Broker.Events.RemoveAll(item => (item.Kind == BrokerEventKind.OrderFilled || (now && item.Kind == BrokerEventKind.OrderDropped)) && item.Order == order);
            HandleBrokerEvents();
            AnnounceCompanies();
            AnnounceNotices();
            return CommandCode.Accepted;
        }

        private string ExitWords(long stop, long target, int listing) =>
            (stop > 0 ? "The stop-loss waits at " + PriceText(stop, listing) : "") + (stop > 0 && target > 0 ? " and the profit target at " + PriceText(target, listing) + ". Whichever comes first ends the other." : target > 0 ? "The profit target waits at " + PriceText(target, listing) + "." : ".");

        private CommandCode Refuse(TradeOutcome outcome, BrokerAccount account, Firm? payer, int listing, PlaceOrder command, out string message)
        {
            switch (outcome)
            {
                case TradeOutcome.BadAmount:
                    message = "Enter a whole number above zero.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.BadPrice when IsCoin(listing):
                    message = command.Type != TradeType.Stop ? "Enter a price above zero." : command.Side == TradeSide.Buy || command.Side == TradeSide.Cover ? "A stop to buy must be above the last price." : "A stop to sell must be below the last price.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.BadExit when IsCoin(listing):
                    message = command.Side == TradeSide.Buy || command.Side == TradeSide.Sell ? "A stop-loss must be below the price and a profit target above it." : "When you are short, a stop-loss must be above the price and a profit target below it.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.NotEnoughShares when IsCoin(listing) && Broker.InWallet(account, listing) > 0:
                    message = "Your broker does not hold that many. Send some back from your wallet first.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.BadPrice when Exchange.StepOf(FindListing(command.Company)) > Markets.Exchange.Tick:
                    message = "This price moves in steps of " + PriceText(Exchange.StepOf(FindListing(command.Company))) + ". A stop to buy must also be above the last price, and a stop to sell below it.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.BadPrice:
                    message = command.Type == TradeType.Stop
                        ? command.Side == TradeSide.Buy || command.Side == TradeSide.Cover ? "A stop to buy must be above the last price, in whole cents." : "A stop to sell must be below the last price, in whole cents."
                        : "Enter a price in whole cents.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.NotEnoughMoney:
                    message = account.State == MarginState.Called ? "Settle your margin call before opening new positions."
                        : payer != null ? "That is more than " + payer.Name + " can pay. It has " + Firms.CashOf(payer) + " in the bank."
                        : "That is more than your buying power of " + Broker.BuyingPower(account, listing) + ".";
                    return CommandCode.NotEnoughMoney;
                case TradeOutcome.NotEnoughShares:
                    message = "You do not have that many free.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.BehindOptions:
                    message = "Those shares stand behind calls that you sold. Buy the calls back first.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.NeedsMargin:
                    message = "Selling short needs a margin account. You can turn it on from the Portfolio page.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.NothingToBorrow:
                    message = Broker.SharesToBorrow(listing) == 0 ? "Nobody lends these shares right now." : "Only " + Count(Broker.SharesToBorrow(listing), listing) + " can be borrowed right now.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.WrongWay:
                    message = "Close or cancel what you have in " + NameOf(listing) + " before betting the other way.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.BrokerIsSelling:
                    message = "Your broker is closing positions. You can trade again when it is done.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.Halted:
                    message = HaltWords(listing) + " An order at your own price can wait until then.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.BadExit:
                    message = command.Side == TradeSide.Buy || command.Side == TradeSide.Sell ? "A stop-loss must be below the price and a profit target above it, in whole cents." : "When you are short, a stop-loss must be above the price and a profit target below it, in whole cents.";
                    return CommandCode.OutOfRange;
                case TradeOutcome.NobodyThere:
                    message = command.Side == TradeSide.Buy || command.Side == TradeSide.Cover ? "Nobody sells any right now at a price you can pay." : "Nobody buys any right now.";
                    return CommandCode.NotAvailable;
                case TradeOutcome.TooLarge:
                    message = "Nobody may hold more than " + Count(Broker.MostOf(listing), listing) + " of this at once.";
                    return CommandCode.OutOfRange;
                default:
                    message = "You can have at most " + Broker.MostOrders + " orders waiting.";
                    return CommandCode.OutOfRange;
            }
        }

        private CommandCode ApplyCancel(Person person, CancelOrder command, out string message)
        {
            if (!FindPayer(person, command.Firm, false, out BrokerAccount account, out Firm? payer, out message)) return CommandCode.NotAvailable;
            bool done = Broker.Cancel(account, command.Order) == TradeOutcome.Done;
            if (payer != null) BringBack(payer);
            message = done ? "The order is cancelled." : "That order is already finished.";
            return done ? CommandCode.Accepted : CommandCode.NotAvailable;
        }

        private CommandCode ApplyMoveCash(Person person, MoveBrokerageCash command, out string message)
        {
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            if (command.Amount <= Money.Zero)
            {
                message = "Enter an amount above $0.00.";
                return CommandCode.InvalidAmount;
            }
            Money most = command.ToBroker ? _ledger.Get(person.Cash).Balance : Broker.FreeCash(account);
            if (command.Amount > most)
            {
                message = command.ToBroker ? "Needs " + (command.Amount - most) + " more." : "You can take out up to " + most + " right now.";
                return CommandCode.NotEnoughMoney;
            }
            _ledger.Transfer(command.ToBroker ? person.Cash : person.Brokerage, command.ToBroker ? person.Brokerage : person.Cash, command.Amount);
            Broker.CashMoved(account);
            HandleBrokerEvents();
            AnnounceNotices();
            message = command.ToBroker ? "Moved " + command.Amount + " to your brokerage account." : "Moved " + command.Amount + " to your bank account.";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyMargin(Person person, SetMargin command, out string message)
        {
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            if (Broker.SetMargin(account, command.On) != TradeOutcome.Done)
            {
                message = account.Contracts.Count > 0 || account.Options.Count > 0 ? "Pay back your loan and close short positions first, and keep enough cash for your futures, your currencies and the options you sold." : "Pay back your loan and close short positions first.";
                return CommandCode.NotAvailable;
            }
            HandleBrokerEvents();
            AnnounceNotices();
            message = command.On ? "You can now borrow from your broker. If your shares fall too far, it can sell them." : "Borrowing from your broker is off.";
            return CommandCode.Accepted;
        }
    }
}
