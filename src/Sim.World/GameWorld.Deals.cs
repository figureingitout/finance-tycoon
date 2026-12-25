using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Companies that leave the exchange, because they fail or because somebody buys the whole company.</summary>
    public sealed partial class GameWorld
    {
        private const int DaysToEnd = 7, DaysToPay = 28;

        /// <summary>How often a small company is bought in a year.</summary>
        private static readonly Fix BuyoutsPerYear = Fix.Ratio(25, 1000);

        private Rng _deals = null!;

        private void OpenDeals()
        {
            _deals = Rng.ForStream(Seed, "deals");
            OpenLaunches();
        }

        private void SyncDeals(StateSync s)
        {
            // A game saved before companies could be bought starts with none under way.
            if (!s.Value("open", true))
            {
                OpenDeals();
                return;
            }
            _deals ??= Rng.ForStream(Seed, "deals");
            _deals.Sync(s);
            SyncLaunches(s);
        }

        /// <summary>A smaller company that cannot pay its lenders is bankrupt. Its shares trade for a last week.</summary>
        private void BeginToFail(Company company)
        {
            GameDate ends = Today.AddDays(DaysToEnd).NextWorkday();
            Companies.BeginToFail(company, ends);
            _assets?.DropCompany(company.Listing);
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Failing, -Fix.One));
            if (PlayerHolds(company.Listing))
                Tell(Player, NoticeKind.Urgent, company.Settings.Name + " is bankrupt. Its shares can be sold until " + ends.Words + ". After that they are worth nothing.", NoticeTopic.Orders, Money.Zero, company.Listing);
        }

        private bool PlayerHolds(int listing) => PlayerBroker != null && Broker.SharesOf(PlayerBroker, listing) != 0;

        /// <summary>Now and then a large company buys a small one in the same line of business, for clearly more than its price.</summary>
        private void StepBuyouts()
        {
            Fix chance = BuyoutsPerYear * Fix.Ratio(1, 252);
            foreach (Company company in Companies.Companies)
            {
                if (!_deals.Chance(chance) || !CanBeBought(company)) continue;
                Company? buyer = BuyerFor(company);
                if (buyer == null) continue;
                Fix extra = Fix.Ratio(20 + _deals.NextBelow(31), 100);
                long price = Markets.Exchange.RoundPrice(WideMath.MulDiv(Exchange.Listings[company.Listing].Last, (Fix.One + extra).Raw, Fix.Scale));
                GameDate ends = Today.AddDays(DaysToPay).NextWorkday();
                Companies.BeginToBeBought(company, buyer, price, ends, Today);
                _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.BeingBought, extra));
                if (PlayerHolds(company.Listing))
                    Tell(Player, NoticeKind.Info, buyer.Settings.Name + " is buying " + company.Settings.Name + ". Everyone who owns its shares gets " + Money.FromCents(price / 100) + " for each one on " + ends.Words + ".", NoticeTopic.Orders, Money.Zero, company.Listing);
            }
        }

        private bool CanBeBought(Company company) =>
            company.State == CompanyState.Listed && company.Boss < 0 && company.OfferPrice == 0 && Companies.IsSmall(company) && !company.IsHot && !(_assets?.HasBonds(company.Listing) ?? false);

        /// <summary>A company at least eight times as large. One in the same sector if there is one, picked at random.</summary>
        private Company? BuyerFor(Company company)
        {
            var close = new List<Company>();
            var any = new List<Company>();
            Money worth = Markets.Exchange.Cost(company.Value, company.Shares);
            foreach (Company other in Companies.Companies)
            {
                if (other.State != CompanyState.Listed || other.Rating > CreditRating.BBB || Markets.Exchange.Cost(other.Value, other.Shares) < worth * Fix.FromInt(8)) continue;
                any.Add(other);
                if (other.Settings.Sector == company.Settings.Sector) close.Add(other);
            }
            List<Company> from = close.Count > 0 ? close : any;
            return from.Count == 0 ? null : from[(int)_deals.NextBelow(from.Count)];
        }

        private static bool IsTaken(string word, CompanySettings by) => by.Id == word || by.Ticker == word;

        /// <summary>After the close: shares whose time is up are gone, and holders get what they are due.</summary>
        private void EndShares()
        {
            for (int i = Companies.Companies.Count - 1; i >= 0; i--)
            {
                Company company = Companies.Companies[i];
                if (Today < company.Ends) continue;
                if (company.State == CompanyState.Failing) EndShares(company, CompanyState.Failed, 0, OutsideAccount);
                else if (company.State == CompanyState.BeingBought)
                {
                    Company buyer = Companies.At(company.Buyer)!;
                    bool pays = buyer.State == CompanyState.Listed;
                    if (pays) Companies.TakeIn(buyer, company, Markets.Exchange.Cost(company.PaidPerShare, company.Shares));
                    EndShares(company, CompanyState.Bought, company.PaidPerShare, pays ? buyer.Account : OutsideAccount);
                }
            }
        }

        /// <summary>Everyone who holds a share is paid, everyone who is short pays, and the listing ends.</summary>
        private void EndShares(Company company, CompanyState why, long perShare, AccountId payer)
        {
            int listing = company.Listing;
            HandleBrokerEvents();
            Exchange.Redeem(listing, payer, perShare, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, true));
            Broker.DropOrders(listing);
            Exchange.ShortenHistory(listing);
            HandleBrokerEvents();
            Companies.Leave(company, why, Today);
            _assets?.DropCompany(listing);
            MoveTenant(company, why == CompanyState.Bought ? Companies.At(company.Buyer) : null);
            if (why == CompanyState.Failed) _companyNews.Add(new CompanyNews(listing, CompanyNewsKind.Failed, -Fix.One));
        }
    }
}
