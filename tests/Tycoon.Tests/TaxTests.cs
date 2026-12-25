using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Tax;
using Xunit;

namespace Tycoon.Tests;

public class TaxTests
{
    private static readonly TaxRules Rules = TestPack.Modern.Settings.Tax;

    private static Money Usd(decimal dollars) => Money.FromCents((long)(dollars * 100));

    [Fact]
    public void Tax_matches_examples_worked_by_hand()
    {
        TaxResult wages = TaxMath.Work(Rules, new TaxYear { Wages = Usd(60_000) });
        Assert.Equal((Usd(4_952), Usd(1_953), Usd(4_590)), (wages.Federal, wages.Local, wages.Payroll));

        TaxResult investor = TaxMath.Work(Rules, new TaxYear { Wages = Usd(250_000), LongGains = Usd(100_000) });
        Assert.Equal((Usd(65_381), Usd(15_003), Usd(15_997.60m)), (investor.Federal, investor.Local, investor.Payroll));

        TaxResult selfEmployed = TaxMath.Work(Rules, new TaxYear { BusinessIncome = Usd(50_000), BusinessCosts = Usd(10_000) });
        Assert.Equal((Usd(2_212.89m), Usd(925.83m), Usd(5_651.82m)), (selfEmployed.Federal, selfEmployed.Local, selfEmployed.Payroll));

        // Below the standard deduction only payroll tax is due, and long-term gains can be tax free.
        TaxResult small = TaxMath.Work(Rules, new TaxYear { Wages = Usd(16_600), LongGains = Usd(51_050) });
        Assert.Equal(Money.Zero, small.Federal);
    }

    [Fact]
    public void Short_term_gains_are_taxed_as_income_and_long_term_ones_less()
    {
        Money asShort = TaxMath.Work(Rules, new TaxYear { ShortGains = Usd(300_000) }).Federal;
        Money asLong = TaxMath.Work(Rules, new TaxYear { LongGains = Usd(300_000) }).Federal;
        Money asDividends = TaxMath.Work(Rules, new TaxYear { Dividends = Usd(300_000) }).Federal;
        Assert.True(asLong < asShort);
        Assert.Equal(asLong, asDividends);
        Assert.Equal(TaxMath.Work(Rules, new TaxYear { Interest = Usd(300_000) }).Federal, asShort);
    }

    [Fact]
    public void Losses_cancel_gains_then_a_little_income_and_the_rest_carries_forward()
    {
        TaxResult year = TaxMath.Work(Rules, new TaxYear { Wages = Usd(80_000), ShortGains = Usd(-20_000), LongGains = Usd(5_000) });
        Assert.Equal(Usd(12_000), year.LossCarriedOut);
        Assert.Equal(TaxMath.Work(Rules, new TaxYear { Wages = Usd(80_000) }).Taxable - Usd(3_000), year.Taxable);

        TaxResult next = TaxMath.Work(Rules, new TaxYear { Wages = Usd(80_000), LongGains = Usd(12_000), LossCarriedIn = Usd(12_000) });
        Assert.Equal(Money.Zero, next.LossCarriedOut);
        Assert.Equal(TaxMath.Work(Rules, new TaxYear { Wages = Usd(80_000) }).Total, next.Total);
    }

    /// <summary>The promise to players: from nothing to trillions, an extra dollar of any income never costs more than a dollar.</summary>
    [Fact]
    public void Earning_more_always_leaves_more_after_tax()
    {
        var levels = new SortedSet<long> { 0 };
        for (long at = 1; at < 20_000_000_000_000; at = at * 5 / 4 + 1) levels.Add(at);
        foreach (TaxBracket bracket in Rules.Income.Concat(Rules.LongTermGains))
        {
            for (int near = -3; near <= 3; near++) levels.Add(Math.Max(0, (bracket.From + Rules.StandardDeduction).Cents / 100 + near));
        }
        for (int near = -3; near <= 3; near++) levels.Add(192_300 + near);
        for (int near = -3; near <= 3; near++) levels.Add(200_000 + near);

        Action<TaxYear, Money>[] kinds =
        {
            (y, m) => y.Wages += m, (y, m) => y.BusinessIncome += m, (y, m) => y.Interest += m, (y, m) => y.Dividends += m,
            (y, m) => y.ShortGains += m, (y, m) => y.LongGains += m, (y, m) => y.RetirementTakenOut += m,
        };
        TaxYear[] others =
        {
            new(), new() { LongGains = Usd(400_000) }, new() { Wages = Usd(150_000), Dividends = Usd(40_000) }, new() { ShortGains = Usd(-30_000) },
            new() { LongGains = Usd(3_000_000_000_000), Wages = Usd(1_000_000) },
        };
        foreach (TaxYear other in others)
        foreach (Action<TaxYear, Money> add in kinds)
        foreach (long level in levels)
        {
            TaxYear before = other.Copy(), after = other.Copy();
            add(before, Money.FromUnits(level));
            add(after, Money.FromUnits(level + 1));
            Money extraTax = TaxMath.Work(Rules, after).Total - TaxMath.Work(Rules, before).Total;
            Assert.True(extraTax < Money.FromUnits(1), $"An extra dollar at {level} cost {extraTax}.");
        }
    }

    [Fact]
    public void Tax_on_trillions_is_exact()
    {
        // Worked out separately with 28-digit decimals.
        foreach (decimal wages in new[] { 1_000_000_000m, 1_234_567_890_123m, 20_000_000_000_000m })
        {
            decimal top = wages - 16_600 - 661_375;
            decimal federal = 1_280 + 39_225 * .12m + 57_100 * .22m + 99_200 * .24m + 56_225 * .32m + 396_825 * .35m + top * .37m;
            decimal payroll = 192_300 * .062m + wages * .0145m + (wages - 200_000) * .009m;
            TaxResult result = TaxMath.Work(Rules, new TaxYear { Wages = Usd(wages) });
            Assert.InRange(result.Federal.Cents / 100m - federal, -.03m, .03m);
            Assert.InRange(result.Payroll.Cents / 100m - payroll, -.03m, .03m);
            Assert.InRange(result.Local.Cents / 100m - (wages - 16_600) * .045m, -.01m, .01m);
        }
    }

    [Fact]
    public void Limits_rise_with_prices_so_inflation_alone_never_raises_the_tax_rate()
    {
        TaxRules later = Rules.At(Fix.FromInt(3));
        Assert.Equal(Usd(49_800), later.StandardDeduction);
        Money now = TaxMath.Work(Rules, new TaxYear { Wages = Usd(60_000) }).Total;
        Money then = TaxMath.Work(later, new TaxYear { Wages = Usd(180_000) }).Total;
        Assert.InRange((then - now * Fix.FromInt(3)).Cents, -500, 500);
        Assert.Equal(Rules.Income.Select(b => b.From), Rules.At(Fix.One).Income.Select(b => b.From));
    }

    /// <summary>A tax office with one customer and a full wallet.</summary>
    private sealed class Desk
    {
        public readonly LedgerBook Ledger = new();
        public readonly AccountId Outside, Cash, Savings, Government;
        public readonly TaxOffice Office;
        public readonly TaxFile File;
        public readonly List<Notice> Notices = new();
        public GameDate Today = GameDate.Of(2027, 1, 1);

        public Desk(decimal cash)
        {
            Outside = Ledger.Open(new ActorId(0), AccountKind.Outside);
            Government = Ledger.Open(new ActorId(1), AccountKind.Cash);
            Cash = Ledger.Open(new ActorId(2), AccountKind.Cash);
            Savings = Ledger.Open(new ActorId(2), AccountKind.TaxSavings);
            Office = new TaxOffice(Rules, Ledger, Government, 2027);
            File = Office.Register(new ActorId(2), Cash, Savings);
            Ledger.Transfer(Outside, Cash, Usd(cash));
        }

        public Money Balance(AccountId id) => Ledger.Get(id).Balance;

        public void RunTo(int year, int month, int day)
        {
            GameDate end = GameDate.Of(year, month, day);
            while (Today < end)
            {
                Today = Today.AddDays(1);
                Office.StepDay(Today, Fix.Ratio(4, 100), Fix.One, Notices);
            }
        }
    }

    [Fact]
    public void Quarterly_bills_and_the_year_end_bill_add_up_to_the_whole_tax()
    {
        var desk = new Desk(100_000);
        desk.File.SetAside = true;
        for (int month = 1; month <= 12; month++)
        {
            desk.File.Year.BusinessIncome += Usd(5_000);
            desk.RunTo(month == 12 ? 2028 : 2027, month == 12 ? 1 : month + 1, month == 12 ? 1 : 1);
        }
        desk.RunTo(2028, 5, 1);
        Money expected = TaxMath.Work(Rules, new TaxYear { BusinessIncome = Usd(60_000) }).Total;
        Assert.Equal(expected, desk.Balance(desk.Government));
        Assert.Empty(desk.File.Bills);
        TaxReport report = Assert.Single(desk.File.Reports);
        Assert.Equal((2027, Usd(60_000), expected), (report.Year, report.Income, report.Total));
        Assert.Equal(3, desk.Notices.Count(n => n.Text.StartsWith("Estimated tax")));
        Assert.DoesNotContain(desk.Notices, n => n.Kind == NoticeKind.Urgent && n.Text.Contains("late"));
        Assert.True(report.Balance < expected * Fix.Ratio(35, 100), "The quarterly payments should cover most of the year.");
    }

    [Fact]
    public void Paying_late_costs_only_a_small_fee_and_interest()
    {
        var desk = new Desk(1_000_000);
        desk.File.Year.ShortGains = Usd(200_000);
        desk.RunTo(2027, 4, 1);
        TaxBill bill = Assert.Single(desk.File.Bills);
        Money owed = bill.Owed;
        desk.RunTo(2027, 5, 1);
        // 0.5% for the month plus a twelfth of 4% + 3%.
        Assert.Equal(owed + owed * (Fix.Ratio(5, 1_000) + Fix.Ratio(7, 1_200)), bill.Owed);
        Assert.Contains(desk.Notices, n => n.Kind == NoticeKind.Urgent && n.Text.Contains("due tomorrow"));
        Money paid = desk.Office.PayAll(desk.File);
        Assert.Equal(desk.Balance(desk.Government), paid);
        Assert.Empty(desk.File.Bills);
        Assert.Equal(Money.Zero, desk.File.Owed());
    }

    [Fact]
    public void Too_much_withheld_comes_back_in_february()
    {
        var desk = new Desk(0);
        desk.Ledger.Transfer(desk.Outside, desk.Government, Usd(9_000));
        desk.File.Year.Wages = Usd(30_000);
        desk.File.Year.Withheld = Usd(9_000);
        desk.RunTo(2028, 2, 14);
        Assert.Equal(Money.Zero, desk.Balance(desk.Cash));
        desk.RunTo(2028, 2, 15);
        Money tax = TaxMath.Work(Rules, new TaxYear { Wages = Usd(30_000) }).Total;
        Assert.Equal(Usd(9_000) - tax, desk.Balance(desk.Cash));
        Assert.Equal(tax, desk.Balance(desk.Government));
    }

    [Fact]
    public void An_unpaid_estimate_that_was_too_high_is_lowered_and_never_refunded()
    {
        var desk = new Desk(0);
        desk.File.Year.BusinessIncome = Usd(60_000);
        desk.RunTo(2027, 4, 2);
        Assert.Single(desk.File.Bills);
        desk.File.Year.BusinessCosts = Usd(60_000); // The year turns out to make nothing.
        desk.RunTo(2028, 3, 1);
        Assert.Equal(Money.Zero, desk.File.Refund);
        Assert.Equal(Money.Zero, desk.Balance(desk.Government));
        Assert.All(desk.File.Bills, bill => Assert.True(bill.Owed <= bill.Late));
    }

    [Fact]
    public void Steady_pay_is_withheld_almost_exactly()
    {
        foreach (decimal yearly in new[] { 30_000m, 75_000m, 260_000m, 5_000_000m })
        {
            var desk = new Desk(0);
            Money pay = Usd(yearly) * Fix.Ratio(1, 26);
            for (int i = 0; i < 26; i++) desk.Office.Withhold(desk.File, pay, Money.Zero, 26);
            Money total = TaxMath.Work(Rules, desk.File.Year).Total;
            Assert.InRange((total - desk.File.Year.Withheld).Cents, -100, 100);
        }
    }

    [Fact]
    public void Rates_that_would_make_earning_pointless_are_refused()
    {
        var desk = new Desk(0);
        Assert.True(desk.Office.TrySetRate(TaxRateKind.Income, 6, Fix.Ratio(45, 100)));
        Assert.False(desk.Office.TrySetRate(TaxRateKind.Income, 6, Fix.Ratio(60, 100)));
        Assert.False(desk.Office.TrySetRate(TaxRateKind.Sales, 0, Fix.Ratio(-1, 100)));
        Assert.False(desk.Office.TrySetRate(TaxRateKind.Sales, 0, Fix.Ratio(61, 100)));
        Assert.Equal(Fix.Ratio(45, 100), desk.Office.Rules.GetRate(TaxRateKind.Income, 6));
        Assert.Equal(Fix.Ratio(37, 100), Rules.GetRate(TaxRateKind.Income, 6));
    }
}
