using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about the Central Bank and about companies that could not pay. Never changes the world.</summary>
    internal static class ReserveReader
    {
        public static ReserveView All(GameWorld world)
        {
            Reserve bank = world.Reserve;
            var view = new ReserveView
            {
                BaseRate = world.Macro.BaseRate, LendsAt = world.CompanyLoanRate, Made = world.MoneySupply, Bonds = bank.Bonds, BondsPart = Fix.Ratio(bank.Bonds.Cents / 100, world.Macro.AnnualGdp.Cents / 100), Goal = bank.Goal,
                Lent = bank.LoansLeft(), SharesCost = bank.SharesCost(), Losses = bank.Losses, ToGovernment = bank.PaidToGovernment,
            };
            foreach (ReserveLoan loan in bank.Loans)
            {
                Firm? firm = loan.Kind == BorrowerKind.Firm ? world.Firms.Find((int)loan.Borrower) : null;
                view.Loans.Add(new ReserveLoanView
                {
                    Number = loan.Number, Kind = loan.Kind, Borrower = loan.Borrower, Name = loan.Name, Began = loan.Began, Lent = loan.Lent, Left = loan.Left, Rate = loan.Rate, IsRescue = loan.IsRescue, Lot = loan.Lot,
                    Mine = loan.Kind == BorrowerKind.Bank ? world.Banks.Find((int)loan.Borrower)?.Owner == world.Player : firm != null ? firm.Owner == world.Player : loan.Kind == BorrowerKind.Person && loan.Borrower == world.Player.Value,
                    CompanyId = loan.Kind == BorrowerKind.Company ? world.IdOf((int)loan.Borrower) : "",
                });
            }
            foreach (ReserveStake stake in bank.Stakes)
            {
                if (stake.Bank != 0)
                {
                    Bank? saved = world.Banks.Find(stake.Bank);
                    if (saved != null) view.Stakes.Add(new ReserveStakeView { Bank = saved.Number, Name = saved.Name, Part = Fix.One - saved.OwnerPart, Cost = stake.Cost, Worth = world.Banks.BuyBackPrice(saved), Since = stake.Since });
                    continue;
                }
                Company? company = world.Companies.At(stake.Listing);
                if (company == null) continue;
                long held = world.Exchange.Traders[bank.Trader].SharesOf(stake.Listing);
                view.Stakes.Add(new ReserveStakeView { CompanyId = company.Settings.Id, Name = company.Settings.Name, Part = world.ReservePartOf(company), Cost = stake.Cost, Worth = Exchange.Cost(world.Exchange.Listings[stake.Listing].Last, held), Since = stake.Since });
            }
            for (int i = bank.Notices.Count - 1; i >= 0; i--) view.Notices.Add(bank.Notices[i]);
            for (int i = bank.Cases.Count - 1; i >= 0; i--) view.Cases.Add(One(world, bank.Cases[i]));
            return view;
        }

        public static CaseView? Case(GameWorld world, int number)
        {
            CourtCase? found = world.Reserve.Cases.Find(item => item.Number == number);
            return found == null ? null : One(world, found);
        }

        private static CaseView One(GameWorld world, CourtCase item) => new CaseView
        {
            Case = item, CompanyId = world.IdOf(item.Listing), Name = world.NameOf(item.Listing), MyShares = world.PlayerBroker == null ? 0 : world.Broker.SharesOf(world.PlayerBroker, item.Listing),
        };

        /// <summary>Null if the business is not the player's.</summary>
        public static ReserveOfferView? ForFirm(GameWorld world, int number)
        {
            Firm? firm = world.HasFirms ? world.Firms.Find(number) : null;
            if (firm == null || firm.Owner != world.Player) return null;
            CreditOffer offer = world.ReserveOfferFor(firm);
            return new ReserveOfferView { Name = firm.Name, Refusal = offer.Refusal, Most = offer.Most, Rate = offer.Rate, Months = FirmEngine.EmergencyMonths, Owed = firm.Emergency, Payment = Money.Min(firm.Emergency, firm.EmergencyPayment) };
        }

        /// <summary>Null if the lot is not the player's.</summary>
        public static ReserveOfferView? ForLot(GameWorld world, int number)
        {
            Holding? holding = world.HasEstate ? world.Estate.Find(number) : null;
            if (holding == null || holding.Owner != world.Player) return null;
            CreditOffer offer = world.ReserveOfferFor(world.PlayerPerson, holding);
            return new ReserveOfferView { Name = world.AddressOf(holding), Refusal = offer.Refusal, Most = offer.Most, Rate = offer.Rate, Months = GameWorld.ReserveYears * 12 };
        }
    }
}
