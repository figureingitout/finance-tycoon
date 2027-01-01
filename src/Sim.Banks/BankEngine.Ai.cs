using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Banks
{
    /// <summary>Banks that the game runs: how they begin, and how they and managers change a plan each quarter.</summary>
    public sealed partial class BankEngine
    {
        private Fix Between(int low, int high) => Fix.Ratio(low + _rng.NextBelow(high - low + 1), 100);

        /// <summary>The banks that are there on the first day.</summary>
        public void OpenAll(GameDate today, Func<ListedBank, string> nameOf)
        {
            foreach (ListedBank listed in _settings.Listed)
            {
                Bank bank = NewBank(nameOf(listed), _settings.FindSize(listed.Size)!, -1, today);
                bank.Company = listed.Company;
                bank.Appetite = Fix.Ratio(35, 100);
                Fill(bank, listed.Branches, today);
            }
            for (int i = _settings.Sizes.Count - 1; i >= 0; i--)
            {
                BankSize size = _settings.Sizes[i];
                for (int n = 0; n < size.Count; n++) Fill(NewFamilyBank(size, today), size.FewestBranches + (int)_rng.NextBelow(size.MostAtStart - size.FewestBranches + 1), today);
            }
        }

        /// <summary>The company behind a listed bank no longer exists.</summary>
        public void LeaveCompany(Bank bank, GameDate today)
        {
            bank.Company = "";
            bank.Family = _settings.People[(int)_rng.NextBelow(_settings.People.Count)];
            bank.TalksFrom = today.AddDays(180);
            bank.Note(today, "The company behind the bank is gone, and the bank has a new owner.");
        }

        public void NameAfter(Bank bank, string name) => bank.Name = name;

        private Bank NewFamilyBank(BankSize size, GameDate today)
        {
            int region = -1;
            if (size.OneRegion)
            {
                long roll = _rng.NextBelow(Fix.Scale);
                region = 0;
                while (region < _settings.Regions.Count - 1 && (roll -= _settings.RegionShares[region].Raw) >= 0) region++;
            }
            Bank bank = NewBank(NewName(), size, region, today);
            bank.Family = _settings.People[(int)_rng.NextBelow(_settings.People.Count)];
            bank.Appetite = Between(10, 95);
            SetManager(bank, 1 + (int)_rng.NextBelow(3));
            return bank;
        }

        private string NewName()
        {
            string name = "";
            for (int i = 0; i < 200; i++)
            {
                name = _settings.Fronts[(int)_rng.NextBelow(_settings.Fronts.Count)] + _settings.Backs[(int)_rng.NextBelow(_settings.Backs.Count)];
                string start = name + " ";
                if (!_banks.Exists(bank => bank.Name.StartsWith(start, StringComparison.Ordinal)) && !_world.IsNameTaken(name) && !_world.IsNameTaken(name + " Bank")) return name + " Bank";
            }
            return name + " Bank " + _lastNumber;
        }

        /// <summary>Gives a bank the books of one that has been around for long.</summary>
        private void Fill(Bank bank, int branches, GameDate today)
        {
            bank.Control = PlanControl.Manager;
            bank.Branches = branches;
            bank.Known = Fix.Ratio(90, 100);
            bank.Property = BranchPriceFor(bank.Size) * Fix.FromInt(branches);
            bank.NextExam = today.AddDays(30 + _rng.NextBelow(335));
            BankPlan plan = Temper(bank);
            bank.Plan = plan;
            Money deposits = DepositsWanted(bank, plan);
            Fix part = UninsuredPart(bank, plan);
            bank.Uninsured = deposits * part;
            bank.Insured = deposits - bank.Uninsured;
            Money all = deposits * Between(110, 112), lend = all * plan.Lend, lent = Money.Zero;
            foreach (LoanTerms terms in _settings.Loans)
            {
                Money amount = Money.Min(lend * Fix.Ratio(plan.ShareOf(terms.Kind), 100), LoansWanted(bank, plan, terms.Kind));
                bank.Of(terms.Kind).Add(amount, NewRate(plan, terms.Kind) - (terms.IsFixed ? Fix.Zero : _macro.BaseRate) - (terms.IsLong ? Fix.Ratio(6, 1000) : Fix.Zero), NewLoss(plan, terms.Kind));
                lent += amount;
            }
            Money cash = deposits * plan.Cash;

            // What is not in loans, cash and buildings is in bonds bought over the last years, a little below today's rates.
            bank.BondYears = Fix.FromInt(plan.BondYears);
            bank.BondRate = BondYield(bank.BondYears) - Fix.Ratio(3, 1000);
            Fix goal = Rules.Lowest + Rules.Buffer + Cushion(bank.Appetite);
            bank.Bonds = Money.Max(deposits * Fix.Ratio(3, 100), deposits - lent - cash - bank.Property);
            Take(bank, cash);
            Money capital = Money.Max(RiskAssets(bank) * goal, bank.Size.Capital);
            Money more = deposits + capital - AssetsOf(bank);
            if (more > Money.Zero) bank.Bonds += more;
            else
            {
                Fix keep = Fix.One + Fix.Ratio(more.Cents, lent.Cents);
                foreach (LoanBook book in bank.Loans) book.Balance *= keep;
            }
        }

        /// <summary>Capital that this bank likes to have above what it needs.</summary>
        private static Fix Cushion(Fix appetite) => Fix.Ratio(38, 1000) - appetite * Fix.Ratio(29, 1000);

        /// <summary>The plan that suits the people who run it. Bold ones lend more, to weaker borrowers, and keep less in cash.</summary>
        private BankPlan Temper(Bank bank) => Temper(bank, bank.Appetite, bank.Style);
        private static BankPlan Temper(Bank bank, Fix bold, BankStyle style)
        {
            BankPlan plan = BankPlan.Usual;
            plan.LowestBand = bold > Fix.Ratio(93, 100) ? 1 : bold > Fix.Ratio(75, 100) ? 2 : bold < Fix.Ratio(25, 100) ? 4 : 3;
            plan.Lend = Fix.Ratio(60, 100) + bold * Fix.Ratio(18, 100);
            plan.Cash = Fix.Ratio(13, 100) - bold * Fix.Ratio(5, 100);
            plan.BondYears = 3 + (int)(bold.Raw * 6 / Fix.Scale);
            plan.DepositExtra = (bold - Half) * Hundredth;
            plan.Mortgage = 50 - (int)(bold.Raw * 20 / Fix.Scale);
            plan.Personal = 8 + (int)(bold.Raw * 10 / Fix.Scale);
            plan.Margin = 2 + (int)(bold.Raw * 3 / Fix.Scale);
            plan.Business = 100 - plan.Mortgage - plan.Personal - plan.Margin;
            plan.Controls = Fix.Ratio(120, 100) - bold * Fix.Ratio(35, 100);
            plan.Payout = Fix.Ratio(40, 100);

            // Who chooses to be aggressive also asks for higher rates, and pays for the risk in the bad years.
            if (style == BankStyle.Aggressive) plan.MortgageExtra = plan.PersonalExtra = plan.BusinessExtra = plan.MarginExtra = Hundredth * Half;
            if (style != BankStyle.Own) plan.Controls = Fix.Clamp(ControlsToPass(bank, plan), plan.Controls, Fix.FromInt(2));
            return plan;
        }

        /// <summary>What a manager does at the start of a quarter.</summary>
        private void Adjust(Bank bank, GameDate today)
        {
            bank.Plan = Improve(bank);
            bank.Control = PlanControl.Manager;
            Fix spare = RatioOf(bank) - NeededBy(bank);
            int more = BranchesWanted(bank, spare, today);
            if (more > 0)
            {
                Money price = BranchPriceFor(bank.Size) * Fix.FromInt(more), start = price * Fix.Ratio(1, 5);
                GetCash(bank, price + start);
                Grow(bank, more, price, start);
            }
            if (bank.Owner == null && !bank.IsListed) LendToFamily(bank, spare);
        }

        /// <summary>The same as <see cref="Adjust"/>, but only on paper.</summary>
        private void Suggest(Bank bank, GameDate today)
        {
            bank.Idea = Improve(bank);
            bank.IdeaBranches = BranchesWanted(bank, RatioOf(bank) - NeededBy(bank), today);
            bank.HasIdea = bank.IdeaBranches > 0 || !bank.Idea.Same(bank.Plan);
            if (bank.HasIdea) Tell(bank, (bank.RunByOwner ? "Your staff want" : bank.Manager + " wants") + " to change the plan of " + bank.Name + ". Nothing changes without your yes.");
        }

        /// <summary>How many branches to add: a few while there is capital for them and people know the bank.</summary>
        private int BranchesWanted(Bank bank, Fix spare, GameDate today)
        {
            Fix goal = Cushion(bank.Appetite);
            int more = Math.Min(Math.Max(1, bank.Branches * 2 / 100), bank.Size.MostBranches - bank.Branches);
            Money price = BranchPriceFor(bank.Size) * Fix.FromInt(more), start = price * Fix.Ratio(1, 5);
            return more > 0 && bank.Stage == BankStage.Sound && spare > goal * Fix.Ratio(12, 10) && bank.Known > Fix.Ratio(80, 100) && !_macro.InRecession && (spare > goal * Fix.FromInt(4) ? Liquid(bank) : CashOf(bank)) - ReservesNeeded(bank) > (price + start) * Fix.FromInt(2) && today >= bank.StoppedUntil ? more : 0;
        }

        private BankPlan Improve(Bank bank) => Improve(bank, bank.Appetite, bank.Style);
        private BankPlan Improve(Bank bank, Fix appetite, BankStyle style)
        {
            BankPlan was = bank.Plan, plan = Temper(bank, appetite, style);
            Fix spare = RatioOf(bank) - NeededBy(bank), goal = Cushion(appetite);
            if (_macro.InRecession)
            {
                plan.Lend -= Fix.Ratio(6, 100);
                if (appetite < Fix.Ratio(70, 100)) plan.LowestBand = Math.Min(5, plan.LowestBand + 1);
            }

            // The best managers buy no long bonds while rates are low, as those lose most when rates rise again.
            if (bank.Skill > Fix.Ratio(70, 100) && _macro.Yield10Year < Fix.Ratio(35, 1000)) plan.BondYears = Math.Min(plan.BondYears, 2);

            // Too little to lend: pay savers more. Far more than people want to borrow: pay less.
            Fix step = Fix.Ratio(5, 10_000), bonds = Ratio(bank.Bonds, bank.Deposits);
            Fix extra = was.DepositExtra + (bonds < Fix.Ratio(12, 100) ? step : bonds > Fix.Ratio(35, 100) ? -step : Fix.Zero);
            plan.DepositExtra = bank.Trust < Fix.Ratio(75, 100) ? Fix.Max(extra, Hundredth) : Fix.Clamp(extra, -Hundredth, plan.DepositExtra + Fix.Ratio(5, 1000));
            plan.Payout = spare < goal * Half ? Fix.Zero : spare < goal ? Fix.Ratio(30, 100) : spare < goal * Fix.FromInt(2) ? Fix.Ratio(60, 100) : Fix.One;
            if (spare < Fix.Zero) plan.Lend -= Fix.Ratio(10, 100);
            return plan;
        }

        /// <summary>Some families also borrow from their own bank, under the same rules as everybody.</summary>
        private void LendToFamily(Bank bank, Fix spare)
        {
            if (bank.Appetite < Fix.Ratio(55, 100) || spare < Hundredth || WhyNoOwnerLoan(bank) != null) return;
            Money amount = Money.Min(MostToOwner(bank) * Fix.Ratio(25, 100), Money.Max(Money.Zero, CapitalOf(bank) * (bank.Appetite * Fix.Ratio(20, 100)) - bank.OwnerLoans));
            amount = Money.Min(amount, CashOf(bank) - ReservesNeeded(bank));
            if (amount <= Money.Zero) return;
            Give(bank, amount);
            bank.OwnerRate = _macro.BaseRate + Fix.Ratio(5, 100);
            bank.OwnerLoans += amount;
        }

        private void StepFamilyLoans(Bank bank, ref Money cashIn)
        {
            if (bank.Owner != null || bank.OwnerLoans <= Money.Zero) return;
            bool stops = _rng.Chance(Fix.Ratio(_macro.InRecession ? 8 : 1, 1000));
            if (stops)
            {
                Money lost = bank.OwnerLoans * Half;
                bank.OwnerLoans -= lost;
                bank.Current.Losses += lost;
                return;
            }
            Money interest = bank.OwnerLoans * (bank.OwnerRate * Twelfth), back = Money.FromCents(bank.OwnerLoans.Cents / 60);
            bank.OwnerLoans -= back;
            bank.Current.Interest += interest;
            bank.Current.Aside += AboveUsual(interest, bank.OwnerRate);
            cashIn += interest + back;
        }

        /// <summary>When banks fail or are bought, new ones open after a while.</summary>
        private void OpenNew(GameDate today)
        {
            foreach (BankSize size in _settings.Sizes)
            {
                int there = 0;
                foreach (Bank bank in _banks) if (bank.Owner == null && !bank.IsListed && bank.Size == size) there++;
                if (there >= size.Count || !_rng.Chance(Fix.Ratio(1, 10))) continue;
                Bank made = NewFamilyBank(size, today);
                Money capital = size.Capital * (Scale * Between(150, 300));
                Take(made, capital);
                made.Current.PaidIn = capital;
                made.Plan = Temper(made);
                made.Control = PlanControl.Manager;
                int branches = size.FewestBranches;
                Money price = Money.Min(BranchPriceFor(size) * Fix.FromInt(branches), capital * Fix.Ratio(50, 100));
                made.Known = Half; // Its founders come from other banks and bring customers along.
                Give(made, price);
                made.Property = price;
                made.Branches = branches;
                Announce(made, made.Name + " opens its doors.");
            }
        }
    }
}
