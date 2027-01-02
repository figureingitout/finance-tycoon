using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Companies that join the stock market. Each names a price range and takes bids for two weeks. The price follows
    /// how much investors want it, everybody with a high enough bid gets a part, and from the next workday on the
    /// shares trade like any others. The first day's jump or fall comes from that trading alone.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int BidDays = 14;
        private const int MostWaiting = 500;

        /// <summary>A bid up to this size, in the money of the first year, is filled before larger ones.</summary>
        private static readonly Money SmallBid = Money.FromUnits(2_500);

        /// <summary>Banks set the price a little below what investors would pay.</summary>
        private static readonly Fix UsualDiscount = Fix.Ratio(107, 100);
        private static readonly Fix MostOfLaunch = Fix.Ratio(25, 100);

        /// <summary>What the bank keeps of the money a business raises.</summary>
        public static readonly Fix LaunchFee = Fix.Ratio(7, 100);

        private readonly List<LaunchEntry> _coming = new List<LaunchEntry>();
        private readonly List<Launch> _launches = new List<Launch>();
        private int _lastLaunch;

        /// <summary>Companies that take bids now, oldest first.</summary>
        public IReadOnlyList<Launch> Launches => _launches;

        /// <summary>Companies from packs that have not named their price yet, by date.</summary>
        public IReadOnlyList<LaunchEntry> ComingLaunches => _coming;

        private void OpenLaunches()
        {
            _coming.Clear();
            _launches.Clear();
            _offers.Clear();
            _lastLaunch = 0;
            if (Settings.Launches != null) Queue(Settings.Launches.Entries);
        }

        private void SyncLaunches(StateSync s)
        {
            _lastLaunch = s.Value("last_launch", _lastLaunch);
            s.List("coming", _coming, LaunchEntry.Sync);
            s.List("launches", _launches, Launch.Sync);
            s.List("offers", _offers, TakeoverOffer.Sync);
        }

        /// <summary>Puts companies in line. Those whose day has passed come one after the other, a month apart.</summary>
        private int Queue(List<LaunchEntry> entries)
        {
            int added = 0, late = 0;
            foreach (LaunchEntry entry in entries)
            {
                if (_coming.Count >= MostWaiting || IsNameTaken(entry.Id) || IsNameTaken(entry.Ticker)) continue;
                var copy = entry.Copy();
                if (copy.Date < Today.AddDays(BidDays + 2)) copy.Date = Today.AddDays(BidDays + 2 + 30 * ++late);
                int at = _coming.Count;
                while (at > 0 && _coming[at - 1].Date > copy.Date) at--;
                _coming.Insert(at, copy);
                added++;
            }
            return added;
        }

        /// <summary>The day a company of the list starts to take bids.</summary>
        public static GameDate OpensOn(LaunchEntry entry) => entry.Date.AddDays(-BidDays - 1);

        private bool IsNameTaken(string word)
        {
            foreach (Company company in Companies.Companies) if (IsTaken(word, company.Settings)) return true;
            foreach (Company company in Companies.Gone) if (IsTaken(word, company.Settings)) return true;
            foreach (Launch launch in _launches) if (IsTaken(word, launch.Settings)) return true;
            foreach (LaunchEntry entry in _coming) if (entry.Id == word || entry.Ticker == word) return true;
            return _assets != null && (_assets.Find(word) >= 0 || _assets.HasTicker(word));
        }

        // ---- Each day --------------------------------------------------------------------------------------

        private void StepLaunches()
        {
            while (_coming.Count > 0 && Today.AddDays(BidDays + 1) >= _coming[0].Date)
            {
                LaunchEntry entry = _coming[0];
                _coming.RemoveAt(0);
                CompanySettings settings = entry.ToSettings();
                Begin(settings, settings.Shares, entry.Sold, WideMath.MulDiv(settings.Price, _macro.Size.Raw, Fix.Scale), Fix.One, 0);
            }
            LaunchesSettings? made = Settings.Launches;
            if (made == null || made.Businesses.Count == 0 || Today.IsWeekend) return;

            // About four a year while the market has its usual size, more when it shrinks, and few in bad times.
            int listed = Companies.Companies.Count + _launches.Count, room = made.MostListed - listed;
            if (room <= 0) return;
            Fix mood = Fix.Clamp(Fix.One + Companies.MarketMood * Fix.FromInt(3) + _macro.PublicGap * Fix.FromInt(10), Fix.Ratio(2, 10), Fix.FromInt(2));
            if (!_deals.Chance(mood * Fix.Ratio(Math.Min(8, 1 + room * 3 / 20), 260))) return;
            LaunchEntry next = LaunchMaker.Make(made, _deals, Today.AddDays(BidDays + 1), IsNameTaken);
            CompanySettings company = next.ToSettings();
            Begin(company, company.Shares, next.Sold, WideMath.MulDiv(company.Price, _macro.Size.Raw, Fix.Scale), Fix.One, 0);
        }

        /// <param name="fair">What one share looks worth, in today's money.</param>
        /// <param name="asked">The middle of the price range against that.</param>
        private Launch Begin(CompanySettings settings, long shares, Fix sold, long fair, Fix asked, int firm)
        {
            Fix liking = Fix.Ratio(6, 100) + _deals.NextNormal() * Fix.Ratio(20, 100) + Companies.MarketMood * Fix.Ratio(5, 10);
            if (settings.Hype > Fix.Zero) liking += _deals.NextNormal() * Fix.Ratio(15, 100);
            long middle = WideMath.MulDiv(fair, asked.Raw, Fix.Scale);
            var launch = new Launch
            {
                Number = ++_lastLaunch, Settings = settings, Firm = firm, Shares = shares, Offered = Math.Max(1, WideMath.MulDiv(shares, sold.Raw, Fix.Scale)),
                Low = TenCents(WideMath.MulDiv(middle, 90, 100)), High = TenCents(WideMath.MulDiv(middle, 110, 100)), Began = Today, Closes = Today.AddDays(BidDays).NextWorkday(),
                Wanted = Math.Max(1, WideMath.MulDiv(fair, FixMath.Exp(Fix.Clamp(liking, -Fix.One, Fix.One)).Raw, Fix.Scale)), Noise = FixMath.Exp(_deals.NextNormal() * Fix.Ratio(35, 100)),
            };
            _launches.Add(launch);
            _companyNews.Add(new CompanyNews(-1, CompanyNewsKind.LaunchPlanned, Fix.Zero, settings.Name + " will sell its first shares, for " + Dollars(launch.Low) + " to " + Dollars(launch.High) + " each"));
            return launch;
        }

        private static string Dollars(long price) => price < Markets.Exchange.FinerBelow ? PriceText(price) : Money.FromCents(price / 100).ToString();

        private static long TenCents(long price) => Math.Max(1_000, (price + 500) / 1_000 * 1_000);

        private long PriceOf(Launch launch)
        {
            long price = WideMath.MulDiv(launch.Wanted, Fix.Scale, UsualDiscount.Raw);
            return TenCents(Math.Max(launch.Low, Math.Min(launch.High * 11 / 10, price)));
        }

        /// <summary>How many times over the shares could be sold at a price.</summary>
        private static Fix CoverAt(Launch launch, long price) =>
            FixMath.Exp(Fix.Clamp(FixMath.Ln(Fix.Ratio(launch.Wanted, price)) * Fix.FromInt(9), -Fix.FromInt(3), Fix.FromInt(5)));

        /// <summary>What the bank says about demand so far: bids for this many times the shares on offer. Large investors wait until late, so it starts low, and it is never exact.</summary>
        public Fix BidsSoFar(Launch launch)
        {
            Fix part = Fix.Min(Fix.One, Fix.Ratio(Today.DayNumber - launch.Began.DayNumber + 1, BidDays + 1));
            return CoverAt(launch, PriceOf(launch)) * launch.Noise * part * part;
        }

        /// <summary>After the close of the last day for bids: the price is set, shares are handed out, and they trade from the next workday.</summary>
        private void CloseLaunches()
        {
            for (int i = 0; i < _launches.Count;)
            {
                Launch launch = _launches[i];
                if (Today < launch.Closes || (Reserve.ApprovesLaunches && !Reserve.Approved.Contains(launch.Number)))
                {
                    i++;
                    continue;
                }
                _launches.RemoveAt(i);
                Reserve.Approved.Remove(launch.Number);
                Finish(launch);
            }
        }

        private void CallOff(Launch launch, string why)
        {
            string name = launch.Settings.Name;
            foreach (LaunchBid bid in launch.Bids) Release(bid);
            _companyNews.Add(new CompanyNews(-1, CompanyNewsKind.LaunchCalledOff, Fix.Zero, name + " calls off its share launch" + why));
            foreach (LaunchBid bid in launch.Bids) Tell(bid.Actor, NoticeKind.Info, name + " called off its launch, so the money for your order is free again.", NoticeTopic.Orders);
        }

        private void Finish(Launch launch)
        {
            string name = launch.Settings.Name;
            Firm? firm = launch.Firm == 0 ? null : _firms?.Find(launch.Firm);
            bool gone = launch.Firm != 0 && (firm == null || firm.Owner == null);
            if (gone || launch.Wanted < WideMath.MulDiv(launch.Low, 92, 100))
            {
                CallOff(launch, gone ? "" : ". Too few people wanted the shares");
                if (!gone && firm != null) TellOwner(firm, NoticeKind.Urgent, "Investors did not want " + name + " at this price, so it stays private. You can try again in three months.");
                return;
            }

            long price = PriceOf(launch);
            Fix cover = CoverAt(launch, price);

            // Nobody knows on the evening before exactly where trading will settle.
            long worth = Math.Max(100, WideMath.MulDiv(launch.Wanted, FixMath.Exp(_deals.NextNormal() * Fix.Ratio(8, 100)).Raw, Fix.Scale));
            BrokerAccount? owner = firm == null ? null : Broker.AccountOf(firm.Owner!.Value);
            Money basis = firm == null ? Money.Zero : FirmEngine.Basis(firm);
            GameDate since = firm?.OwnedSince ?? Today;
            long founder = firm == null ? -1 : firm.Owner!.Value.Value;
            if (firm != null) TurnIntoCompany(firm, launch, price);

            launch.Settings.Shares = launch.Shares;
            Company company = Companies.Join(launch.Settings, price, worth, founder, Today);
            long kept = firm == null ? 0 : launch.Shares - launch.Offered, handed = kept;
            var granted = new List<(BrokerAccount Account, long Shares, Money Cost, LaunchBid Bid, bool Broke)>();
            foreach (LaunchBid bid in launch.Bids)
            {
                Release(bid);
                BrokerAccount? account = Broker.AccountOf(bid.Actor);
                if (account == null) continue;
                long shares = bid.Limit < price ? 0 : Granted(launch, bid.Shares, price, cover);
                long affordable = WideMath.MulDiv(Broker.FreeCash(account).Cents, 100, price);
                shares = Math.Min(shares, Math.Max(0, affordable));
                granted.Add((account, shares, Markets.Exchange.Cost(price, shares), bid, affordable <= 0));
                handed += shares;
            }
            _crowd!.List(company, launch.Shares - handed, price);

            // The market never closes, so without this the famous first day would be over that same evening.
            Exchange.Halt(company.Listing, HaltKind.NotOpenYet, OpeningOn(Today.AddDays(1).NextWorkday()));
            if (kept > 0 && owner != null)
            {
                Exchange.Issue(company.Listing, owner.Trader, kept);
                Broker.Receive(owner, company.Listing, kept, basis, since);
            }
            foreach ((BrokerAccount account, long shares, Money cost, LaunchBid bid, bool broke) in granted)
            {
                if (shares > 0)
                {
                    _ledger.Transfer(Exchange.Traders[account.Trader].Cash, OutsideAccount, cost);
                    Exchange.Issue(company.Listing, account.Trader, shares);
                    Broker.Receive(account, company.Listing, shares, cost, Today);
                }
                string text = broke ? "The money for your order for " + name + " was gone, so you got no shares."
                    : shares == 0 ? bid.Limit < price ? name + " set its price at " + Dollars(price) + ", above your limit. The money for your order is free again." : name + " had far more orders than shares, and you got none. Your money is free again."
                    : shares == bid.Shares ? "You got all " + Count(shares, company.Listing) + " of " + name + " at " + Dollars(price) + " each. They trade from the next workday."
                    : "You got " + Count(shares, company.Listing) + " of " + name + " at " + Dollars(price) + " each, out of " + bid.Shares.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " you asked for. They trade from the next workday.";
                Tell(bid.Actor, NoticeKind.Info, text, NoticeTopic.Orders, -cost, company.Listing);
            }
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Launched, Fix.Zero, name + " joins the stock market at " + Dollars(price) + " a share. Trading starts next workday"));
            if (firm == null) AddFounder(company, launch.Shares - launch.Offered);
            if (firm != null && owner != null)
                Tell(owner.Actor, NoticeKind.Info, name + " is now a listed company. It raised " + Markets.Exchange.Cost(price, launch.Offered) + " before the bank's fee, and you own " + Percent(Fix.Ratio(kept, launch.Shares).RoundTo(Fix.Ratio(1, 1000))) + " of it.", NoticeTopic.Orders, Money.Zero, company.Listing);
        }


        /// <summary>Small bids are filled first. What is left is shared out in proportion.</summary>
        private long Granted(Launch launch, long asked, long price, Fix cover)
        {
            if (cover <= Fix.One) return asked;
            long small = Math.Min(asked, (SmallBid * _macro.PriceLevel).Cents * 100 / price);
            return Math.Min(launch.Offered, small + WideMath.MulDiv(asked - small, Fix.Scale, cover.Raw));
        }

        private void Release(LaunchBid bid)
        {
            BrokerAccount? account = Broker.AccountOf(bid.Actor);
            if (account != null) Broker.SetAside(account, -bid.SetAside);
            bid.SetAside = Money.Zero;
        }

        /// <summary>In a bankruptcy every bid is taken back.</summary>
        private void DropBids(ActorId actor)
        {
            DropOffers(actor);
            foreach (Launch launch in _launches)
            {
                foreach (LaunchBid bid in launch.Bids) if (bid.Actor == actor) Release(bid);
                launch.Bids.RemoveAll(bid => bid.Actor == actor);
            }
        }

        /// <summary>The most shares that one bidder can ask for.</summary>
        public static long MostToBid(Launch launch) => Math.Max(1, WideMath.MulDiv(launch.Offered, MostOfLaunch.Raw, Fix.Scale));

        // ---- What players can do ---------------------------------------------------------------------------

        private CommandCode ApplyBid(Person person, BidForLaunch command, out string message)
        {
            Launch? launch = _launches.Find(item => item.Number == command.Launch);
            if (launch == null)
            {
                message = "That company takes no more orders.";
                return CommandCode.NotAvailable;
            }
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            LaunchBid? old = launch.Bids.Find(item => item.Actor == person.Actor);
            if (command.Shares == 0)
            {
                message = old == null ? "You have no order there." : "Your order is taken back.";
                if (old == null) return CommandCode.NotAvailable;
                Release(old);
                launch.Bids.Remove(old);
                return CommandCode.Accepted;
            }
            long most = MostToBid(launch);
            if (command.Shares < 0 || command.Shares > most)
            {
                message = "Ask for 1 to " + most.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " shares. Nobody can order more than a quarter of a launch.";
                return CommandCode.OutOfRange;
            }
            if (command.Limit < launch.Low || command.Limit > launch.High * 11 / 10 || command.Limit % 100 != 0)
            {
                message = "Your highest price must be from " + Dollars(launch.Low) + " to " + Dollars(launch.High * 11 / 10) + ".";
                return CommandCode.OutOfRange;
            }
            Money cost = Markets.Exchange.Cost(command.Limit, command.Shares), free = Broker.FreeCash(account) + (old?.SetAside ?? Money.Zero);
            if (cost > free)
            {
                message = "That needs " + cost + " in cash at your broker, and you have " + free + " free. Launches cannot be bought with borrowed money.";
                return CommandCode.NotEnoughMoney;
            }
            if (old != null)
            {
                Release(old);
                launch.Bids.Remove(old);
            }
            Broker.SetAside(account, cost);
            launch.Bids.Add(new LaunchBid { Actor = person.Actor, Shares = command.Shares, Limit = command.Limit, SetAside = cost });
            message = "Your order is in. " + cost + " is set aside until " + launch.Closes.Words + ".";
            return CommandCode.Accepted;
        }

        // ---- Taking a business public ----------------------------------------------------------------------

        /// <summary>A business has to be worth this much, in the money of the first year.</summary>
        private static readonly Money SmallestLaunch = Money.FromUnits(20_000_000);
        private const int DaysOwned = 730, DaysBetweenTries = 91;
        public static readonly Fix LeastSold = Fix.Ratio(10, 100), MostSold = Fix.Ratio(49, 100);

        /// <summary>A listed company is worth more than a private one, because its shares can be sold any day. Cash is worth the same in both.</summary>
        private static readonly Fix ListedWorth = Fix.Ratio(125, 100);

        public Money WorthNeededToLaunch => SmallestLaunch * _macro.PriceLevel;

        /// <summary>Cash beyond a year of sales. The owner gets it back before a launch, or money just put in would rise with the shares.</summary>
        public Money SpareForLaunch(Firm firm) => Money.Max(Money.Zero, Firms.CashOf(firm) - firm.LastYear(q => q.Sales));

        /// <summary>What a bank counts, which is the business without its spare cash.</summary>
        public Money WorthForLaunch(Firm firm) => Money.Max(Money.Zero, Firms.ValueOf(firm) - SpareForLaunch(firm));
        public Launch? LaunchOf(Firm firm) => _launches.Find(item => item.Firm == firm.Number);

        /// <summary>What stops a business from going public now, or null.</summary>
        public string? WhyNotPublic(Firm firm)
        {
            if (!HasMarket) return "This world has no stock market.";
            if (firm.IsAbroad) return "Only businesses at home can join this stock market.";
            if (!firm.IsHeldDirectly) return "Only a business that you hold yourself can join the stock market. This one belongs to " + HolderOf(firm) + ".";
            if (Firms.GroupHasShares(firm) || Firms.OwnedBy(firm).Count > 0) return "Investors want the business alone. Sell its shares, and take the businesses that it owns out of it first.";
            if (LaunchOf(firm) != null) return firm.Name + " is taking orders for its shares already.";
            if (WorthForLaunch(firm) < WorthNeededToLaunch) return "Banks help with a launch once a business is worth " + WorthNeededToLaunch + ". They count " + WorthForLaunch(firm) + " for this one, because cash beyond a year of sales does not count.";
            if (Today.DayNumber - firm.OwnedSince.DayNumber < DaysOwned) return "Investors want to see two years with the same owner. That is on " + firm.OwnedSince.AddDays(DaysOwned).Words + ".";
            if (firm.Reports.Count < 4 || firm.LastYear(q => q.Profit) <= Money.Zero) return "Investors want to see a profit over the last four quarters.";
            if (firm.Bills > Money.Zero) return "Pay the bills of the business first.";
            if (firm.Emergency > Money.Zero) return "Repay the loan from the Central Bank first.";
            if (Today < firm.LaunchFrom) return "The last try is not long ago. The bank will help again from " + firm.LaunchFrom.Words + ".";
            return Broker.AccountOf(firm.Owner!.Value) == null ? "Open a brokerage account first. Your shares go there." : null;
        }

        /// <summary>What the whole company would be worth on the exchange with the new money in it.</summary>
        public Money WorthAsPublic(Firm firm, Fix sold)
        {
            Money value = WorthForLaunch(firm), business = Money.Max(Money.Zero, value - (Firms.CashOf(firm) - SpareForLaunch(firm)));
            return (value + business * (ListedWorth - Fix.One)) * (Fix.One / (Fix.One - sold * (Fix.One - LaunchFee)));
        }

        private CommandCode ApplyGoPublic(Person person, GoPublic command, out string message)
        {
            Firm? firm = _firms?.Find(command.Firm);
            if (firm == null || firm.Owner != person.Actor)
            {
                message = "You do not own that business.";
                return CommandCode.NotAvailable;
            }
            string? problem = WhyNotPublic(firm);
            if (problem != null)
            {
                message = problem;
                return CommandCode.NotAvailable;
            }
            if (command.Sold < LeastSold || command.Sold > MostSold || command.Asking < -1 || command.Asking > 1)
            {
                message = "Sell from 10% to 49% of the company.";
                return CommandCode.OutOfRange;
            }
            if (!IsTicker(command.Ticker))
            {
                message = "A ticker has 1 to 5 capital letters.";
                return CommandCode.OutOfRange;
            }
            string id = "own_" + firm.Number;
            if (IsNameTaken(command.Ticker) || IsNameTaken(id))
            {
                message = "Another company already uses the ticker " + command.Ticker + ".";
                return CommandCode.NotAvailable;
            }
            Money worth = WorthAsPublic(firm, command.Sold), spare = SpareForLaunch(firm);
            if (spare > Money.Zero) Firms.TakeMoneyOut(firm, spare, out _);
            const long price = 160_000;
            var settings = new CompanySettings { Id = id, Name = firm.Name, Ticker = command.Ticker, Sector = firm.Kind.Sector, Business = firm.Kind.Name };
            Launch launch = Begin(settings, Math.Max(1_000_000, WideMath.MulDiv(worth.Cents, 100, price)), command.Sold, price, Fix.One + Fix.Ratio(12 * command.Asking, 100), firm.Number);
            firm.LaunchFrom = Today.AddDays(DaysBetweenTries);
            Firms.Offer(firm, Money.Zero, out _);
            AnnounceCompanies();
            message = firm.Name + " takes orders until " + launch.Closes.Words + ", for " + Dollars(launch.Low) + " to " + Dollars(launch.High) + " a share. You keep " + Percent(Fix.One - command.Sold) + "."
                + (spare > Money.Zero ? " " + spare + " of spare cash went back to your bank account." : "");
            return CommandCode.Accepted;
        }

        private static bool IsTicker(string ticker)
        {
            foreach (char letter in ticker) if (letter < 'A' || letter > 'Z') return false;
            return ticker.Length >= 1 && ticker.Length <= 5;
        }

        /// <summary>The books of a private business as those of a listed company, in the money of the first year. Then the business ends.</summary>
        private void TurnIntoCompany(Firm firm, Launch launch, long price)
        {
            CompanySettings c = launch.Settings;
            Fix size = Fix.One / _macro.Size;
            if (firm.Owner == Player && AnyRival() is Rival speaker) Say(speaker, RivalCause.WentPublic, Money.Zero);
            Money sales = Money.Max(Money.FromUnits(1), firm.LastYear(q => q.Sales));
            Money raised = Markets.Exchange.Cost(price, launch.Offered);
            Fix Part(Money amount) => Fix.Ratio(amount.Cents, sales.Cents);
            c.Name = firm.Name;
            c.Revenue = sales * size;
            c.Materials = Part(firm.LastYear(q => q.Goods + q.OtherMaterials));

            // The company goes on under a paid manager, also when the owner did that work before.
            Money manager = firm.LastYear(q => q.Manager) + Firms.UnpaidManager(firm);
            c.Wages = Part(firm.LastYear(q => q.Wages) + manager);
            c.Research = Part(firm.LastYear(q => q.Research));
            c.Selling = Part(firm.LastYear(q => q.Marketing + q.Rent));
            c.Depreciation = Part(firm.LastYear(q => q.Wear));

            // A normal margin below 3% leaves nothing to value it by, and one above 50% does not last.
            Fix margin = c.NormalMargin, normal = Fix.Clamp(margin, Fix.Ratio(3, 100), Fix.Ratio(50, 100));
            c.Selling = Fix.Max(Fix.Zero, c.Selling + margin - normal);
            c.MarginGap = margin - c.NormalMargin;
            c.ExtraGrowth = Fix.Ratio(3, 100);
            c.Cyclicality = firm.Kind.Good >= 0 ? Fix.One : firm.Kind.Cyclicality;
            c.Risk = Fix.Ratio(22, 10);
            c.Beta = Fix.Ratio(12, 10);
            c.Payout = Fix.Zero;
            c.Cash = (Firms.CashOf(firm) + raised * (Fix.One - LaunchFee)) * size;
            c.Debt = (firm.Debt + firm.Bills) * size;
            c.Property = firm.Property * size;
            c.WorkingCapital = firm.StockValue * size;
            c.Uses.Clear();
            Fix materials = firm.Kind.OtherMaterials;
            foreach (Goods.GoodShare input in firm.Kind.Inputs) materials += input.Share;
            if (materials > Fix.Zero) foreach (Goods.GoodShare input in firm.Kind.Inputs) c.Uses.Add(new GoodUse(input.Good, input.Share / materials));
            c.Makes.Clear();
            if (firm.Kind.Good >= 0) c.Makes.Add(new GoodUse(firm.Kind.Good, Fix.One));
            c.Carries.Clear();
            if (firm.Kind.Way >= 0 || firm.Kind.Stores) c.Carries.Add(new GoodUse(firm.Kind.Stores ? Goods.Settings.Freight.Ways.Count : firm.Kind.Way, Fix.One));
            Firms.Leave(firm);
        }

        private CommandCode ApplyAddLaunches(AddLaunches command, out string message)
        {
            if (!HasMarket || command.Entries.Count == 0)
            {
                message = HasMarket ? "That pack has no companies in it." : "This world has no stock market.";
                return CommandCode.NotAvailable;
            }
            int added = Queue(command.Entries);
            message = added == 0 ? "All of these companies are already in this game." : added + (added == 1 ? " new company" : " new companies") + " will join the stock market.";
            return added == 0 ? CommandCode.NotAvailable : CommandCode.Accepted;
        }
    }
}
