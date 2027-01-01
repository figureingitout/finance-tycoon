using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>How far the run is toward what it was started for. A result never changes once it is there.</summary>
    public sealed class GoalState
    {
        /// <summary>Days in a row that the goal has been held so far.</summary>
        public int HeldDays { get; internal set; }

        /// <summary>True once the time is up or the goal is reached.</summary>
        public bool IsDone { get; internal set; }
        public GameDate DoneOn { get; internal set; }

        /// <summary>True if the last of the family died before the goal was reached or the time was up.</summary>
        public bool EndedEarly { get; internal set; }

        /// <summary>Net worth and place in the world at that moment.</summary>
        public Money Worth { get; internal set; }
        public long Place { get; internal set; }

        /// <summary>For challenges: how it ended, and what it is about. The numbers are 0 when there is none.</summary>
        public ChallengeLoss Loss { get; internal set; }
        public Medal Medal { get; internal set; }
        public int Debt { get; internal set; }
        public int Firm { get; internal set; }

        internal void Sync(StateSync s)
        {
            HeldDays = s.Value("held_days", HeldDays);
            IsDone = s.Value("is_done", IsDone);
            DoneOn = s.Value("done_on", DoneOn);
            EndedEarly = s.Value("ended_early", EndedEarly);
            Worth = s.Value("worth", Worth);
            Place = s.Value("place", Place);
            Loss = (ChallengeLoss)s.Value("loss", (int)Loss);
            Medal = (Medal)s.Value("medal", (int)Medal);
            Debt = s.Value("debt", Debt);
            Firm = s.Value("firm", Firm);
        }
    }

    /// <summary>What the run was started for. Everything keeps working after it is reached or the time is up.</summary>
    public sealed partial class GameWorld
    {
        public GoalState Goal { get; } = new GoalState();
        public GameDate Started => _clock.Start;

        /// <summary>The first day that no longer counts, for time-based runs.</summary>
        public GameDate GoalEnds
        {
            get
            {
                int year = Started.Year + Rules.Years;
                return GameDate.Of(year, Started.Month, Math.Min(Started.Day, GameDate.DaysInMonth(year, Started.Month)));
            }
        }

        /// <summary>Looks once a day, as the day begins, so that a price that jumps for an hour changes nothing.</summary>
        private void StepGoal()
        {
            if (_clock.Hour != 0 || Goal.IsDone) return;
            if (Challenge != null) StepChallenge(Challenge);
            else if (Rules.Mode == GameMode.TimeBased)
            {
                if (Today >= GoalEnds) Finish("Your " + (Rules.Years == 1 ? "year is" : Rules.Years + " years are") + " over. ");
            }
            else if (Rules.Mode == GameMode.WealthTarget)
            {
                if (!IsAtGoal())
                {
                    if (Goal.HeldDays > 0 && Rules.HoldDays > 0) Tell(Player, NoticeKind.Info, "You are below your goal again, so the days you held it start over.", NoticeTopic.Goal);
                    Goal.HeldDays = 0;
                    return;
                }
                if (Goal.HeldDays == 0 && Rules.HoldDays > 0) Tell(Player, NoticeKind.Info, "You are at your goal. Hold it for " + Rules.HoldDays + " days to win.", NoticeTopic.Goal);
                Goal.HeldDays++;
                if (Goal.HeldDays > Rules.HoldDays) Finish("You reached your goal. ");
            }
        }

        /// <summary>Whether the player has what a wealth-target run asks for right now.</summary>
        public bool IsAtGoal()
        {
            Money worth = NetWorthOf(PlayerPerson);
            return Rules.Target > Money.Zero ? worth >= Rules.Target : HasRichList && PlaceOf(worth) == 1;
        }

        /// <summary>The last of the family died. A result that was already there stays.</summary>
        private void EndRun(string what)
        {
            if (Goal.IsDone)
            {
                Tell(Player, NoticeKind.Urgent, what + "Your run is over.", NoticeTopic.Goal);
                return;
            }
            Goal.EndedEarly = true;
            if (Challenge != null) Goal.Loss = ChallengeLoss.Died;
            Finish(what, "Your family's story ends with ");
        }

        private void Finish(string what, string with = "You have ")
        {
            Goal.IsDone = true;
            Goal.DoneOn = Today;
            Goal.Worth = NetWorthOf(PlayerPerson);
            Goal.Place = PlaceOf(Goal.Worth);
            Tell(Player, NoticeKind.Urgent, what + with + Goal.Worth.Said + ".", NoticeTopic.Goal);
        }
    }
}
