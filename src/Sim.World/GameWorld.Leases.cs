using System;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Companies in buildings: listed companies that sell and rent back, and an owner's own businesses and stores.</summary>
    public sealed partial class GameWorld
    {
        private static readonly Fix OfferChance = Fix.Ratio(55, 100);
        private static readonly Money LargestLeaseback = Money.FromUnits(250_000_000);

        // ---- Listed companies ------------------------------------------------------------------------------

        /// <summary>Once a month a company may look for somebody to buy the building it works in. Those short of money do it more often.</summary>
        private void StepLeases()
        {
            if (_estate == null || _companies == null || Hour != GoodsHour || Today.Day != 1) return;
            if (Today.Month == 1) _companies.RaiseLeases(Estate.LeaseStep);
            Rng rng = Rng.ForStream(Seed, "leaseback:" + Today.DayNumber);
            if (!rng.Chance(Fix.Min(Fix.Ratio(95, 100), OfferChance * _companies.SpreadLevel))) return;
            Company? pick = null;
            for (int left = 12; left > 0; left--)
            {
                Company company = _companies.Companies[(int)rng.NextBelow(_companies.Companies.Count)];
                if (company.State != CompanyState.Listed || company.InCourt || company.Rating >= CreditRating.CC || company.Leases * Fix.FromInt(40) > company.Property) continue;
                pick = company;
                if (company.Rating >= CreditRating.BB) break;
            }
            if (pick == null) return;
            Fix extra = pick.Rating < CreditRating.BB ? Fix.Zero : Fix.Ratio((pick.Rating - CreditRating.BBB) * 12, 1_000) * _companies.SpreadLevel;
            Estate.OfferLeaseback(pick.Listing, pick.Settings.Name, extra, Money.Min(pick.Property * Fix.Ratio(1, 5), LargestLeaseback * _macro.PriceLevel), lot => JobOn(lot) != null || IsKnownOwner(lot));
        }

        private string BeginLease(Holding holding, Leaseback deal)
        {
            Estate.BeginLease(holding, deal);
            if (_companies?.At(deal.Tenant) is Company tenant) _companies.SellAndLeaseBack(tenant, deal.Price, deal.Rent);
            return deal.Name + " stays as your tenant until " + holding.LeaseUntil.Words + " and pays " + deal.Rent + " a year and all costs.";
        }

        private void LoseTenant(EstateEvent item)
        {
            int listing = (int)item.Tax.Cents;
            Company? tenant = _companies?.At(listing);
            if (tenant != null) _companies!.EndLease(tenant, item.Costs, item.Amount);
            TellAbout(item.Lot, NoticeKind.Info, "The lease at " + AddressOf(item.Lot) + " ran out, and " + (tenant?.Settings.Name ?? "the company") + " moved out. Look for new tenants or use the building yourself.");
        }

        /// <summary>A company that is bought keeps its buildings under a new name. One that failed leaves them empty.</summary>
        private void MoveTenant(Company gone, Company? buyer)
        {
            if (_estate == null) return;
            foreach (Holding holding in _estate.Holdings)
            {
                if (holding.Tenant != gone.Listing || holding.Owner == null) continue;
                TellAbout(holding, buyer == null ? NoticeKind.Urgent : NoticeKind.Info, buyer == null ? gone.Settings.Name + " is bankrupt and has left " + AddressOf(holding) + ". Nobody pays rent there now." : buyer.Settings.Name + " bought " + gone.Settings.Name + " and takes over the lease at " + AddressOf(holding) + ".");
            }
            _estate.MoveTenant(gone.Listing, buyer?.Listing ?? -1, buyer?.Settings.Name ?? "");
        }

        // ---- Own businesses and goods ----------------------------------------------------------------------

        /// <summary>
        /// A business in its owner's building pays its usual rent to the owner. A building that is worth more rent than the
        /// business pays brings no more than that.
        /// </summary>
        private Money RentFromOwn(Holding holding)
        {
            Firm? firm = _firms?.Find(holding.UsedBy);
            if (firm == null || firm.Owner != holding.Owner)
            {
                Estate.UseFor(holding, 0);
                return Money.Zero;
            }
            Money left = Firms.MonthlyRent(firm);
            foreach (Holding other in Estate.Holdings)
            {
                if (other == holding) break;
                if (other.UsedBy == holding.UsedBy && other.Owner == holding.Owner) left -= Estate.FullRent(other);
            }
            return Money.Max(Money.Zero, Money.Min(left, Estate.FullRent(holding)));
        }

        private LifeOutcome Use(Person person, Holding holding, int use, string address, out string message)
        {
            BuildingKind? kind = Estate.KindOf(holding);
            if (kind == null) return No("There is no building to use.", out message);
            if (holding.Tenant >= 0) return No(holding.TenantName + " leases the whole building until " + holding.LeaseUntil.Words + ".", out message);
            if (holding.UsedBy == use) return No("Nothing changes.", out message);
            if (IsWorkedOn(holding.Lot)) return No("Builders are at work there.", out message);
            if (holding.HasOffice) return No("Your own office is there. Move it first.", out message);
            if (holding.UsedBy == 0 && holding.Let > 0) return No("There are still tenants. Stop looking for new ones and wait until they leave.", out message);
            if (use == Estate.ForStorage && Map.IsAbroad(Estate.CityOf(holding.Lot))) return No("Your goods are stored at home.", out message);
            string space = Estate.Map.Uses[kind.Use].Id;
            if (use == 0)
            {
                Estate.UseFor(holding, 0);
                message = address + " is empty now.";
                return LifeOutcome.Done;
            }
            if (use == Estate.ForStorage)
            {
                if (space != "industry") return No("Only a warehouse or a hall can store goods.", out message);
                Estate.UseFor(holding, use);
                message = "Your goods in this region now lie at " + address + " without a storage fee, up to " + (long)holding.Area * Estate.KilogramsPerFoot / 1_000 + " tonnes.";
                return LifeOutcome.Done;
            }
            Firm? firm = _firms?.Find(use);
            if (firm == null || firm.Owner != person.Actor) return No("You do not own that business.", out message);
            if (!IsNear(firm, holding.Lot)) return No(firm.Name + " works " + (firm.IsAbroad || Map.IsAbroad(Estate.CityOf(holding.Lot)) ? "in another country." : "in another region."), out message);
            if (firm.Kind.Space != space) return No(firm.Name + " cannot work in this kind of building.", out message);
            Estate.UseFor(holding, use);
            message = firm.Name + " moves to " + address + " and pays its rent to you.";
            return LifeOutcome.Done;
        }
    }
}
