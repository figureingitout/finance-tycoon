using System;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>
    /// The small bank in the walkthrough. It plays three years, and every question changes what comes later. It has nothing
    /// to do with the world of the run: the numbers are round, and there are no taxes and no luck.
    /// </summary>
    public sealed class PracticeBank
    {
        public const int Questions = 7, Choices = 3;

        /// <summary>The questions, in order.</summary>
        public const int Rate = 0, Lending = 1, Payout = 2, Ready = 3, Bonds = 4, Checks = 5, Crisis = 6;

        /// <summary>The answer that leads to the best end.</summary>
        private static readonly int[] Best = { 0, 1, 1, 2, 0, 1, 2 };

        private static readonly Fix[] SaverRates = { Fix.Ratio(2, 100), Fix.Ratio(3, 100), Fix.Ratio(5, 100) };
        private static readonly long[] SaversBring = { 90_000_000, 105_000_000, 120_000_000 };
        private static readonly Fix[] LoanRates = { Fix.Ratio(11, 100), Fix.Ratio(7, 100), Fix.Ratio(5, 100) };
        private static readonly Fix[] LoanLosses = { Fix.Ratio(60, 1000), Fix.Ratio(6, 1000), Fix.Ratio(1, 1000) };
        private static readonly Fix[] CashParts = { Fix.Ratio(1, 100), Fix.Ratio(3, 100), Fix.Ratio(10, 100) };
        private static readonly Fix[] BondRates = { Fix.Ratio(40, 1000), Fix.Ratio(43, 1000), Fix.Ratio(46, 1000) };

        /// <summary>What bonds lose in price when rates rise by two points, and what they pay a year later.</summary>
        private static readonly Fix[] BondDrops = { Fix.Ratio(4, 100), Fix.Ratio(9, 100), Fix.Ratio(15, 100) };
        private static readonly Fix[] BondLater = { Fix.Ratio(55, 1000), Fix.Ratio(50, 1000), Fix.Ratio(46, 1000) };
        private static readonly long[] CheckCosts = { 200_000, 500_000, 1_200_000 };

        private static readonly Fix Lent = Fix.Ratio(60, 100), Leaves = Fix.Ratio(8, 100), WorriedLeave = Fix.Ratio(10, 100), Hurry = Fix.Ratio(15, 100), Offices = Fix.Ratio(1, 100), Least = Fix.Ratio(1, 2);
        private static readonly Money Fine = Money.FromUnits(1_500_000), LostCustomers = Money.FromUnits(1_200_000), Stopped = Money.FromUnits(1_000_000), Boat = Money.FromUnits(6_000_000), Salary = Money.FromUnits(1_000_000);

        /// <summary>The player's own money on the first day.</summary>
        public static readonly Money Start = Money.FromUnits(10_000_000);

        private readonly int[] _answers;
        private readonly Fix _needed;

        /// <param name="answers">For each question 0 to 2, or below zero if it is still open. An open one counts as the usual way.</param>
        /// <param name="needed">The part of its loans that the Central Bank wants a bank to have as its own money.</param>
        public PracticeBank(int[] answers, Fix needed)
        {
            _answers = answers;
            _needed = needed;
            Savings = Money.FromUnits(SaversBring[Of(Rate)]);
            Loans = (Start + Savings) * Lent;
            Own = Start;
            FirstProfit = Yearly(BondRates[0], CashParts[2], CheckCosts[1]);
            if (Done(Lending))
            {
                Own += FirstProfit;
                Save(Needed * Least);
            }
            if (Done(Payout))
            {
                Took = Of(Payout) == 2 ? Boat : Of(Payout) == 1 ? HalfOfFirst : Money.Zero;
                Own -= Took;
            }
            AfterPayout = Own;
            StoppedCost = Done(Payout) && Own < Needed ? Stopped : Money.Zero;
            if (Done(Payout)) Save(Needed * Least);
            Cash = Savings * CashParts[Of(Ready)];
            InBonds = Start + Savings - Loans - Cash;
            Leaving = Savings * Leaves;
            HurryCost = Money.Max(Money.Zero, Leaving - Cash) * Hurry;
            if (Done(Ready))
            {
                Own -= HurryCost;
                Save(Needed * Least);
            }
            BondsDrop = InBonds * BondDrops[Of(Bonds)];
            FineCost = Of(Checks) == 0 ? Fine : Money.Zero;
            if (Done(Checks))
            {
                Own += Yearly(BondRates[Of(Bonds)], CashParts[Of(Ready)], CheckCosts[Of(Checks)]) - FineCost - StoppedCost;
                Save(Needed * Least);
            }
            CrisisLoss = Loans * (LoanLosses[Of(Lending)] * (Of(Crisis) == 2 ? Fix.Ratio(27, 10) : Fix.FromInt(3)));
            SoldAtLoss = Money.Max(Money.Zero, Savings * WorriedLeave - Cash) * BondDrops[Of(Bonds)];
            if (Done(Crisis))
            {
                Own -= SoldAtLoss;
                Own += Later + Loans * LoanLosses[Of(Lending)] - CrisisLoss;
                if (Of(Crisis) == 0)
                {
                    Own -= Salary;
                    Took += Salary;
                }
                Save(Needed);
            }
        }

        /// <summary>The Central Bank lets a bank run low for a while, but not very low. Then the owner has to help.</summary>
        private void Save(Money lowest)
        {
            PutInNow = Money.Max(Money.Zero, lowest - Own);
            Own += PutInNow;
            PutIn += PutInNow;
        }

        private int Of(int question) => _answers[question] < 0 ? Best[question] : _answers[question];
        private bool Done(int question) => _answers[question] >= 0;

        public static Money TakesAtMost => Boat;
        public static Money PaysItself => Salary;
        public static Money ChecksFor(int choice) => Money.FromUnits(CheckCosts[choice]);

        /// <summary>A year's profit if three years like the last one followed, with the loans that go bad in a normal year.</summary>
        private Money Yearly(Fix bonds, Fix cash, long checks)
        {
            Money all = Start + Savings, ready = Savings * cash;
            return Loans * (LoanRates[Of(Lending)] - LoanLosses[Of(Lending)]) + (all - Loans - ready) * bonds - Savings * SaverRates[Of(Rate)] - all * Offices - Money.FromUnits(checks);
        }

        private Money Later => Yearly(BondLater[Of(Bonds)], CashParts[Of(Ready)], CheckCosts[Of(Checks)]) - (Of(Crisis) == 1 ? LostCustomers : Money.Zero);

        /// <summary>What a normal year brings with everything that was decided so far.</summary>
        public Money NormalYear => Done(Bonds) ? Later : Yearly(BondRates[0], CashParts[Of(Ready)], CheckCosts[1]);

        // What it has, and whose money that is. The savings stay the same, as people come back after the rumor.
        public Money Savings { get; }
        public Money Loans { get; }
        public Money Cash { get; }

        /// <summary>What went into bonds on the first day, and what is in them now that the bank has earned or lost something.</summary>
        public Money InBonds { get; }
        public Money BondsNow => Savings + Own - Loans - Cash;
        public Money Own { get; private set; }

        public Money Needed => Loans * _needed;
        public Money ToSavers => Savings * SaverRates[Of(Rate)];
        public Money FromBorrowers => Loans * LoanRates[Of(Lending)];
        public Money NotPaidBack => Loans * LoanLosses[Of(Lending)];

        /// <summary>The first year, before anybody thinks about cash, bonds and checks.</summary>
        public Money FirstProfit { get; }
        public Money HalfOfFirst => Money.Max(Money.Zero, FirstProfit) * Fix.Ratio(1, 2);
        public Money AfterPayout { get; }

        /// <summary>What it costs that the bank may lend no more until its owner's money is back.</summary>
        public Money StoppedCost { get; }

        /// <summary>What savers take out after the rumor, and what it costs to find cash that is not there.</summary>
        public Money Leaving { get; }
        public Money HurryCost { get; }
        public Money CashEarnsNothing => Cash * BondRates[0];
        public Money BondsDrop { get; }
        public Money FineCost { get; }
        public Money CrisisLoss { get; }

        /// <summary>In the bad year savers need their money. Without enough cash, bonds are sold for less than was paid.</summary>
        public Money SoldAtLoss { get; }

        /// <summary>What the owner took home, and what had to be put in to save the bank.</summary>
        public Money Took { get; }
        public Money PutIn { get; private set; }

        /// <summary>The part of it that the last answer led to.</summary>
        public Money PutInNow { get; private set; }

        /// <summary>What three years brought the owner.</summary>
        public Money Gain => Own + Took - PutIn - Start;

        public static bool IsBest(int question, int choice) => Best[question] == choice;

        /// <summary>The same bank, run as well as it can be.</summary>
        public static PracticeBank AtBest(Fix needed) => new PracticeBank((int[])Best.Clone(), needed);
    }
}
