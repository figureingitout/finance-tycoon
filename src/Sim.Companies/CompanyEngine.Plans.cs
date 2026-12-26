using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>
    /// What a boss's plan does. Spending more costs profit now and brings growth later, about evenly. On top of that every
    /// company has a best setting for each lever, which nobody is told. Getting close to it is what a good boss adds.
    /// </summary>
    public sealed partial class CompanyEngine
    {
        public const int QuietQuartersAllowed = 4;

        /// <summary>What a usual amount of opening new places costs, as a share of sales. It is already part of normal costs.</summary>
        private static readonly Fix UsualExpansion = Fix.Ratio(5, 100);

        /// <summary>How long it takes until the growth has paid back what was given up for it.</summary>
        private static readonly Fix YearsToPayBack = Fix.FromInt(22);
        private static readonly Fix LargestTrade = Fix.Ratio(12, 100);

        /// <summary>Extra yearly growth from one lever at its best setting, when that is as far from usual as it gets.</summary>
        private static readonly Fix WorthOfBest = Fix.Ratio(22, 1000);
        private static readonly Fix FurthestBest = Fix.Ratio(6, 10);
        private static readonly Fix BestMoves = Fix.Ratio(4, 100);
        private static readonly Money UsualPay = Money.FromUnits(75_000);

        /// <summary>Companies whose boss decided nothing for a year, so that the staff plan took over. The world reads and clears it.</summary>
        public List<Company> WentAutomatic { get; } = new List<Company>();

        /// <summary>People hired less people let go since the world last asked.</summary>
        private long _hired;

        public long TakeHired()
        {
            long hired = _hired;
            _hired = 0;
            return hired;
        }

        /// <summary>About how many people work there, going by what it pays.</summary>
        public long StaffOf(Company c)
        {
            Money wages = c.StartRevenue * (c.SeenTrend * c.Settings.Wages);
            return Math.Max(1, WideMath.MulDiv(wages.Cents, c.HasPlan ? c.Plan.Staff.Raw : Fix.Scale, Math.Max(1, (UsualPay * _macro.PriceLevel).Cents)) / Fix.Scale);
        }

        // ---- Who is in charge ------------------------------------------------------------------------------

        public void TakeCharge(Company c, long boss)
        {
            c.Boss = boss;
            c.QuietQuarters = 0;
            c.Automatic = false;
            c.LossQuarters = 0;
            if (!c.HasPlan)
            {
                c.HasPlan = true;
                c.Plan = c.NextPlan = CompanyPlan.Usual(c.Settings);
            }
            while (c.Best.Count < CompanyPlan.Levers) c.Best.Add((Fix.Ratio(_rng.NextBelow(2001) - 1000, 1000) * FurthestBest));
        }

        /// <summary>The board goes back to its own plan with the next quarter.</summary>
        public void LoseCharge(Company c)
        {
            c.Boss = -1;
            c.Automatic = false;
            c.NextPlan = CompanyPlan.Usual(c.Settings);
        }

        /// <summary>The founder no longer has a say beyond their shares.</summary>
        public void DropFounder(Company c) => c.Founder = -1;

        public void SetPlan(Company c, CompanyPlan plan, bool automatic)
        {
            c.NextPlan = automatic ? CompanyPlan.Usual(c.Settings) : plan;
            c.Automatic = automatic;
            c.QuietQuarters = 0;
        }

        /// <summary>
        /// What advisers think the best setting is. They are often wrong, and less so for a boss with more management skill.
        /// If the company can't pay for all of it together, they advise less of everything that costs money.
        /// </summary>
        public Fix Advice(Company c, PlanLever lever, Fix skill, ulong seed, GameDate today) => AdvisedPlan(c, skill, seed, today)[lever];

        public CompanyPlan AdvisedPlan(Company c, Fix skill, ulong seed, GameDate today)
        {
            var wished = CompanyPlan.Usual(c.Settings);
            for (int i = 0; i < CompanyPlan.Levers; i++) wished[(PlanLever)i] = Wished(c, (PlanLever)i, skill, seed, today);
            Fix affordable = Affordable(c);
            CompanyPlan plan = wished;
            for (int part = 95; part >= 0 && PlanGap(c.Settings, plan) < -affordable; part -= 5)
            {
                for (int i = 0; i < CompanyPlan.Levers; i++)
                {
                    var lever = (PlanLever)i;
                    Fix off = wished[lever] - Fix.One;
                    bool costs = lever == PlanLever.Price ? off < Fix.Zero : off > Fix.Zero;
                    if (costs) plan[lever] = Fix.One + (off * Fix.Ratio(part, 100)).RoundTo(Fix.Ratio(1, 100));
                }
            }
            return plan;
        }

        private static Fix Wished(Company c, PlanLever lever, Fix skill, ulong seed, GameDate today)
        {
            Fix off = Fix.Ratio(45, 100) * (Fix.One - Fix.Clamp(skill, Fix.Zero, Fix.One)) + Fix.Ratio(5, 100);
            Fix noise = Rng.ForStream(seed, "advice for " + c.Settings.Id + " " + today.Year + " " + today.Quarter + " " + (int)lever).NextNormal() * off;
            Fix best = c.Best.Count > (int)lever ? c.Best[(int)lever] : Fix.Zero;
            return Fix.One + (Fix.Clamp(best + noise, -Fix.One, Fix.One) * CompanyPlan.Reach(lever)).RoundTo(Fix.Ratio(1, 100));
        }

        /// <summary>How much profit on each dollar of sales a careful boss gives up for growth: half of what is left after interest, going by the published books.</summary>
        private static Fix Affordable(Company c)
        {
            Money sales = c.StartRevenue * c.SeenTrend;
            Fix interest = sales > Money.Zero ? Fix.Ratio((c.AllDebt * c.DebtRate).Cents, sales.Cents) : Fix.Zero;
            return Fix.Max(Fix.Zero, c.Settings.NormalMargin + Fix.Min(Fix.Zero, c.SeenGap) - interest) * Half;
        }

        // ---- What it does ----------------------------------------------------------------------------------

        /// <summary>Profit on each dollar of sales that the plan adds or takes away.</summary>
        private static Fix PlanGap(Company c) => c.HasPlan ? PlanGap(c.Settings, c.Plan) : Fix.Zero;

        private static Fix PlanGap(CompanySettings s, CompanyPlan p)
        {
            return p.Price - Fix.One - s.Wages * (p.Pay * p.Staff - Fix.One) - s.Research * (p.Research - Fix.One) - s.Selling * (p.Marketing - Fix.One) - UsualExpansion * (p.Expansion - Fix.One);
        }

        /// <summary>Yearly growth that the plan adds or takes away.</summary>
        private static Fix PlanGrowth(Company c)
        {
            if (!c.HasPlan) return Fix.Zero;
            Fix margin = Fix.Max(Fix.Ratio(5, 100), c.Settings.NormalMargin);
            Fix total = Fix.Clamp(-PlanGap(c) / (margin * YearsToPayBack), -LargestTrade, LargestTrade);
            for (int i = 0; i < CompanyPlan.Levers; i++)
            {
                var lever = (PlanLever)i;
                Fix at = (c.Plan[lever] - Fix.One) / CompanyPlan.Reach(lever), best = c.Best[i], away = at - best;
                total += WorthOfBest * ((best * best - away * away) / (FurthestBest * FurthestBest));
            }
            return Fix.Clamp(total, -Fix.Ratio(50, 100), Fix.Ratio(25, 100));
        }

        /// <summary>Puts what the boss decided into one quarter's accounts.</summary>
        private static void AddPlan(Company c, Money normal, Statement q)
        {
            if (!c.HasPlan) return;
            CompanySettings s = c.Settings;
            CompanyPlan p = c.Plan;
            q.Revenue += normal * (p.Price - Fix.One);
            q.Wages += normal * (s.Wages * (p.Pay * p.Staff - Fix.One));
            q.Research += normal * (s.Research * (p.Research - Fix.One));
            q.Selling += normal * (s.Selling * (p.Marketing - Fix.One) + UsualExpansion * (p.Expansion - Fix.One));
            q.Wages = Money.Max(Money.Zero, q.Wages);
            q.Selling = Money.Max(Money.Zero, q.Selling);
        }

        private Fix WantedDebt(Company c) => c.HasPlan ? c.Plan.Debt : Share(c.Settings.Debt, c.Settings.Revenue);
        private static Fix PayoutOf(Company c) => c.HasPlan ? c.Plan.Payout : c.Settings.Payout;

        /// <summary>At the end of a quarter the next plan starts.</summary>
        private void StartNextPlan(Company c, Money profit)
        {
            if (!c.HasPlan) return;
            c.LossQuarters = profit < Money.Zero ? c.LossQuarters + 1 : 0;
            for (int i = 0; i < c.Best.Count; i++) c.Best[i] = Fix.Clamp(c.Best[i] + _rng.NextNormal() * BestMoves, -FurthestBest, FurthestBest);
            long before = StaffOf(c);
            c.Plan = c.NextPlan;
            _hired += StaffOf(c) - before;
            if (c.Boss < 0)
            {
                c.HasPlan = false;
                return;
            }
            if (c.Automatic || ++c.QuietQuarters < QuietQuartersAllowed) return;
            SetPlan(c, c.Plan, true);
            WentAutomatic.Add(c);
        }

        // ---- New shares and offers -------------------------------------------------------------------------

        /// <summary>New shares were sold, and the company got the money for them.</summary>
        public void RecordIssue(Company c, long shares, Money raised, GameDate today)
        {
            _ledger.Transfer(_outside, c.Account, raised);
            c.BuybacksThisQuarter -= raised;
            c.NewCash += raised;
            c.LastIssue = today;
            c.Shares += shares;
            c.Value = ValueNow(c, today);
        }

        /// <summary>Somebody offers a price for the shares. The market moves towards it as far as people expect to get it.</summary>
        /// <param name="part">How much of a holding people expect to sell at that price. Zero ends the offer.</param>
        public void SetOffer(Company c, long price, Fix part, GameDate today)
        {
            c.OfferPrice = price;
            c.OfferPart = part;
            if (c.State == CompanyState.Listed) c.Value = ValueNow(c, today);
        }

        /// <summary>The part owned by one player who bought in. Others then expect to be paid more for the rest.</summary>
        public void SetStake(Company c, Fix part) => c.Stake = part;

        /// <summary>What a share is worth without the offer and without anyone buying up shares.</summary>
        public long WorthAlone(Company c, GameDate today)
        {
            (long price, Fix stake) = (c.OfferPrice, c.Stake);
            c.OfferPrice = 0;
            c.Stake = Fix.Zero;
            long value = ValueNow(c, today);
            (c.OfferPrice, c.Stake) = (price, stake);
            return value;
        }

        private static readonly Fix QuietStake = Fix.Ratio(5, 100);

        private static long WithBuyers(Company c, long value)
        {
            if (c.Stake > QuietStake) value += WideMath.MulDiv(value, ((c.Stake - QuietStake) * Fix.Ratio(4, 10)).Raw, Fix.Scale);
            if (c.OfferPrice > value) value += WideMath.MulDiv(c.OfferPrice - value, (c.OfferPart * Fix.Ratio(95, 100)).Raw, Fix.Scale);
            return value;
        }
    }
}
