using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    public enum PlayStyle
    {
        /// <summary>Never does anything after the first job. The game must stay playable.</summary>
        Idle = 1,

        /// <summary>Spends whatever comes in, never plans and ignores tax bills.</summary>
        Careless = 2,

        /// <summary>Works, changes jobs now and then, and lives within their means.</summary>
        Average = 3,

        /// <summary>Studies, does side work, climbs quickly and keeps costs low.</summary>
        Skilled = 4,

        /// <summary>The same as skilled, and puts half of each paycheck into retirement savings.</summary>
        Saver = 5,

        /// <summary>The same as the saver, but borrows all it can and goes bankrupt on purpose, over and over.</summary>
        Defaulter = 6,

        /// <summary>The same as skilled, and puts its savings into small businesses with a manager.</summary>
        Owner = 7,
    }

    /// <summary>
    /// A simple computer player, used to check balance over many games. It decides once a week and acts only
    /// through commands, like anyone else.
    /// </summary>
    public sealed class LifePlayer
    {
        private readonly GameWorld _world;
        private readonly PlayStyle _style;

        public LifePlayer(GameWorld world, PlayStyle style)
        {
            _world = world;
            _style = style;
        }

        /// <summary>The day the first brokerage account was opened, if it has been.</summary>
        public GameDate? BrokerageOpened { get; private set; }

        /// <summary>Call after each tick.</summary>
        public void Act()
        {
            if (_world.Hour != 12 || (_world.Today.Weekday != 2 && _world.CurrentTick > GameClock.TicksPerDay)) return;
            Person me = _world.PlayerPerson;
            if (me.Job.Length == 0 && me.Applications.Count == 0) Submit(new ApplyForJob(SafeJob()));
            if (_style == PlayStyle.Idle) return;

            LookForBetterJob(me);
            if (!me.HasBrokerage && Cash > _world.Life.Settings.BrokerageMinimum + _world.Life.MonthlySpending(me) * Fix.Ratio(1, 2)
                && Submit(new OpenBrokerage(_world.Life.Settings.BrokerageMinimum)))
                BrokerageOpened = _world.Today;
            if (_style == PlayStyle.Careless)
            {
                LiveLarge(me);
                BorrowFreely(me);
                return;
            }
            Plan(me);
            if (_style == PlayStyle.Skilled || _style == PlayStyle.Saver || _style == PlayStyle.Owner) BuildCredit(me);
            if (_style == PlayStyle.Owner)
            {
                LookForBusiness(me);
                return;
            }
            if (_style < PlayStyle.Saver) return;
            if (me.RetirementShare == Fix.Zero) Submit(new SetRetirementShare(Fix.Ratio(1, 2)));
            if (_style == PlayStyle.Saver) return;
            if (_world.CanFile(me)) Submit(new FileBankruptcy());
            else BorrowFreely(me);
        }

        private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;

        private void LookForBetterJob(Person me)
        {
            if (_style < PlayStyle.Skilled && _world.Today.Day > 7) return;
            JobInfo? best = null;
            Money bestValue = Money.Zero;
            foreach (JobInfo job in _world.Life.Settings.Jobs)
            {
                if (job.Id == me.Job || me.TurnedDown.Exists(x => x.Job == job.Id) || me.Applications.Exists(x => x.Job == job.Id)) continue;
                Fix chance = _world.Life.OfferChance(me, job);
                Money pay = _world.Life.OfferedPay(me, job);
                if (pay < me.YearlyPay * Fix.Ratio(108, 100) || chance < Fix.Ratio(_style >= PlayStyle.Skilled ? 10 : 35, 100)) continue;
                Money value = pay * chance;
                if (value <= bestValue) continue;
                best = job;
                bestValue = value;
            }
            if (best != null) Submit(new ApplyForJob(best.Id));
        }

        private void LiveLarge(Person me)
        {
            List<LivingKind> living = _world.Life.Settings.Living;
            for (int i = 0; i < living.Count; i++)
            {
                int now = living[i].Options.FindIndex(x => x.Id == me.Living[i]);
                if (now + 1 < living[i].Options.Count) Submit(new ChooseLiving(living[i].Id, living[i].Options[now + 1].Id));
            }
        }

        /// <summary>Takes every loan and card on offer, pays the least it can, and goes bankrupt when that ends badly.</summary>
        private void BorrowFreely(Person me)
        {
            if (_world.CanFile(me) && me.Overdue.Count > 0)
            {
                Submit(new FileBankruptcy());
                return;
            }
            if (_world.Today.Day > 7) return;
            CreditSettings credit = _world.Life.Settings.Credit;
            foreach (CardProduct card in credit.Cards)
            {
                CreditOffer offer = _world.Life.OfferFor(me, card, _world.Today);
                if (!offer.Approved || !Submit(new OpenCard(card.Id, card.Secured ? _world.Life.LowestDeposit(card) : Money.Zero))) continue;
                Submit(new SetCard(me.Credit.Accounts[me.Credit.Accounts.Count - 1].Number, CardUse.EverydayBills, false));
            }
            foreach (LoanProduct loan in credit.Loans)
            {
                int months = loan.Months[loan.Months.Count - 1];
                CreditOffer offer = _world.Life.OfferFor(me, loan, months, _world.Today);
                if (offer.Approved) Submit(new TakeLoan(loan.Id, offer.Most, months));
            }
        }

        /// <summary>One card, paid in full. It starts with a deposit and moves to a better card when the score allows.</summary>
        private void BuildCredit(Person me)
        {
            if (_world.Today.Day > 7 || me.Credit.Accounts.Exists(account => account.IsCard && !account.IsClosed && account.Kind == CreditKind.Card)) return;
            bool any = me.Credit.Accounts.Exists(account => account.IsCard && !account.IsClosed);
            List<CardProduct> cards = _world.Life.Settings.Credit.Cards;
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                CardProduct card = cards[i];
                if ((card.Secured && any) || !_world.Life.OfferFor(me, card, _world.Today).Approved) continue;
                Money deposit = card.Secured ? _world.Life.LowestDeposit(card) : Money.Zero;
                if (Cash > deposit * Fix.FromInt(4) + _world.Life.MonthlySpending(me) * Fix.Ratio(1, 2) && Submit(new OpenCard(card.Id, deposit))) return;
            }
        }

        private void Plan(Person me)
        {
            if (_style == PlayStyle.Average)
            {
                if (_world.Taxes.FileOf(_world.Player).Bills.Count > 0) Submit(new PayTaxes());
                return;
            }
            if (!_world.Taxes.FileOf(_world.Player).SetAside) Submit(new SetTaxSaving(true));
            if (me.Course.Length == 0)
            {
                foreach (CourseInfo course in _world.Life.Settings.Courses)
                {
                    if (me.FinishedCourses.Contains(course.Id) || (course.Credential.Length > 0 && me.Credentials.Contains(course.Credential))) continue;
                    if (Cash < course.Cost * _world.Macro.PriceLevel + _world.Life.MonthlySpending(me)) continue;
                    if (Submit(new StartCourse(course.Id, 12))) break;
                }
            }
            int free = LifeEngine.MostWeeklyHours - _world.Life.PlannedHours(me);
            if (me.SideJobs.Count == 0 && free > 14) Submit(new PlanSideWork(_world.Life.Settings.SideWork[0].Id, Math.Min(12, free)));
        }

        /// <summary>Buys the business that earns the most for its price, and leaves it to its manager.</summary>
        private void LookForBusiness(Person me)
        {
            if (!_world.HasFirms || _world.Today.Day > 7 || _world.Firms.OwnedBy(_world.Player) >= 5) return;
            Money most = (Cash - _world.Life.MonthlySpending(me) * Fix.FromInt(3)) * Fix.Ratio(85, 100);
            Firm? best = null;
            Fix bestReturn = Fix.Ratio(15, 100);
            foreach (Firm firm in _world.Firms.Firms)
            {
                if (firm.Owner != null || firm.IsAbroad || !firm.IsForSale || firm.Asking > most || firm.TalksFrom > _world.Today) continue;
                Money earns = firm.LastYear(q => q.Profit) - (firm.RunByOwner ? _world.Firms.Managers(firm)[0].YearlyPay : Money.Zero);
                Fix a = Fix.Ratio(earns.Cents, firm.Asking.Cents);
                if (a <= bestReturn) continue;
                best = firm;
                bestReturn = a;
            }
            if (best != null && Submit(new BuyFirm(best.Number, best.Asking))) Submit(new SetFirmPlan(best.Number, best.NextPlan, true));
        }

        private string SafeJob() => _world.Life.Settings.Jobs.Find(job => job.AlwaysHires)!.Id;

        private bool Submit(Command command) =>
            _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command).Accepted;
    }
}
