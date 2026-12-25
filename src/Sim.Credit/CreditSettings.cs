using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Credit
{
    /// <summary>What lenders ask of everyone in one score band.</summary>
    public sealed class BandTerms
    {
        /// <summary>Added to the base rate for a loan with nothing behind it.</summary>
        public Fix LoanSpread;

        /// <summary>The most all loans and cards with nothing behind them may add up to, as a share of a year's income.</summary>
        public Fix MostOfIncome;

        /// <summary>Added to the base rate for a broker loan. The size of one depends only on what backs it.</summary>
        public Fix BrokerSpread;
    }

    public sealed class CardProduct
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>True if the person's deposit covers the limit. Then the score does not matter.</summary>
        public bool Secured;
        public int LowestScore;

        /// <summary>Added to the base rate on top of the band's loan spread. For secured cards, all that is added.</summary>
        public Fix Spread;

        /// <summary>The limit as a share of a year's income. For secured cards the deposit sets it.</summary>
        public Fix LimitOfIncome;
        public Money LowestLimit;
        public Money HighestLimit;
    }

    public sealed class LoanProduct
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>A small loan on fixed terms for people who are still building a history.</summary>
        public bool Starter;
        public Fix StarterSpread;
        public Money Lowest;

        /// <summary>Zero means only income and the score band set the limit.</summary>
        public Money Highest;
        public List<int> Months { get; } = new List<int>();
    }

    /// <summary>An era's lenders. Dollar amounts are in the prices of the era's first year.</summary>
    public sealed class CreditSettings
    {
        /// <summary>From Poor to Exceptional.</summary>
        public List<BandTerms> Bands { get; } = new List<BandTerms>();
        public List<CardProduct> Cards { get; } = new List<CardProduct>();
        public List<LoanProduct> Loans { get; } = new List<LoanProduct>();

        /// <summary>The most of a month's income that may go to loan payments when a new loan is given.</summary>
        public Fix MostOfMonth;

        /// <summary>The part of what someone owns, after debts, that counts as yearly income.</summary>
        public Fix WealthAsIncome;
        public Fix CashFee;
        public Fix MinimumPayment;
        public Money LowestPayment;

        /// <summary>What a person keeps in a bankruptcy, besides retirement savings.</summary>
        public Money Protected;

        /// <summary>How long after a bankruptcy only secured credit is offered.</summary>
        public int YearsSecuredOnly;

        /// <summary>How long after one bankruptcy a person can file for the next.</summary>
        public int YearsBetween;

        public BandTerms Of(CreditBand band) => Bands[(int)band - 1];
        public CardProduct? FindCard(string id) => Cards.Find(card => card.Id == id);
        public LoanProduct? FindLoan(string id) => Loans.Find(loan => loan.Id == id);
    }
}
