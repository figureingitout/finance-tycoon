using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>A player's offer to everyone who owns shares of a company.</summary>
    public sealed class TakeoverOffer
    {
        public ActorId Actor { get; internal set; }
        public int Listing { get; internal set; }
        public long Price { get; internal set; }

        /// <summary>The part of all shares that the player wants to end up with.</summary>
        public Fix Wanted { get; internal set; }
        public Money SetAside { get; internal set; }
        public GameDate Began { get; internal set; }

        /// <summary>People can sell until the close of this day.</summary>
        public GameDate Closes { get; internal set; }

        /// <summary>The company that offers more, or -1, and what it offers.</summary>
        public int Rival { get; internal set; } = -1;
        public long RivalPrice { get; internal set; }

        /// <summary>The day on which a rival looks at it, or later than the end.</summary>
        internal GameDate RivalDay;

        /// <summary>After the end, the player may not trade these shares until this day.</summary>
        public GameDate QuietUntil { get; internal set; }
        public bool IsOver { get; internal set; }

        /// <summary>True when the board told people to sell. It does not change its mind before the end.</summary>
        public bool IsBacked { get; internal set; }

        internal static TakeoverOffer Sync(StateSync s, TakeoverOffer offer)
        {
            offer ??= new TakeoverOffer();
            offer.Actor = new ActorId(s.Value("actor", offer.Actor.Value));
            offer.Listing = s.Value("listing", offer.Listing);
            offer.Price = s.Value("price", offer.Price);
            offer.Wanted = s.Value("wanted", offer.Wanted);
            offer.SetAside = s.Value("set_aside", offer.SetAside);
            offer.Began = s.Value("began", offer.Began);
            offer.Closes = s.Value("closes", offer.Closes);
            offer.Rival = s.Value("rival", offer.Rival);
            offer.RivalPrice = s.Value("rival_price", offer.RivalPrice);
            offer.RivalDay = s.Value("rival_day", offer.RivalDay);
            offer.QuietUntil = s.Value("quiet_until", offer.QuietUntil);
            offer.IsOver = s.Value("is_over", offer.IsOver);
            offer.IsBacked = s.Value("is_backed", offer.IsBacked);
            return offer;
        }
    }

    /// <summary>Players who own so much of a listed company that they run it, and how they get there.</summary>
    public sealed partial class GameWorld
    {
        public static readonly Fix MostWanted = Fix.Ratio(95, 100), MostNewShares = Fix.Ratio(20, 100);
        private const int OfferDays = 28, FriendlyDays = 14, QuietDays = 7, DaysBetweenIssues = 365;

        /// <summary>What advisers and lawyers take when an offer is made, whether it works or not.</summary>
        public static readonly Fix OfferFee = Fix.Ratio(5, 1000);
        private static readonly Fix IssueDiscount = Fix.Ratio(95, 100);
        private static readonly Fix Majority = Fix.Ratio(1, 2);
        private static readonly Fix FoundersPart = Fix.Ratio(20, 100);
        private static readonly Fix PublicStake = Fix.Ratio(5, 100);

        // People sell for a price from 5% to 45% above what a share is worth. Each has a limit of their own.
        private static readonly Fix FirstSells = Fix.Ratio(5, 100), LastSells = Fix.Ratio(45, 100);

        private readonly List<TakeoverOffer> _offers = new List<TakeoverOffer>();
        public IReadOnlyList<TakeoverOffer> Offers => _offers;
        public TakeoverOffer? OfferFor(int listing) => _offers.Find(offer => offer.Listing == listing && !offer.IsOver);

        private Company? RunBy(Person person, string id)
        {
            Company? company = _companies?.Find(id);
            return company != null && company.Boss == person.Actor.Value ? company : null;
        }

        /// <summary>The part of a company that somebody owns, with what their businesses hold.</summary>
        public Fix PartOf(ActorId actor, Company company)
        {
            Fix total = Fix.Zero;
            if (_broker != null) foreach (BrokerAccount account in _broker.Accounts) if (DeciderOf(account.Actor) == actor) total += PartOf(account, company);
            return total;
        }

        private Fix PartOf(BrokerAccount account, Company company) =>
            company.Shares <= 0 ? Fix.Zero : Fix.Max(Fix.Zero, Fix.Ratio(Exchange.Traders[account.Trader].SharesOf(company.Listing), company.Shares));

        /// <summary>Everybody who decides about an account at the broker, once each.</summary>
        private List<ActorId> Deciders()
        {
            var list = new List<ActorId>();
            foreach (BrokerAccount account in Broker.Accounts)
            {
                ActorId who = DeciderOf(account.Actor);
                if (!list.Contains(who)) list.Add(who);
            }
            return list;
        }

        // ---- Each day --------------------------------------------------------------------------------------

        /// <summary>Looks who owns enough of each company to run it.</summary>
        private void StepControl()
        {
            List<ActorId> deciders = Deciders();
            foreach (Company company in Companies.Companies)
            {
                Fix largest = Fix.Zero, bought = Fix.Zero;
                long boss = -1;
                foreach (ActorId who in deciders)
                {
                    Fix part = PartOf(who, company);
                    if (part == Fix.Zero) continue;
                    if (who.Value != company.Founder) bought = Fix.Max(bought, part);
                    if (part <= largest) continue;
                    largest = part;
                    if (part > Majority || (who.Value == company.Founder && part >= FoundersPart)) boss = who.Value;
                }
                if (bought > PublicStake && company.Stake <= PublicStake && company.Boss < 0 && boss < 0)
                {
                    foreach (ActorId who in deciders)
                        if (PartOf(who, company) == bought) Tell(who, NoticeKind.Info, "You own more than 5% of " + company.Settings.Name + ". That is public, so others now ask more for their shares.", NoticeTopic.Orders, Money.Zero, company.Listing);
                }
                if (bought != company.Stake) Companies.SetStake(company, bought);
                if (company.State != CompanyState.Listed) boss = -1;

                // A founder without a majority is only kept while the company makes money.
                if (boss >= 0 && boss == company.Founder && largest <= Majority && company.LossQuarters >= 4)
                {
                    Tell(new ActorId(boss), NoticeKind.Urgent, "After a year of losses the other owners of " + company.Settings.Name + " chose a new boss. You keep your shares.", NoticeTopic.Orders, Money.Zero, company.Listing);
                    Companies.DropFounder(company);
                    boss = -1;
                }
                if (boss == company.Boss) continue;
                if (company.Boss >= 0 && company.State == CompanyState.Listed && company.Founder == company.Boss)
                    Tell(new ActorId(company.Boss), NoticeKind.Info, "You no longer own enough of " + company.Settings.Name + " to run it.", NoticeTopic.Orders, Money.Zero, company.Listing);
                else if (company.Boss >= 0 && company.State == CompanyState.Listed)
                    Tell(new ActorId(company.Boss), NoticeKind.Info, "You own half of " + company.Settings.Name + " or less, so its board runs it again.", NoticeTopic.Orders, Money.Zero, company.Listing);
                if (boss < 0)
                {
                    Companies.LoseCharge(company);
                    continue;
                }
                Companies.TakeCharge(company, boss);
                Tell(new ActorId(boss), NoticeKind.Info, "You now run " + company.Settings.Name + ". You can set its plan on its page.", NoticeTopic.Orders, Money.Zero, company.Listing);
            }
        }

        /// <summary>Tells the economy how many people found or lost work at businesses that somebody runs, or that failed.</summary>
        private void CountHiring()
        {
            long hired = (_companies?.TakeHired() ?? 0) + (_firms?.TakeHired() ?? 0);
            if (hired != 0) _macro.Hire(hired);
        }

        // ---- Offers ----------------------------------------------------------------------------------------

        /// <summary>The part of everyone's shares that would be sold at a price.</summary>
        private Fix Accepts(Company company, long price, bool backed)
        {
            Fix extra = Fix.Ratio(price, Companies.WorthAlone(company, Today)) - Fix.One;
            Fix part = Fix.Clamp((extra - FirstSells) / (LastSells - FirstSells), Fix.Zero, Fix.One);

            // When the board tells people to sell, many more do.
            return backed ? Fix.Min(Fix.One, part + Fix.Ratio(45, 100)) : part;
        }

        /// <summary>The lowest price for which the board would tell people to sell. Each board wants something else.</summary>
        public long BoardPrice(Company company)
        {
            Fix extra = Fix.Ratio(20 + Rng.ForStream(Seed, "board of " + company.Settings.Id).NextBelow(21), 100);
            return Markets.Exchange.RoundPrice(WideMath.MulDiv(Companies.WorthAlone(company, Today), (Fix.One + extra).Raw, Fix.Scale));
        }

        /// <summary>What the player would own in the end, with the shares that others are expected to sell at a price.</summary>
        public Fix ExpectedPart(Person person, Company company, long price, Fix wanted)
        {
            Fix held = PartOf(person.Actor, company);
            return Fix.Min(Fix.Max(held, wanted), held + Accepts(company, price, price >= BoardPrice(company)) * (Fix.One - held));
        }

        private void StepOffers()
        {
            for (int i = _offers.Count - 1; i >= 0; i--)
            {
                TakeoverOffer offer = _offers[i];
                if (offer.IsOver)
                {
                    if (Today >= offer.QuietUntil) _offers.RemoveAt(i);
                    continue;
                }
                Company company = Companies.At(offer.Listing)!;
                if (company.State != CompanyState.Listed)
                {
                    End(offer, company, company.Settings.Name + " is no longer for sale, so your offer has ended.");
                    continue;
                }
                if (Today < offer.RivalDay || offer.Rival >= 0) continue;
                offer.RivalDay = offer.Closes.AddDays(1);
                Company? rival = BuyerFor(company);
                if (rival == null) continue;
                offer.Rival = rival.Listing;
                offer.RivalPrice = Markets.Exchange.RoundPrice(WideMath.MulDiv(offer.Price, 106 + _deals.NextBelow(13), 100));
                offer.Closes = Later(offer.Closes, Today.AddDays(10).NextWorkday());
                offer.RivalDay = offer.Closes.AddDays(1);
                Companies.SetOffer(company, offer.RivalPrice, Fix.Ratio(9, 10), Today);
                _companyNews.Add(new CompanyNews(offer.Listing, CompanyNewsKind.Offer, Fix.Ratio(1, 10), rival.Settings.Name + " offers " + Dollars(offer.RivalPrice) + " for each share of " + company.Settings.Name + ", more than the first offer"));
                Tell(offer.Actor, NoticeKind.Urgent, rival.Settings.Name + " offers " + Dollars(offer.RivalPrice) + " for each share of " + company.Settings.Name + ". Offer more by " + offer.Closes.Words + ", or it gets the company.", NoticeTopic.Orders, Money.Zero, offer.Listing);
            }
        }

        private static GameDate Later(GameDate a, GameDate b) => a > b ? a : b;

        private void End(TakeoverOffer offer, Company company, string text)
        {
            BrokerAccount account = Broker.AccountOf(offer.Actor)!;
            Broker.SetAside(account, -offer.SetAside);
            offer.SetAside = Money.Zero;
            offer.IsOver = true;
            offer.QuietUntil = Today.AddDays(QuietDays);
            Companies.SetOffer(company, 0, Fix.Zero, Today);
            if (text.Length > 0) Tell(offer.Actor, NoticeKind.Info, text, NoticeTopic.Orders, Money.Zero, offer.Listing);
        }

        /// <summary>After the close of the last day everyone who said yes is paid, if they are enough.</summary>
        private void CloseOffers()
        {
            foreach (TakeoverOffer offer in _offers)
            {
                if (offer.IsOver || Today < offer.Closes) continue;
                Company company = Companies.At(offer.Listing)!;
                string name = company.Settings.Name;
                if (company.State != CompanyState.Listed) continue;
                if (offer.Rival >= 0)
                {
                    Company rival = Companies.At(offer.Rival)!;
                    End(offer, company, "");
                    if (rival.State == CompanyState.Listed)
                    {
                        GameDate ends = Today.AddDays(DaysToPay).NextWorkday();
                        Companies.BeginToBeBought(company, rival, offer.RivalPrice, ends, Today);
                        _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.BeingBought, Fix.Ratio(2, 10)));
                        Tell(offer.Actor, NoticeKind.Info, rival.Settings.Name + " gets " + name + ". Every share pays " + Dollars(offer.RivalPrice) + " on " + ends.Words + ", yours too.", NoticeTopic.Orders, Money.Zero, company.Listing);
                        continue;
                    }
                    Tell(offer.Actor, NoticeKind.Info, "The other buyer of " + name + " gave up, and so your offer ended as well. You can make a new one.", NoticeTopic.Orders, Money.Zero, company.Listing);
                    continue;
                }
                BrokerAccount account = Broker.AccountOf(offer.Actor)!;
                long held = SharesOfGroup(offer.Actor, company.Listing), others = Exchange.SharesAround(company.Listing);
                long yes = WideMath.MulDiv(others, Accepts(company, offer.Price, offer.IsBacked).Raw, Fix.Scale);
                long wanted = Math.Max(0, WideMath.MulDiv(company.Shares, offer.Wanted.Raw, Fix.Scale) - held), shares = Math.Min(yes, wanted);
                End(offer, company, "");
                Money cost = Markets.Exchange.Cost(offer.Price, shares);
                bool enough = shares > 0 && (held + shares) * 2 > company.Shares + 200, paid = cost <= Broker.FreeCash(account);
                if (!enough || !paid)
                {
                    _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Offer, -Fix.Ratio(1, 10), "The offer for " + name + " fails. Its shares stay with their owners"));
                    Tell(offer.Actor, NoticeKind.Info, !paid ? "You no longer had the money for your offer for " + name + ", so it failed." : "Owners of only " + Percent(Fix.Ratio(yes, Math.Max(1, others)).RoundTo(Fix.Ratio(1, 1000))) + " of the shares of " + name + " said yes. That is not enough for more than half, so nothing was bought. Your money is free again.", NoticeTopic.Orders, Money.Zero, company.Listing);
                    continue;
                }
                long got = Exchange.BuyFromAll(company.Listing, account.Trader, shares, offer.Price);
                cost = Markets.Exchange.Cost(offer.Price, got);
                Broker.Receive(account, company.Listing, got, cost, Today);
                Fix part = PartOf(DeciderOf(offer.Actor), company);
                _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Offer, Fix.Ratio(1, 10), name + " has a new owner. The offer of " + Dollars(offer.Price) + " a share worked"));
                Tell(offer.Actor, NoticeKind.Info, "Your offer worked. You bought " + Count(got, company.Listing) + " of " + name + " for " + cost + " and own " + Percent(part.RoundTo(Fix.Ratio(1, 1000))) + ".", NoticeTopic.Orders, -cost, company.Listing);
            }
            StepControl();
        }

        /// <summary>In a bankruptcy every bid and offer is taken back.</summary>
        private void DropOffers(ActorId actor)
        {
            foreach (TakeoverOffer offer in _offers) if (offer.Actor == actor && !offer.IsOver) End(offer, Companies.At(offer.Listing)!, "");
            _offers.RemoveAll(offer => offer.Actor == actor);
        }

        private bool MayNotTrade(ActorId actor, int listing, out string message)
        {
            TakeoverOffer? offer = _offers.Find(item => DeciderOf(item.Actor) == DeciderOf(actor) && item.Listing == listing);
            message = offer == null ? "" : offer.IsOver ? "After an offer you cannot trade these shares until " + offer.QuietUntil.Words + "." : "You cannot trade these shares while your offer is open.";
            return offer != null;
        }

        // ---- What players can do ---------------------------------------------------------------------------

        private CommandCode ApplyOffer(Person person, MakeOffer command, out string message)
        {
            if (!FindPayer(person, command.Firm, true, out BrokerAccount account, out Firm? payer, out message)) return CommandCode.NotAvailable;
            Company? company = Companies.Find(command.Company);
            if (company == null || company.State != CompanyState.Listed)
            {
                message = "That company cannot be bought.";
                return CommandCode.NotAvailable;
            }
            if (company.InCourt)
            {
                message = "Its debts are being settled until " + company.CourtUntil.Words + ". Nobody can make an offer before then.";
                return CommandCode.NotAvailable;
            }
            int listing = company.Listing;
            TakeoverOffer? open = _offers.Find(item => item.Listing == listing);
            if (open != null && (open.IsOver || open.Actor != account.Actor))
            {
                message = open.IsOver ? "The last offer has only just ended. Wait until " + open.QuietUntil.Words + "." : DeciderOf(open.Actor) == person.Actor ? "An offer is open already. Raise it with the same money." : "Somebody else has an offer open.";
                return CommandCode.NotAvailable;
            }
            long held = SharesOfGroup(person.Actor, listing);
            if (Exchange.Traders[account.Trader].SharesOf(listing) < 0)
            {
                message = "Buy back the shares you sold short first.";
                return CommandCode.NotAvailable;
            }
            if (command.Wanted <= Majority || command.Wanted > MostWanted)
            {
                message = "You can aim for more than 50% and up to 95%. The rest stays with others, so that the shares go on trading.";
                return CommandCode.OutOfRange;
            }
            long wanted = WideMath.MulDiv(company.Shares, command.Wanted.Raw, Fix.Scale) - held;
            if (wanted <= 0)
            {
                message = "You own that much already.";
                return CommandCode.OutOfRange;
            }
            long last = Exchange.Listings[listing].Last, lowest = open == null ? last : Math.Max(open.Price, open.RivalPrice) + 100;
            if (command.Price % 100 != 0 || command.Price < lowest || command.Price > last * 5)
            {
                message = open == null ? "Offer at least the last price of " + Dollars(last) + ", in whole cents, and at most five times that." : "A new offer must be higher: at least " + Dollars(lowest) + ".";
                return CommandCode.OutOfRange;
            }
            Money cost = Markets.Exchange.Cost(command.Price, wanted), fee = open == null ? cost * OfferFee : Money.Zero, free = Broker.FreeCash(account) + (open?.SetAside ?? Money.Zero) + (payer == null ? Money.Zero : Firms.CashOf(payer));
            if (cost + fee > free)
            {
                message = "That needs " + (cost + fee) + (payer == null ? " in cash at your broker" : " in cash") + (fee > Money.Zero ? ", with " + fee + " for advisers" : "") + ". " + (payer == null ? "You have " : payer.Name + " has ") + free + " free.";
                return CommandCode.NotEnoughMoney;
            }
            foreach (BrokerAccount any in Broker.Accounts)
            {
                if (DeciderOf(any.Actor) == person.Actor) foreach (PlayerOrder order in any.Orders.ToArray()) if (order.Listing == listing) Broker.Cancel(any, order.Number);
            }
            if (payer != null) SendToBroker(payer, account, cost + fee - (open?.SetAside ?? Money.Zero));
            bool friendly = command.Price >= BoardPrice(company);
            GameDate closes = Today.AddDays(friendly ? FriendlyDays : OfferDays).NextWorkday();
            bool likely = ExpectedPart(person, company, command.Price, command.Wanted) > Majority;
            if (open == null)
            {
                if (fee > Money.Zero) _ledger.Transfer(Exchange.Traders[account.Trader].Cash, OutsideAccount, fee);
                if (payer != null) Firms.CountGain(payer, -fee);
                open = new TakeoverOffer { Actor = account.Actor, Listing = listing, Began = Today, Closes = closes };
                open.RivalDay = likely && _deals.Chance(Fix.Ratio(25, 100)) ? Today.AddDays(5 + _deals.NextBelow(5)) : closes.AddDays(1);
                _offers.Add(open);
            }
            else
            {
                Broker.SetAside(account, -open.SetAside);
                bool looksAgain = open.RivalDay <= open.Closes;
                if (open.Rival >= 0)
                {
                    // One raise in two makes the rival walk away for good. The other half look at it once more.
                    looksAgain = _deals.Chance(Majority);
                    open.RivalDay = Today.AddDays(3);
                    open.Rival = -1;
                    open.RivalPrice = 0;
                }
                open.Closes = Later(open.Closes, Today.AddDays(7).NextWorkday());
                if (!looksAgain) open.RivalDay = open.Closes.AddDays(1);
            }
            open.Price = command.Price;
            open.Wanted = command.Wanted;
            open.SetAside = cost;
            open.IsBacked = friendly;
            Broker.SetAside(account, cost);
            Companies.SetOffer(company, open.Price, likely ? Fix.Min(Fix.Ratio(95, 100), command.Wanted) : Fix.Ratio(15, 100), Today);
            _companyNews.Add(new CompanyNews(listing, CompanyNewsKind.Offer, Fix.Ratio(1, 10), "An investor offers " + Dollars(open.Price) + " for each share of " + company.Settings.Name + (friendly ? ". Its board says yes" : "")));
            AnnounceCompanies();
            message = "Your offer is open until " + open.Closes.Words + ". " + cost + " is set aside." + (friendly ? " The board tells people to accept it." : " The board has not backed it.");
            return CommandCode.Accepted;
        }

        private CommandCode ApplyWithdraw(Person person, WithdrawOffer command, out string message)
        {
            Company? company = _companies?.Find(command.Company);
            TakeoverOffer? offer = company == null ? null : OfferFor(company.Listing);
            if (offer == null || DeciderOf(offer.Actor) != person.Actor)
            {
                message = "You have no offer open there.";
                return CommandCode.NotAvailable;
            }
            End(offer, company!, "");
            _companyNews.Add(new CompanyNews(offer.Listing, CompanyNewsKind.Offer, -Fix.Ratio(1, 10), "The offer for " + company!.Settings.Name + " is taken back"));
            AnnounceCompanies();
            message = "Your offer is taken back, and your money is free again. You can trade these shares from " + offer.QuietUntil.Words + ".";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyPlan(Person person, SetCompanyPlan command, out string message)
        {
            Company? company = RunBy(person, command.Company);
            if (company == null) return NotTheBoss(out message);
            string? problem = command.Plan.Problem(company.Settings);
            if (problem != null)
            {
                message = problem;
                return CommandCode.OutOfRange;
            }
            Companies.SetPlan(company, command.Plan, command.Automatic);
            message = command.Automatic ? "Its managers keep to the usual plan from next quarter." : "The new plan starts next quarter.";
            return CommandCode.Accepted;
        }

        private static CommandCode NotTheBoss(out string message)
        {
            message = "You do not run that company. You need more than half of its shares.";
            return CommandCode.NotAvailable;
        }

        /// <summary>What buyers pay for each new share.</summary>
        public long IssuePrice(Company company) => Markets.Exchange.RoundPrice(WideMath.MulDiv(Exchange.FairPrice(company.Listing), IssueDiscount.Raw, Fix.Scale));
        public GameDate MayIssueFrom(Company company) => company.LastIssue.DayNumber == 0 ? Today : company.LastIssue.AddDays(DaysBetweenIssues);

        private CommandCode ApplyIssue(Person person, IssueShares command, out string message)
        {
            Company? company = RunBy(person, command.Company);
            if (company == null) return NotTheBoss(out message);
            if (command.Part < Fix.Ratio(1, 100) || command.Part > MostNewShares)
            {
                message = "New shares can be from 1% to 20% of the ones there are.";
                return CommandCode.OutOfRange;
            }
            if (company.InCourt)
            {
                message = "Its debts are being settled until " + company.CourtUntil.Words + ". It cannot sell shares before then.";
                return CommandCode.NotAvailable;
            }
            if (Today < MayIssueFrom(company) || OfferFor(company.Listing) != null)
            {
                message = OfferFor(company.Listing) != null ? "Not while an offer for the company is open." : "The company can sell new shares again from " + MayIssueFrom(company).Words + ".";
                return CommandCode.NotAvailable;
            }
            long shares = Math.Max(1, WideMath.MulDiv(company.Shares, command.Part.Raw, Fix.Scale)), price = IssuePrice(company);
            Money raised = Markets.Exchange.Cost(price, shares);
            Exchange.Issue(company.Listing, Tycoon.Sim.Actors.TraderCrowd.Public, shares);
            Companies.RecordIssue(company, shares, raised, Today);
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Offer, -Fix.Ratio(3, 100), company.Settings.Name + " sells new shares for " + raised));
            AnnounceCompanies();
            message = company.Settings.Name + " sold " + Count(shares, company.Listing) + " for " + raised + ". You now own " + Percent(PartOf(person.Actor, company).RoundTo(Fix.Ratio(1, 1000))) + ".";
            return CommandCode.Accepted;
        }

        /// <summary>Between two splits decided by a boss there must be this many days.</summary>
        private const int DaysBetweenSplits = 90;

        /// <summary>Into how many parts a boss can split a share, or how many can become one.</summary>
        public static readonly IReadOnlyList<int> SplitParts = new[] { 2, 3, 5, 10, 20 };

        /// <summary>What a share costs after a split, or after several became one.</summary>
        public static long PriceAfter(long price, int parts, bool merge) => merge ? checked(price * parts) : price / parts;

        /// <summary>A company needs at least this many shares, so that people can trade them.</summary>
        private const long FewestShares = 100_000;

        /// <summary>Why a boss cannot do this, or nothing.</summary>
        public string WhyNoSplit(Company company, int parts, bool merge)
        {
            if (company.InCourt) return "Its debts are being settled until " + company.CourtUntil.Words + ". The number of its shares cannot change before then.";
            if (OfferFor(company.Listing) != null) return "Not while an offer for the company is open.";
            GameDate from = MaySplitFrom(company);
            if (from > Today) return "The company can do this again from " + from.Words + ".";
            long after = PriceAfter(Exchange.Listings[company.Listing].Last, parts, merge);
            if (!merge && (after < MergeSharesBelow || company.Shares > Markets.Exchange.MostShares / parts)) return "A share would cost less than " + Dollars(MergeSharesBelow) + ". That is too cheap for the exchange.";
            if (merge && (after >= NeverSplitBelow / 2 || company.Shares / parts < FewestShares)) return "There would be too few shares left for people to trade.";
            return "";
        }

        /// <summary>From when a boss may split the shares again. The log of what was decided knows when that was last done.</summary>
        public GameDate MaySplitFrom(Company company)
        {
            for (int i = _log.Count - 1; i >= 0 && _clock.Tick - _log[i].Tick < DaysBetweenSplits * (long)GameClock.TicksPerDay; i--)
            {
                if (_log[i].Code == CommandCode.Accepted && _log[i].Command is SplitShares last && last.Company == company.Settings.Id)
                    return Today.AddDays((int)(DaysBetweenSplits - (_clock.Tick - _log[i].Tick) / GameClock.TicksPerDay));
            }
            return Today;
        }

        private CommandCode ApplySplit(Person person, SplitShares command, out string message)
        {
            Company? company = RunBy(person, command.Company);
            if (company == null) return NotTheBoss(out message);
            bool known = false;
            foreach (int parts in SplitParts) known |= parts == command.Parts;
            if (!known)
            {
                message = "A share can become 2, 3, 5, 10 or 20, or as many can become one.";
                return CommandCode.OutOfRange;
            }
            message = WhyNoSplit(company, command.Parts, command.Merge);
            if (message.Length > 0) return CommandCode.NotAvailable;
            if (command.Merge) MergeShares(company, command.Parts);
            else SplitShares(company, command.Parts);
            AnnounceCompanies();
            ReactToNews();
            HandleBrokerEvents();
            message = (command.Merge ? "Every " + command.Parts + " shares of " + company.Settings.Name + " are now one" : "Every share of " + company.Settings.Name + " is now " + command.Parts) + ", for about " + Dollars(Exchange.Listings[company.Listing].Last) + " each.";
            return CommandCode.Accepted;
        }
    }
}
