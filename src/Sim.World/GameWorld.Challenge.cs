using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Why a challenge was lost.</summary>
    public enum ChallengeLoss
    {
        None = 0,
        Bankrupt = 1,

        /// <summary>A challenge lasts one lifetime.</summary>
        Died = 2,

        /// <summary>The business was sold, closed or given away.</summary>
        BusinessGone = 3,
    }

    public enum Medal
    {
        None = 0,
        Bronze = 1,
        Silver = 2,
        Gold = 3,
    }

    /// <summary>Challenge runs: how they begin, what they leave out, and when they are won or lost. Once that is settled everything opens up.</summary>
    public sealed partial class GameWorld
    {
        private const int DaysInMonths = 12;

        /// <summary>The challenge this run was started for, or null.</summary>
        public ChallengeInfo? Challenge { get; private set; }

        /// <summary>True until the challenge is won or lost.</summary>
        public bool IsInChallenge => Challenge != null && !Goal.IsDone;

        /// <summary>The debt that the challenge is about, or null when it is paid off.</summary>
        public CreditAccount? ChallengeDebt
        {
            get
            {
                CreditAccount? debt = Goal.Debt == 0 ? null : PlayerPerson.Credit.Find(Goal.Debt);
                return debt == null || debt.IsClosed ? null : debt;
            }
        }

        /// <summary>The business that the challenge is about, or null once it is no longer the player's.</summary>
        public Firm? ChallengeFirm
        {
            get
            {
                Firm? firm = Goal.Firm == 0 ? null : _firms?.Find(Goal.Firm);
                return firm != null && firm.Owner == Player ? firm : null;
            }
        }

        /// <summary>How many quarters in a row, up to the last one, the business has earned money since the player has it.</summary>
        public static int GoodQuartersOf(Firm firm)
        {
            int count = 0;
            for (int i = firm.Reports.Count - 1; i >= 0 && firm.Reports[i].OwnProfit > Money.Zero && IsSince(firm.Reports[i], firm.OwnedSince); i--) count++;
            return count;
        }

        private static bool IsSince(FirmReport report, GameDate day) => report.Year > day.Year || (report.Year == day.Year && report.Quarter >= day.Quarter);

        /// <summary>What the player's property is worth after everything they owe.</summary>
        public Money PropertyAfterDebts => EstateWorth(PlayerPerson) - PlayerPerson.Credit.Owed();

        /// <summary>How much of the challenge is done, from 0 to 1.</summary>
        public Fix ChallengeProgress
        {
            get
            {
                if (Challenge == null) return Fix.Zero;
                if (Goal.Medal != Medal.None) return Fix.One;
                if (Goal.IsDone) return Fix.Zero;
                switch (Challenge.Goal)
                {
                    case ChallengeGoal.ClearDebt: return Fix.One - PartOf(ChallengeDebt?.Balance ?? Money.Zero, Rules.Target);
                    case ChallengeGoal.TurnAround:
                        if (!(ChallengeFirm is Firm firm)) return Fix.Zero;
                        return (Fix.Min(Fix.One, Fix.Ratio(GoodQuartersOf(firm), Math.Max(1, Rules.HoldDays))) + Fix.One - PartOf(firm.Debt, Rules.Target)) / Fix.FromInt(2);
                    default: return PartOf(PropertyAfterDebts, Rules.Target);
                }
            }
        }

        private static Fix PartOf(Money amount, Money whole) => whole <= Money.Zero || amount <= Money.Zero ? Fix.Zero : Fix.Ratio(Money.Min(amount, whole).Cents, whole.Cents);

        private ChallengeInfo? ChallengeOf(RunRules rules)
        {
            if (rules.Mode != GameMode.Challenge) return null;
            return Settings.Challenges?.Find(rules.Challenge) ?? throw new ArgumentException("This era has no challenge called " + rules.Challenge + ".", nameof(rules));
        }

        /// <summary>Gives the player what the challenge begins with. The numbers it is measured by go into the rules, so that they never change during a run.</summary>
        private void OpenChallenge(ChallengeInfo challenge)
        {
            Rules.GoldDays = challenge.GoldDays;
            Rules.SilverDays = challenge.SilverDays;
            Rules.Target = challenge.Target;
            if (challenge.Debt is StartingDebt debt)
            {
                Rules.Target = debt.Amount;
                Goal.Debt = PlayerPerson.Credit.Add(new CreditAccount { Kind = CreditKind.OldDebt, Name = debt.Name, Opened = Today, Balance = debt.Amount, Borrowed = debt.Amount, Rate = debt.Rate, Payment = debt.LeastPayment }).Number;
            }
            if (challenge.Business is FailingBusiness state)
            {
                if (!HasFirms) throw new ArgumentException("This challenge needs a world with private businesses.");
                FirmKind kind = Firms.Settings.Find(state.Kind) ?? throw new ArgumentException("There is no kind of business called " + state.Kind + ".");
                int region = HasEstate ? Map.Cities[PlayerPerson.City].Region : 0;
                var condition = new FirmCondition(state.Sites, state.Quality, state.Reputation, state.Morale, state.Skill, state.Price, state.Staff, state.Debt, state.Rate, state.Cash);
                Firm firm = Firms.Inherit(kind, region, condition, Player, PlayerCash, Today);
                Goal.Firm = firm.Number;
                Rules.Target = firm.Debt;
                Rules.HoldDays = state.GoodQuarters;
            }
        }

        /// <summary>Once a day, before the goal of any other run would be looked at.</summary>
        private void StepChallenge(ChallengeInfo challenge)
        {
            Person me = PlayerPerson;
            if (me.Credit.Filing || me.Credit.Bankruptcies.Count > 0) Lose(ChallengeLoss.Bankrupt, "you went bankrupt");
            else if (HasFamilies && FamilyOf(Player).Generation > 1) Lose(ChallengeLoss.Died, "it had to be won in one lifetime");
            else if (Goal.Firm != 0 && ChallengeFirm == null) Lose(ChallengeLoss.BusinessGone, "the business is no longer yours");
            if (Goal.IsDone) return;
            SetChallengePayment(challenge);
            if (IsChallengeWon(challenge)) Win(challenge);
        }

        private bool IsChallengeWon(ChallengeInfo challenge)
        {
            switch (challenge.Goal)
            {
                case ChallengeGoal.ClearDebt: return ChallengeDebt == null && NetWorthOf(PlayerPerson) >= Money.Zero;
                case ChallengeGoal.TurnAround: return ChallengeFirm is Firm firm && firm.Debt == Money.Zero && firm.Bills == Money.Zero && GoodQuartersOf(firm) >= Rules.HoldDays;
                default: return PropertyAfterDebts >= Rules.Target;
            }
        }

        /// <summary>The lenders agreed to take a part of what comes in, so whoever earns little pays little.</summary>
        private void SetChallengePayment(ChallengeInfo challenge)
        {
            if (Today.Day != 1 || !(challenge.Debt is StartingDebt terms) || !(ChallengeDebt is CreditAccount debt)) return;
            Money month = Money.FromCents(_life.YearlyIncome(PlayerPerson).Cents / DaysInMonths);
            debt.Payment = Money.Max(terms.LeastPayment, month * terms.OfIncome);
        }

        private void Win(ChallengeInfo challenge)
        {
            long days = Today.DayNumber - Started.DayNumber;
            Goal.Medal = days <= Rules.GoldDays ? Medal.Gold : days <= Rules.SilverDays ? Medal.Silver : Medal.Bronze;
            string medal = Goal.Medal == Medal.Gold ? "gold" : Goal.Medal == Medal.Silver ? "silver" : "bronze";
            Finish("You won the challenge \u201c" + challenge.Name + "\u201d and earned " + medal + ". ");
        }

        private void Lose(ChallengeLoss why, string because)
        {
            Goal.Loss = why;
            Finish("The challenge is lost, because " + because + ". You can play on without it. ");
        }

        /// <summary>Says no to what the challenge leaves out. A challenge lists what it allows, so parts of the game that come later are left out too.</summary>
        private bool IsLeftOut(ActorId actor, Command command, out string message)
        {
            message = "";
            if (actor != Player || !IsInChallenge || Challenge!.Allows(AreaOf(command))) return false;
            message = Challenge.NotAllowed;
            return true;
        }

        /// <summary>Which part of the game a command belongs to.</summary>
        public static PlayArea AreaOf(Command command)
        {
            switch (command)
            {
                case ApplyForJob _:
                case QuitJob _:
                case WorkShift _:
                case PlanSideWork _:
                case StartCourse _:
                case SetStudyHours _:
                case DropCourse _:
                case ChooseLiving _:
                case SetAccountant _:
                case SetTaxSaving _:
                case PayTaxes _:
                case WatchMarket _:
                case AddLaunches _:
                case GivingCommand _:
                    return PlayArea.Life;
                case SetRetirementShare _:
                case WithdrawRetirement _:
                    return PlayArea.Retirement;
                case PayDebt _:
                case TakeLoan _:
                case OpenCard _:
                case SetCard _:
                case TakeCardCash _:
                case CloseCard _:
                case FileBankruptcy _:
                    return PlayArea.Credit;
                case EstateCommand _:
                case OpenOffice _:
                case StaffOffice _:
                case CloseOffice _:
                    return PlayArea.Property;
                case MakeLivingTrust _:
                case OpenTrust _:
                case GiveToTrust _:
                case SetTrust _:
                case TakeFromTrust _:
                    return PlayArea.Trusts;
                case FamilyCommand _: return PlayArea.Family;
                case PlaceCommand _: return PlayArea.Travel;
                case RivalCommand _: return PlayArea.Rivals;
                case Decide _: return PlayArea.Choices;
                case ThingCommand _: return PlayArea.Things;
                case OpenBrokerage _:
                case PlaceOrder _:
                case ChangeOrder _:
                case CancelOrder _:
                case RollFuture _:
                case TradeOptions _:
                case CancelOptionOrder _:
                case UseOptions _:
                case MoveCoins _:
                case MoveBrokerageCash _:
                case SetMargin _:
                    return PlayArea.Shares;
                case BidForLaunch _:
                case GoPublic _:
                case MakeOffer _:
                case WithdrawOffer _:
                case SetCompanyPlan _:
                case IssueShares _:
                case SplitShares _:
                    return PlayArea.Companies;
                case FirmCommand _: return PlayArea.Businesses;
                case StorageCommand _: return PlayArea.Goods;
                case BankCommand _: return PlayArea.Banks;
                case FundCommand _:
                case ManagerCommand _:
                    return PlayArea.Funds;
                case CasinoCommand _: return PlayArea.Casinos;
                case GiantCommand _: return PlayArea.Giants;
                default: return PlayArea.Other;
            }
        }
    }
}
