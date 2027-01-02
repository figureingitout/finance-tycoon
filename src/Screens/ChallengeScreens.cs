using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Challenge runs: picking one, how far it is, and what it leaves closed until it is over.</summary>
    internal static class ChallengeScreens
    {
        /// <summary>What a page belongs to. Only pages that lead to something a challenge can close are here.</summary>
        private static readonly Dictionary<string, PlayArea> Areas = new Dictionary<string, PlayArea>
        {
            ["market"] = PlayArea.Shares, ["company"] = PlayArea.Shares, ["desk"] = PlayArea.Shares, ["order"] = PlayArea.Shares, ["money"] = PlayArea.Shares,
            ["options"] = PlayArea.Shares, ["option"] = PlayArea.Shares, ["wallet"] = PlayArea.Shares,
            ["launches"] = PlayArea.Companies, ["launch"] = PlayArea.Companies, ["offer"] = PlayArea.Companies, ["gopublic"] = PlayArea.Companies,
            ["companies"] = PlayArea.Businesses, ["firms"] = PlayArea.Businesses, ["firm"] = PlayArea.Businesses, ["founding"] = PlayArea.Businesses, ["firmnations"] = PlayArea.Businesses, ["firmnation"] = PlayArea.Businesses,
            ["good"] = PlayArea.Goods, ["keep"] = PlayArea.Goods, ["kept"] = PlayArea.Goods, ["shipping"] = PlayArea.Goods, ["goodabroad"] = PlayArea.Goods, ["import"] = PlayArea.Goods,
            ["banks"] = PlayArea.Banks, ["bank"] = PlayArea.Banks, ["openbank"] = PlayArea.Banks, ["bankguide"] = PlayArea.Banks,
            ["hedgefund"] = PlayArea.Funds, ["myfund"] = PlayArea.Funds, ["assetmanager"] = PlayArea.Funds, ["etfbuild"] = PlayArea.Funds,
            ["casinos"] = PlayArea.Casinos, ["casino"] = PlayArea.Casinos, ["things"] = PlayArea.Things, ["dealer"] = PlayArea.Things, ["trusts"] = PlayArea.Trusts, ["newtrust"] = PlayArea.Trusts,
            ["giants"] = PlayArea.Giants, ["giantstart"] = PlayArea.Giants,
        };

        /// <summary>Pages where one tap can end the challenge about a business.</summary>
        private static readonly string[] LosesFirm = { "firmsell", "firmowner", "gopublic" };

        // ---- Picking one ------------------------------------------------------------------------------------

        /// <summary>All of them, with the best medal so far. The picked one says its rules.</summary>
        public static void AddList(Page page, ScreenKit kit, string picked, Action<string> pick)
        {
            RecordBook book = kit.Session.Records();
            foreach (ChallengeInfo item in All(kit))
            {
                Medal best = book.BestMedal(item.Id);
                string id = item.Id;
                page.Add("challenge " + id, new RowItem
                {
                    Icon = "medal", Title = item.Name, Detail = item.About, Note = best == Medal.None ? "" : MedalName(best), NoteTone = Tone.Accent, Chosen = id == picked,
                    Tap = PageButton.Do("Pick", "Play the challenge: " + item.Name, () => { pick(id); return ""; }),
                });
                if (id != picked) continue;
                AddRules(page, item.Rules);
                page.Text("medals", "Gold: within " + Years(item.GoldDays) + ". Silver: within " + Years(item.SilverDays) + ". Bronze: whenever you win.", Tone.Normal);
            }
        }

        public static List<ChallengeInfo> All(ScreenKit kit) => kit.Session.Pack.Settings.Challenges?.All ?? new List<ChallengeInfo>();

        private static void AddRules(Page page, IReadOnlyList<string> rules)
        {
            for (int i = 0; i < rules.Count; i++) page.Text("rule " + i, rules[i], Tone.Normal);
        }

        /// <summary>Such as "2 and a half years".</summary>
        private static string Years(int days)
        {
            int halves = (int)((days * 200L + 18_262) / 36_525), years = halves / 2;
            if (halves % 2 == 0) return Words.Count(years, "year");
            return years == 0 ? "half a year" : Words.Number(years) + " and a half years";
        }

        public static string MedalName(Medal medal) => medal == Medal.None ? "" : medal.ToString();

        // ---- How far it is ----------------------------------------------------------------------------------

        public static string Ended(ChallengeView challenge) => challenge.Medal != Medal.None ? "You won the challenge" : "The challenge is lost";

        /// <summary>One line for other screens.</summary>
        public static string Where(ChallengeView now)
        {
            switch (now.Goal)
            {
                case ChallengeGoal.ClearDebt: return now.Left > Money.Zero ? Words.Money(now.Left) + " of debt left" : "The debt is gone. Now own more than you owe";
                case ChallengeGoal.TurnAround: return Quarters(now) + (now.Left > Money.Zero ? ", " + Words.Money(now.Left) + " of its loan left" : ", and the loan is gone");
                default: return Words.Money(now.Property) + " of property after debts";
            }
        }

        private static string Quarters(ChallengeView now) => Math.Min(now.Quarters, now.QuartersNeeded) + " of " + now.QuartersNeeded + " good quarters in a row";

        /// <summary>The top of the goal page while it goes on.</summary>
        public static void AddProgress(Page page, ScreenKit kit, GoalView goal)
        {
            ChallengeView now = goal.Challenge!;
            var card = page.Add("goal", new CardItem { Kind = CardKind.Step, Title = now.Name, Detail = Where(now) + ".", Meter = (double)goal.Progress.ToDecimal() });
            var figures = new FiguresItem();
            if (now.Goal == ChallengeGoal.ClearDebt)
            {
                if (now.Left > Money.Zero)
                {
                    card.Actions.Add(kit.Go("Pay some of it", "Open your debts", "debts", ButtonStyle.Main));
                    figures.Add("Paid off so far", Words.Money(Money.Max(Money.Zero, now.Began - now.Left))).Add("Taken each month", Words.Money(now.Payment)).Add("Interest a year", Words.Percent(now.Rate));
                }
                if (now.Others > Money.Zero) figures.Add("Other debts", Words.Money(now.Others));
            }
            else if (now.Goal == ChallengeGoal.TurnAround)
            {
                if (now.Firm != 0) card.Actions.Add(kit.Go("Open " + now.FirmName, "Open " + now.FirmName, "firm:" + now.Firm, ButtonStyle.Main));
                figures.Add("Good quarters in a row", Math.Min(now.Quarters, now.QuartersNeeded) + " of " + now.QuartersNeeded).Add("Its loan", Words.Money(now.Left), kit.Term("business_loan"));
                if (now.Bills > Money.Zero) figures.Add("Unpaid bills", Words.Money(now.Bills), null, Tone.Warning);
            }
            else
            {
                card.Actions.Add(kit.Go("Look at property", "Open property", "property", ButtonStyle.Main));
                figures.Add("Property after debts", Words.Money(now.Property)).Add("You need", Words.Money(goal.Target));
            }
            if (figures.Figures.Count > 0) page.Add("challenge-figures", figures);
            page.Add("medal", new RowItem { Icon = "medal", Title = Next(goal, now), Detail = now.Days > now.SilverDays ? "Winning counts, however long it takes" : "The sooner you win, the better the medal" });
            page.Heading("The rules");
            AddRules(page, now.Rules);
        }

        private static string Next(GoalView goal, ChallengeView now) => now.Days <= now.GoldDays ? "Gold until " + goal.Started.AddDays(now.GoldDays).Words : now.Days <= now.SilverDays ? "Silver until " + goal.Started.AddDays(now.SilverDays).Words : "Bronze from now on";

        /// <summary>Why it was lost.</summary>
        public static string Why(ChallengeLoss loss) => loss == ChallengeLoss.Bankrupt ? "You went bankrupt." : loss == ChallengeLoss.Died ? "It had to be won in one lifetime." : loss == ChallengeLoss.BusinessGone ? "The business is no longer yours." : "";

        // ---- What is closed ---------------------------------------------------------------------------------

        /// <summary>Says at the top of a page that the challenge leaves it out, or that something here would lose it.</summary>
        public static async Task AddNoteAsync(Page page, ScreenKit kit, string screen, string about)
        {
            if (!(await NowAsync(kit) is ChallengeView now)) return;
            if (Areas.TryGetValue(screen, out PlayArea area) && now.Closed.Contains(area))
                page.Add("closed", new CardItem { Kind = CardKind.Step, Title = "Closed in this challenge", Detail = now.NotAllowed }).Actions.Add(kit.Go("The challenge", "Open your challenge", "goal"));
            else if (screen == "bankruptcy") AddLosing(page, "Going bankrupt ends the challenge. You could still play on.");
            else if (now.Firm != 0 && about == now.Firm.ToString(CultureInfo.InvariantCulture) && Array.IndexOf(LosesFirm, screen) >= 0) AddLosing(page, "The challenge is about this business. When it is no longer fully yours, the challenge is lost.");
        }

        private static void AddLosing(Page page, string text) => page.Add("loses", new CardItem { Kind = CardKind.Alert, Title = "This would lose the challenge", Detail = text });

        /// <summary>False for a lesson or a first step that only leads to something closed.</summary>
        public static async Task<bool> IsOpenAsync(ScreenKit kit, PlayArea area) => !(await NowAsync(kit) is ChallengeView now) || !now.Closed.Contains(area);

        /// <summary>The same for a page, with or without what it is about, and for one of the first steps.</summary>
        public static async Task<bool> IsOpenAsync(ScreenKit kit, string place) => !Areas.TryGetValue(place.Split(':')[0], out PlayArea area) || await IsOpenAsync(kit, area);

        public static Task<bool> IsOpenAsync(ScreenKit kit, GuideStep step)
        {
            bool shares = step.Check == "has_brokerage" || step.Check == "has_traded" || step.Check == "has_note" || step.Check == "holds_five" || step.Check == "has_review";
            return shares ? IsOpenAsync(kit, PlayArea.Shares) : IsOpenAsync(kit, step.Opens);
        }

        private static async Task<ChallengeView?> NowAsync(ScreenKit kit) => kit.Session.Game == null || !kit.Game.IsInChallenge ? null : (await kit.Game.GetGoalAsync()).Challenge;
    }
}
