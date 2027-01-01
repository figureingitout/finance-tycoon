using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;

namespace Tycoon.Service
{
    public enum JobStatus
    {
        Open = 0,
        Current = 1,

        /// <summary>Waiting for an answer.</summary>
        Applied = 2,

        /// <summary>Turned down recently. <see cref="JobView.Day"/> says when it opens again.</summary>
        Waiting = 3,
    }

    public sealed class JobView
    {
        public string Id = "";
        public string Title = "";
        public Money YearlyPay;
        public int WeeklyHours;

        /// <summary>The odds of an offer, from above 0 to 1.</summary>
        public Fix Chance;
        public JobStatus Status;
        public GameDate Day;

        /// <summary>What would raise the odds, in words. Empty if nothing would.</summary>
        public string Improve = "";
    }

    public sealed class SideWorkView
    {
        public string Id = "";
        public string Name = "";
        public Money StartCost;
        public bool Started;

        /// <summary>What an hour leaves after costs and before tax.</summary>
        public Money HourlyProfit;
        public int WeeklyHours;
        public int MostWeeklyHours;
    }

    public sealed class CourseView
    {
        public string Id = "";
        public string Name = "";
        public Money Cost;
        public int Hours;
        public bool Finished;

        /// <summary>What finishing it gives, in words.</summary>
        public string Gives = "";
    }

    public sealed class LivingOptionView
    {
        public string Id = "";
        public string Name = "";
        public Money MonthlyCost;
        public Money MoveCost;
        public int WeeklyHours;
        public Fix Comfort;
        public bool Chosen;

        /// <summary>For homes: what the landlord says to this credit score.</summary>
        public LandlordAnswer Landlord;

        /// <summary>Two months of rent, held until moving out. Only asked for when the answer says so.</summary>
        public Money Deposit;

        /// <summary>True for a home the player owns.</summary>
        public bool IsOwn;

        /// <summary>The score that is enough without a deposit, or 0 if nobody asks.</summary>
        public int LowestScore;
    }

    public sealed class LivingView
    {
        public string Id = "";
        public string Name = "";
        public List<LivingOptionView> Options { get; } = new List<LivingOptionView>();
    }

    public sealed class DebtView
    {
        public int Number;
        public string Name = "";
        public Money Balance;
        public Fix Rate;
        public Money MonthlyPayment;
    }

    /// <summary>The player's life right now.</summary>
    public sealed class LifeView
    {
        public string Name = "";
        public int Age;

        /// <summary>Empty when out of work.</summary>
        public string JobTitle = "";
        public Money YearlyPay;
        public Money Cash;
        public Money TaxSavings;
        public Money Retirement;

        /// <summary>Everything in the brokerage account, less any loan from the broker.</summary>
        public Money Brokerage;
        public bool HasBrokerage;

        /// <summary>What the player's own businesses would bring at a fair price.</summary>
        public Money Businesses;
        public Money Banks;

        /// <summary>What the player's land and buildings would bring, before mortgages.</summary>
        public Money Property;

        /// <summary>What boats, cars and other fancy things are worth.</summary>
        public Money Things;

        /// <summary>What giant projects are worth, finished or not.</summary>
        public Money Giants;

        /// <summary>The player's own part of the hedge fund they run.</summary>
        public Money HedgeFund;

        /// <summary>What the player's asset manager is worth, with the money in its account.</summary>
        public Money AssetManager;

        /// <summary>What the player's stored goods and loads would bring today.</summary>
        public Money Goods;

        /// <summary>Money a landlord or a card keeps, which comes back.</summary>
        public Money Deposits;

        /// <summary>Tax still to be paid, with this year's so far. Below zero when more comes back.</summary>
        public Money TaxDue;

        /// <summary>The first goal: what it takes to open a brokerage account.</summary>
        public Money BrokerageMinimum;
        public Money NetWorth;
        public Money MonthlySpending;
        public Money OverdueBills;
        public Fix RetirementShare;

        /// <summary>Energy, reputation and skills run from 0 to 100.</summary>
        public Fix Energy;
        public Fix Reputation;
        public Fix Finance;
        public Fix Negotiation;
        public Fix Management;
        public int PlannedHours;
        public int MostHours;

        /// <summary>Empty when not studying.</summary>
        public string Course = "";
        public int StudyHours;
        public Fix CourseProgress;
        public bool Accountant;
        public List<DebtView> Debts { get; } = new List<DebtView>();
    }

    public sealed class TaxBillView
    {
        public bool Quarterly;
        public int Year;
        public GameDate Due;
        public Money Owed;

        /// <summary>The part of what is owed that is late fees and interest.</summary>
        public Money LateCharges;
        public bool Late;
    }

    /// <summary>The tax summary screen: this year so far, what is due and every finished year.</summary>
    public sealed class TaxView
    {
        public int Year;
        public Money Income;
        public Money Withheld;
        public Money SalesTax;

        /// <summary>Tax built up this year that is not withheld or billed yet.</summary>
        public Money BuildingUp;
        public Money SetAside;
        public bool SettingAside;
        public Money RefundComing;
        public GameDate NextDeadline;
        public Money RetirementRoom;

        /// <summary>Given to good causes this year, and gifts of earlier years that still wait to lower the tax.</summary>
        public Money Gifts, GiftsWaiting;
        public List<TaxBillView> Bills { get; } = new List<TaxBillView>();

        /// <summary>Newest first.</summary>
        public List<TaxReport> Reports { get; } = new List<TaxReport>();
    }

    public sealed class RunView
    {
        public string Mode = "";
        public string Goal = "";
        public string EraName = "";
        public long PlayMilliseconds;

        /// <summary>True once anyone used the owner's tools in it.</summary>
        public bool OwnerActed;
    }
}
