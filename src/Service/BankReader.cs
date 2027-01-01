using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about banks. Never changes the world.</summary>
    internal static class BankReader
    {
        public static BanksView All(GameWorld world)
        {
            var view = new BanksView { Exists = world.HasBanks, Today = world.Today };
            if (!world.HasBanks) return view;
            BankEngine banks = world.Banks;
            foreach (Bank bank in banks.Banks)
            {
                (bank.Owner == world.Player ? view.Mine : view.Others).Add(Quote(world, bank));
                view.AllDeposits += bank.Deposits;
            }
            view.Others.Sort((a, b) => a.Deposits != b.Deposits ? b.Deposits.CompareTo(a.Deposits) : a.Number.CompareTo(b.Number));
            view.Lowest = banks.Rules.Lowest;
            view.Buffer = banks.Rules.Buffer;
            view.Reserves = banks.Rules.Reserves;
            view.InsuredLimit = banks.Rules.InsuredLimit;
            view.OwnerWeight = banks.Settings.OwnerWeight;
            view.Worry = banks.Worry;
            view.InsuranceFund = banks.InsuranceFund;
            view.DepositRate = banks.MarketDepositRate;
            view.Waiting = Waiting(world);
            for (int i = banks.Failures.Count - 1; i >= 0; i--) view.Failures.Add(banks.Failures[i]);
            return view;
        }

        private static BankApplicationView? Waiting(GameWorld world)
        {
            BankEngine banks = world.Banks;
            BankApplication? item = banks.Applications.Find(other => other.Person == world.Player);
            if (item == null) return null;
            BankSize size = banks.Settings.FindSize(item.Size)!;
            Bank? bank = banks.Find(item.Bank);
            Money needed = item.Ask == BankAsk.Open ? item.Money + banks.SetupFor(size) : item.Ask == BankAsk.Buy && bank != null ? item.Money + banks.CushionFor(bank, world.BankPointsOf(world.PlayerPerson)) : Money.Zero;
            return new BankApplicationView { Ask = item.Ask, Name = item.Name, Size = size.Name, Needed = needed, Answer = item.Answer, WaitsForMoney = item.WaitsForMoney };
        }

        private static string RegionOf(GameWorld world, Bank bank) => bank.Region < 0 ? "whole country" : world.Banks.Settings.Regions[bank.Region];

        private static BankQuote Quote(GameWorld world, Bank bank)
        {
            BankEngine banks = world.Banks;
            bool mine = bank.Owner == world.Player;
            return new BankQuote
            {
                Number = bank.Number, Name = bank.Name, Size = bank.Size.Name, Region = RegionOf(world, bank), Mine = mine, CompanyId = bank.Company, Owner = mine ? "You" : bank.Owner is ActorId owner ? world.Actors.NameOf(owner) : bank.IsListed ? bank.Name : bank.Family,
                Wanted = banks.WantedFor(bank), Worth = banks.ValueOf(bank) * bank.OwnerPart, Deposits = bank.Deposits, Branches = bank.Branches, Ratio = banks.RatioOf(bank), Needed = banks.NeededBy(bank), Stage = bank.Stage, Trust = bank.Trust, Asks = mine && bank.HasIdea && bank.Stage != BankStage.Managed, IsRun = bank.Trust < BankEngine.RunBelow,
                LastProfit = bank.Reports.Count == 0 ? Money.Zero : bank.Reports[bank.Reports.Count - 1].Profit, YearProfit = bank.LastYear(report => report.Profit),
            };
        }

        private static BankSizeView Size(BankEngine banks, BankSize size, int points) => new BankSizeView
        {
            Id = size.Id, Name = size.Name, About = size.About, Capital = banks.CapitalFor(size, points), Fee = banks.FeeFor(size), Setup = banks.SetupFor(size), BranchPrice = banks.BranchPriceFor(size),
            BranchDeposits = banks.ReachOf(size), ReviewDays = size.ReviewDays, MostBranches = size.MostBranches, OneRegion = size.OneRegion,
        };

        /// <summary>Null if there is no such bank.</summary>
        public static BankView? One(GameWorld world, int number)
        {
            Bank? bank = world.HasBanks ? world.Banks.Find(number) : null;
            if (bank == null) return null;
            BankEngine banks = world.Banks;
            (Money bonds, Money interest) = banks.IfRatesRise(bank, Fix.Ratio(2, 100));
            int points = world.BankPointsOf(world.PlayerPerson), place = banks.Settings.PlaceOf(bank.Size);
            Money wanted = banks.WantedFor(bank);
            var view = new BankView
            {
                Quote = Quote(world, bank), Today = world.Today,
                Cash = banks.CashOf(bank), Bonds = bank.Bonds, Property = bank.Property, OwnerLoans = bank.OwnerLoans, LentToBanks = banks.LentToBanks(bank), Assets = banks.AssetsOf(bank),
                Insured = bank.Insured, Uninsured = bank.Uninsured, OwedToBanks = banks.OwedToBanks(bank), Emergency = bank.Emergency, Capital = banks.CapitalOf(bank), NotCounted = banks.NotCounted(bank),
                Lowest = banks.Rules.Lowest, ExtraBuffer = bank.ExtraBuffer, StressRatio = bank.StressRatio, StressPass = BankEngine.StressPass, HasStress = bank.HasStress,
                BondGain = banks.BondGain(bank), BondRate = bank.BondRate, BondYears = bank.BondYears, BondsIfRise = bonds, InterestIfRise = interest, ReservesNeeded = banks.ReservesNeeded(bank), Missing = banks.MissingFor(bank, banks.NeededBy(bank)),
                RaiseBy = bank.RaiseBy, NextExam = bank.NextExam, StoppedUntil = bank.StoppedUntil, IsStopped = bank.StoppedUntil > world.Today, Controls = bank.ControlScore * Fix.Ratio(1, 100), LeastControls = Fix.Ratio(BankEngine.LowControls, 100), Known = bank.Known,
                DepositRate = banks.DepositRateOf(bank), MarketRate = banks.MarketDepositRate,
                Plan = banks.PlanOf(bank), Control = bank.Control, HasIdea = bank.HasIdea && bank.Stage != BankStage.Managed, Idea = bank.Idea, IdeaBranches = bank.IdeaBranches, Manager = bank.Manager, ManagerLevel = bank.ManagerLevel, ManagerPay = banks.ManagerPay(bank), Skill = bank.Skill, HoursNeeded = Bank.HoursNeeded,
                Basis = bank.Basis, Asking = bank.Asking, QuickPrice = banks.QuickPrice(bank), BuyBackPrice = banks.BuyBackPrice(bank), OwedByOwner = banks.OwedTo(bank), OwnerPart = bank.OwnerPart, MostOut = banks.MostOut(bank),
                BranchPrice = banks.BranchPriceFor(bank.Size), MostBranches = bank.Size.MostBranches, WindowRoom = banks.WindowRoom(bank), WindowRate = world.Macro.BaseRate + banks.Settings.WindowSpread,
                TalksFrom = bank.TalksFrom, Cushion = banks.CushionFor(bank, points), BuyFee = banks.FeeToBuy(wanted), Current = bank.Current,
            };
            if (place + 1 < banks.Settings.Sizes.Count) view.Next = Size(banks, banks.Settings.Sizes[place + 1], points);
            foreach (LoanTerms terms in banks.Settings.Loans)
            {
                LoanBook book = bank.Of(terms.Kind);
                view.Loans.Add(new BankLoansView { Kind = terms.Kind, Name = terms.Name, About = terms.About, Balance = book.Balance, Rate = banks.RateOf(bank, terms.Kind), Loss = book.Loss * banks.Cycle(terms.Kind), Weight = terms.Weight });
            }
            view.CanLose = Money.Max(Money.Zero, banks.CountedCapital(bank) - banks.RiskAssets(bank) * banks.NeededBy(bank));
            view.CrisisRatio = banks.StressTest(bank);
            view.PaysWithinDays = banks.Liquid(bank);
            if (view.Quote.Mine)
            {
                view.Style = bank.Style;
                view.Outlook = banks.OutlookOf(bank, banks.PlanOf(bank), bank.Style);
                foreach (BankStyle style in BankEngine.Styles) view.Styles.Add(new BankStyleView { Style = style, Outlook = banks.OutlookOf(bank, banks.PlanFor(bank, style), style) });
                view.YearPaid = bank.LastYear(report => report.PaidOut) * bank.OwnerPart;
            }
            view.Managers.AddRange(banks.ManagersFor(bank));
            for (int i = bank.Reports.Count - 1; i >= 0; i--) view.Reports.Add(bank.Reports[i]);
            for (int i = bank.Notes.Count - 1; i >= 0; i--) view.Notes.Add(bank.Notes[i]);
            return view;
        }

        public static OpenBankView Opening(GameWorld world)
        {
            var view = new OpenBankView { Cash = world.GetAccount(world.PlayerCash).Balance };
            if (!world.HasBanks)
            {
                view.Refusal = "This game has no banks.";
                return view;
            }
            BankEngine banks = world.Banks;
            int points = world.BankPointsOf(world.PlayerPerson);
            foreach (BankSize size in banks.Settings.Sizes) view.Sizes.Add(Size(banks, size, points));
            view.Regions.AddRange(banks.Settings.Regions);
            view.RegionIds.AddRange(banks.Settings.RegionIds);
            CreditBand band = world.Life.ScoreOf(world.PlayerPerson, world.Today).Band;
            if (band == CreditBand.Poor || band == CreditBand.Fair) view.Against.Add("Your credit score is " + (band == CreditBand.Poor ? "low." : "only fair."));
            foreach (BankruptcyReport report in world.PlayerPerson.Credit.Bankruptcies) if (world.Today.DayNumber - report.Date.DayNumber < 3650) view.Against.Add("You went bankrupt on " + report.Date.Words + ".");
            foreach (OwnerMark mark in banks.Marks) if (mark.Person == world.Player) view.Against.Add(mark.Text);
            view.Name = FreeName(world);
            if (banks.Applications.Exists(item => item.Person == world.Player)) view.Refusal = "You already wait for an answer from the Central Bank.";
            else if (banks.OwnedBy(world.Player) >= BankEngine.MostOwned) view.Refusal = "You can own at most " + BankEngine.MostOwned + " banks.";
            return view;
        }

        /// <summary>A name to start from. It stays the same for a month.</summary>
        private static string FreeName(GameWorld world)
        {
            BanksSettings settings = world.Banks.Settings;
            int start = world.Today.Year * 12 + world.Today.Month;
            for (int i = 0; i < 200; i++)
            {
                string name = settings.Fronts[(start * 7 + i * 5) % settings.Fronts.Count] + settings.Backs[(start * 3 + i) % settings.Backs.Count] + " Bank";
                if (world.Banks.IsNameFree(name)) return name;
            }
            return "";
        }

        /// <summary>Null if the bank is not the player's.</summary>
        public static BankPlanView? Plan(GameWorld world, int number, BankPlan plan)
        {
            Bank? bank = Own(world, number);
            if (bank == null) return null;
            BankEngine banks = world.Banks;
            var view = new BankPlanView { Problem = plan.Problem(), Deposits = bank.Deposits };
            if (plan.LowestBand < 1 || plan.LowestBand > 5) return view;
            view.DepositRate = Fix.Max(Fix.Zero, banks.MarketDepositRate + plan.DepositExtra);
            view.DepositsWanted = banks.DepositsWanted(bank, plan);
            view.YearlyCosts = banks.YearlyCosts(bank, plan);
            Money money = banks.MoneyToLend(bank, plan);
            foreach (LoanTerms terms in banks.Settings.Loans)
                view.Loans.Add(new BankPlanLoansView { Kind = terms.Kind, Name = terms.Name, Rate = banks.NewRate(plan, terms.Kind), Loss = banks.NewLoss(plan, terms.Kind), Wanted = banks.LoansWanted(bank, plan, terms.Kind), Goal = money * Fix.Ratio(plan.ShareOf(terms.Kind), 100) });
            return view;
        }

        public static OwnerLoanView? OwnerLoan(GameWorld world, int number)
        {
            Bank? bank = Own(world, number);
            if (bank == null) return null;
            BankEngine banks = world.Banks;
            return new OwnerLoanView
            {
                Name = bank.Name, Refusal = world.WhyNoBankLoan(world.PlayerPerson, bank) ?? "", Most = banks.MostToOwner(bank), Rate = world.OwnerLoanRate(world.PlayerPerson), Shortest = GameWorld.ShortestBankLoan, Longest = GameWorld.LongestBankLoan,
                Behind = banks.Settings.OwnerWeight * banks.NeededBy(bank), Owed = banks.OwedTo(bank), Ratio = banks.RatioOf(bank), Needed = banks.NeededBy(bank),
            };
        }

        private static Bank? Own(GameWorld world, int number)
        {
            Bank? bank = world.HasBanks ? world.Banks.Find(number) : null;
            return bank != null && bank.Owner == world.Player ? bank : null;
        }
    }
}
