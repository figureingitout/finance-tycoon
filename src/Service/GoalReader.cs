using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Reads goals, the rich list and achievements out of a world. Never changes it.</summary>
    internal static class GoalReader
    {
        /// <summary>What a run is for, such as "10 years" or "$1 billion, held for 90 days". Empty without a goal.</summary>
        public static string Short(GameWorld world) => world.Challenge != null ? "Challenge: " + world.Challenge.Name : Short(world.Rules.Mode, world.Rules.Years, world.Rules.Target, world.Rules.HoldDays);

        public static string Short(GameMode mode, int years, Money target, int holdDays) =>
            mode == GameMode.TimeBased ? years == 1 ? "1 year" : years + " years"
            : mode == GameMode.WealthTarget ? (target > Money.Zero ? target.Said : "Richest in the world") + (holdDays > 0 ? ", held for " + holdDays + " days" : "") : "";

        public static GoalView Goal(GameWorld world, RunMarks marks)
        {
            RunRules rules = world.Rules;
            Money worth = world.NetWorthOf(world.PlayerPerson);
            Money richest = world.HasRichList ? world.RichList()[0].Worth : Money.Zero;
            WealthTitle? next = Honors.TitleAfter(worth);
            var view = new GoalView
            {
                Mode = rules.Mode, Years = rules.Years, Started = world.Started, Target = rules.Target, HoldDays = rules.HoldDays, HeldDays = Math.Min(world.Goal.HeldDays, rules.HoldDays),
                Worth = worth, Place = world.PlaceOf(worth), RichestWorth = richest, Title = Honors.TitleOf(worth), NextTitle = next?.Name ?? "", NextTitleAt = next?.From ?? Money.Zero,
                Earned = marks.Earned.Count, AllAchievements = Honors.All.Count,
                IsDone = world.Goal.IsDone, DoneOn = world.Goal.DoneOn, DoneWorth = world.Goal.Worth, DonePlace = world.Goal.Place, ResultSeen = marks.ResultSeen, EndedEarly = world.Goal.EndedEarly, IsOver = world.HasFamilies && world.FamilyOf(world.Player).IsOver, Aging = world.Rules.Aging,
                BestWorth = Money.Max(worth, marks.BestWorth), BestWorthOn = marks.BestWorth >= worth ? marks.BestWorthOn : world.Today, BestYear = marks.BestYear, BestProfit = marks.BestProfit, BestProperty = marks.BestProperty, BestBank = marks.BestBank,
                OwnerActed = world.Reserve.OwnerActed, Difficulty = rules.Difficulty,
            };
            if (rules.Mode == GameMode.TimeBased)
            {
                view.Ends = world.GoalEnds;
                view.Progress = Fix.Min(Fix.One, Fix.Ratio(world.Today.DayNumber - world.Started.DayNumber, view.Ends.DayNumber - world.Started.DayNumber));
            }
            else if (rules.Mode == GameMode.WealthTarget)
            {
                Money target = rules.Target > Money.Zero ? rules.Target : richest;
                view.Progress = view.IsDone && !view.EndedEarly ? Fix.One : target <= Money.Zero ? Fix.Zero : Fix.Clamp(Fix.Ratio(Money.Min(worth, target).Cents, target.Cents), Fix.Zero, Fix.One);
            }
            else if (world.Challenge != null)
            {
                view.Progress = world.ChallengeProgress;
                view.Challenge = Challenge(world, world.Challenge);
            }
            return view;
        }

        private static ChallengeView Challenge(GameWorld world, ChallengeInfo challenge)
        {
            RunRules rules = world.Rules;
            var view = new ChallengeView
            {
                Id = challenge.Id, Name = challenge.Name, Goal = challenge.Goal, GoldDays = rules.GoldDays, SilverDays = rules.SilverDays, NotAllowed = challenge.NotAllowed,
                Medal = world.Goal.Medal, Loss = world.Goal.Loss, Days = (world.Goal.IsDone ? world.Goal.DoneOn : world.Today).DayNumber - world.Started.DayNumber,
            };
            view.Rules.AddRange(challenge.Rules);
            if (world.IsInChallenge) foreach (PlayArea area in Enum.GetValues(typeof(PlayArea))) if (area != PlayArea.Other && !challenge.Allows(area)) view.Closed.Add(area);
            if (challenge.Goal == ChallengeGoal.ClearDebt)
            {
                view.Began = rules.Target;
                if (world.ChallengeDebt is CreditAccount debt) (view.Left, view.Payment, view.Rate, view.Debt) = (debt.Balance, debt.Payment, debt.Rate, debt.Number);
                view.Others = world.PlayerPerson.Credit.Owed() - view.Left;
            }
            else if (challenge.Goal == ChallengeGoal.TurnAround)
            {
                (view.Began, view.QuartersNeeded) = (rules.Target, rules.HoldDays);
                if (world.ChallengeFirm is Firm firm) (view.Firm, view.FirmName, view.Left, view.Bills, view.Quarters) = (firm.Number, firm.Name, firm.Debt, firm.Bills, GameWorld.GoodQuartersOf(firm));
            }
            else view.Property = world.PropertyAfterDebts;
            return view;
        }

        public static RichListView List(GameWorld world)
        {
            var view = new RichListView { Mine = world.NetWorthOf(world.PlayerPerson) };
            if (!world.HasRichList) return view;
            view.MyPlace = world.PlaceOf(view.Mine);
            bool placed = false;
            foreach (RichPlace item in world.RichList())
            {
                if (!placed && view.Mine >= item.Worth)
                {
                    placed = true;
                    AddMe(world, view);
                }
                if (view.Rows.Count < world.RichListLength) view.Rows.Add(Row(world, item, view.Rows.Count + 1));
                if (!placed) view.Ahead = Row(world, item, view.Rows.Count);
            }
            view.Entry = view.Rows[view.Rows.Count - 1].Worth;
            return view;
        }

        private static void AddMe(GameWorld world, RichListView view) => view.Rows.Add(new RichRow
        {
            Place = view.Rows.Count + 1, Name = world.Actors.NameOf(world.Player), Age = world.PlayerPerson.AgeOn(world.Today), Worth = view.Mine,
        });

        private static RichRow Row(GameWorld world, RichPlace item, int place) => new RichRow
        {
            Place = place, Number = item.Person.Number, Name = item.Person.Name, Source = item.Person.Source, Age = item.Person.AgeOn(world.Today), Worth = item.Worth, Change = item.Worth - item.Person.MonthStart,
        };

        public static RichPersonView? Person(GameWorld world, int number)
        {
            if (!world.HasRichList) return null;
            List<RichRow> rows = List(world).Rows;
            RichPlace found = world.RichList().Find(item => item.Person != null && item.Person.Number == number);
            if (found.Person == null) return null;

            // Someone the player pushed off the end still exists, right below it.
            var view = new RichPersonView { Row = rows.Find(row => row.Number == number) ?? Row(world, found, rows.Count + 1), Other = found.Person.Other };
            foreach (FamilyStake stake in found.Person.Stakes)
            {
                Company? company = world.Companies.At(stake.Listing);
                if (company == null) continue;
                view.Stakes.Add(new RichStakeView { CompanyId = company.Settings.Id, Company = company.Settings.Name, Part = Fix.Ratio(stake.Shares, company.Shares), Worth = Sim.Markets.Exchange.Cost(world.Exchange.Listings[stake.Listing].Last, stake.Shares) });
            }
            foreach (RichPlace item in world.RichList())
            {
                if (item.Person.LastName != found.Person.LastName || item.Person.Number == number) continue;
                RichRow? row = rows.Find(other => other.Number == item.Person.Number);
                if (row != null) view.Family.Add(row);
            }
            return view;
        }

        public static List<AchievementView> Achievements(RunMarks marks)
        {
            var found = new List<AchievementView>();
            foreach (Achievement item in Honors.All)
            {
                int at = marks.Earned.FindIndex(earned => earned.Id == item.Id);
                found.Add(new AchievementView { Id = item.Id, Group = item.Group, Title = item.Title, Text = item.Text, IsEarned = at >= 0, On = at >= 0 ? marks.Earned[at].On : default });
            }
            return found;
        }

        public static RunResult Result(GameWorld world, RunMarks marks, string runId, long now)
        {
            RunRules rules = world.Rules;
            Money worth = world.NetWorthOf(world.PlayerPerson);
            var result = new RunResult
            {
                RunId = runId, Player = world.Actors.NameOf(world.Player), Mode = rules.Mode, Years = rules.Years, Target = rules.Target, HoldDays = rules.HoldDays, Challenge = rules.Challenge, ChallengeName = world.Challenge?.Name ?? "", Medal = world.Goal.Medal, StartingCash = rules.StartingCash, Difficulty = rules.Difficulty, Surprises = rules.Surprises, WorldEvents = rules.WorldEvents,
                Seed = world.Seed, SavedAt = now, Today = world.Today, Worth = worth, BestWorth = Money.Max(worth, marks.BestWorth), BestYear = marks.BestYear, BestProfit = marks.BestProfit, BestProperty = marks.BestProperty, BestBank = marks.BestBank,
                IsDone = world.Goal.IsDone, DoneOn = world.Goal.DoneOn, DoneWorth = world.Goal.Worth, DonePlace = world.Goal.Place, DaysToGoal = world.Goal.IsDone ? world.Goal.DoneOn.DayNumber - world.Started.DayNumber : 0,
                IsFair = !world.Reserve.OwnerActed, Aging = world.Rules.Aging, EndedEarly = world.Goal.EndedEarly, Generation = world.HasFamilies ? world.FamilyOf(world.Player).Generation : 1,
            };
            result.Earned.AddRange(marks.Earned);
            return result;
        }
    }
}
