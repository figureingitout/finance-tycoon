using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>The things a boss can turn up or down against what the company usually does.</summary>
    public enum PlanLever
    {
        Price = 0,
        Pay = 1,
        Staff = 2,
        Research = 3,
        Marketing = 4,
        Expansion = 5,
    }

    /// <summary>How a listed company is run. The board's own plan is the usual one. Changes start with the next quarter.</summary>
    public struct CompanyPlan
    {
        public const int Levers = 6;

        /// <summary>For each of these, 1 is what the company usually does.</summary>
        public Fix Price, Pay, Staff, Research, Marketing, Expansion;

        /// <summary>The share of normal profit that is paid out as dividends.</summary>
        public Fix Payout;

        /// <summary>The share of spare cash that buys back shares. The rest stays in the bank.</summary>
        public Fix Buybacks;

        /// <summary>The debt it aims for, as a share of yearly sales.</summary>
        public Fix Debt;

        public static CompanyPlan Usual(CompanySettings company) => new CompanyPlan
        {
            Price = Fix.One, Pay = Fix.One, Staff = Fix.One, Research = Fix.One, Marketing = Fix.One, Expansion = Fix.One,
            Payout = company.Payout, Buybacks = Fix.One, Debt = company.Revenue.Cents == 0 ? Fix.Zero : Fix.Ratio(company.Debt.Cents, company.Revenue.Cents),
        };

        /// <summary>How far a lever can go up or down.</summary>
        public static Fix Reach(PlanLever lever)
        {
            switch (lever)
            {
                case PlanLever.Price: return Fix.Ratio(15, 100);
                case PlanLever.Pay: return Fix.Ratio(30, 100);
                case PlanLever.Staff: return Fix.Ratio(20, 100);
                case PlanLever.Marketing: return Fix.Ratio(60, 100);
                default: return Fix.One;
            }
        }

        public Fix this[PlanLever lever]
        {
            get
            {
                switch (lever)
                {
                    case PlanLever.Price: return Price;
                    case PlanLever.Pay: return Pay;
                    case PlanLever.Staff: return Staff;
                    case PlanLever.Research: return Research;
                    case PlanLever.Marketing: return Marketing;
                    default: return Expansion;
                }
            }
            set
            {
                switch (lever)
                {
                    case PlanLever.Price: Price = value; break;
                    case PlanLever.Pay: Pay = value; break;
                    case PlanLever.Staff: Staff = value; break;
                    case PlanLever.Research: Research = value; break;
                    case PlanLever.Marketing: Marketing = value; break;
                    default: Expansion = value; break;
                }
            }
        }

        public static Fix MostDebt(CompanySettings company) => Fix.Max(Fix.One, Usual(company).Debt * Fix.FromInt(2));

        /// <summary>Says what is wrong with a plan, or returns null.</summary>
        public string? Problem(CompanySettings company)
        {
            for (int i = 0; i < Levers; i++)
            {
                var lever = (PlanLever)i;
                Fix off = this[lever] - Fix.One, reach = Reach(lever);
                if (off < -reach || off > reach) return lever + " can go at most " + (reach * Fix.FromInt(100)).RoundTo(Fix.One) + "% above or below the usual.";
            }
            if (Payout < Fix.Zero || Payout > Fix.One) return "Dividends can be from 0% to 100% of profit.";
            if (Buybacks < Fix.Zero || Buybacks > Fix.One) return "Buybacks can use from 0% to 100% of spare cash.";
            Fix most = MostDebt(company);
            if (Debt < Fix.Zero || Debt > most) return "Debt can be at most " + (most * Fix.FromInt(100)).RoundTo(Fix.One) + "% of yearly sales.";
            return null;
        }

        public static CompanyPlan Sync(StateSync s, CompanyPlan p) => new CompanyPlan
        {
            Price = s.Value("price", p.Price), Pay = s.Value("pay", p.Pay), Staff = s.Value("staff", p.Staff), Research = s.Value("research", p.Research), Marketing = s.Value("marketing", p.Marketing),
            Expansion = s.Value("expansion", p.Expansion), Payout = s.Value("payout", p.Payout), Buybacks = s.Value("buybacks", p.Buybacks), Debt = s.Value("debt", p.Debt),
        };
    }
}
