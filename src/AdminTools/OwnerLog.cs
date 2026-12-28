using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.AdminTools
{
    /// <summary>One line of the owner's log, in words.</summary>
    public sealed class OwnerEntry
    {
        public GameDate Date;
        public int Hour;
        public string By = "";
        public string Text = "";
        public string Reason = "";
        public bool Done;
        public ulong Seal;
    }

    /// <summary>Reads the owner's actions out of the world's own log. That log only grows, and every line seals the one before it.</summary>
    public static class OwnerLog
    {
        /// <summary>Newest first.</summary>
        public static List<OwnerEntry> Read(GameWorld world)
        {
            var found = new List<OwnerEntry>();
            for (int i = world.Log.Count - 1; i >= 0; i--)
            {
                if (world.Log[i].Command is OwnerAction) found.Add(Entry(world, world.Log[i]));
            }
            return found;
        }

        private static OwnerEntry Entry(GameWorld world, LoggedCommand line)
        {
            var action = (OwnerAction)line.Command;
            long hoursAgo = world.CurrentTick - line.Tick, sinceMidnight = world.Hour - hoursAgo;
            long daysAgo = sinceMidnight >= 0 ? 0 : (-sinceMidnight + GameClock.TicksPerDay - 1) / GameClock.TicksPerDay;
            return new OwnerEntry
            {
                Date = world.Today.AddDays((int)-daysAgo), Hour = (int)(sinceMidnight + daysAgo * GameClock.TicksPerDay), By = world.Actors.NameOf(line.Actor), Text = Describe(world, action.Action), Reason = ReasonName(action.Reason),
                Done = line.Code == CommandCode.Accepted, Seal = line.Chain,
            };
        }

        /// <summary>The whole log as text, oldest first, to keep or send.</summary>
        public static string Export(GameWorld world)
        {
            var text = new StringBuilder("Owner's log, " + world.Today.Words + "\n\n");
            List<OwnerEntry> all = Read(world);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                OwnerEntry e = all[i];
                text.Append(e.Date.Words + ", " + e.Hour.ToString("00", CultureInfo.InvariantCulture) + ":00, " + e.By + ": " + e.Text + " Reason: " + e.Reason + ". " + (e.Done ? "Done." : "Refused by the rules.") + " Seal " + e.Seal.ToString("x16", CultureInfo.InvariantCulture) + "\n");
            }
            return text.ToString();
        }

        /// <summary>What is in this world's log after the last line it shares with another copy of the same run.</summary>
        internal static (long Count, string Owner, string Seal) Since(GameWorld world, GameWorld earlier)
        {
            int same = 0;
            while (same < world.Log.Count && same < earlier.Log.Count && world.Log[same].Chain == earlier.Log[same].Chain) same++;
            var owner = new List<string>();
            for (int i = same; i < world.Log.Count; i++)
            {
                if (world.Log[i].Command is OwnerAction action && world.Log[i].Code == CommandCode.Accepted) owner.Add(Entry(world, world.Log[i]).Date.Words + ": " + Describe(world, action.Action));
            }
            return (world.Log.Count - same, string.Join(" ", owner), world.Log.Count == same ? "" : world.Log[world.Log.Count - 1].Chain.ToString("x16", CultureInfo.InvariantCulture));
        }

        public static string ReasonName(OwnerReason reason)
        {
            switch (reason)
            {
                case OwnerReason.Stability: return "Steady the economy";
                case OwnerReason.Protection: return "Protect people";
                case OwnerReason.RulesBroken: return "Rules were broken";
                case OwnerReason.Exploit: return "Fault in the game used";
                case OwnerReason.Correction: return "Put a mistake right";
                default: return "Trying something out";
            }
        }

        internal static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        internal static string RoleName(Role role) => role == Role.Player ? "a player" : role == Role.Moderator ? "a moderator" : "an admin";

        private static string EventPlace(GameWorld world, StartEvent c)
        {
            if (c.Place.Length == 0) return "";
            if (int.TryParse(c.Place, NumberStyles.None, CultureInfo.InvariantCulture, out int sector)) return " for " + CompanyEngine.WordsFor((Sector)sector) + " companies";
            return " in " + (world.Settings.Map?.Cities.Find(city => city.Id == c.Place)?.Name ?? c.Place);
        }

        private static string Person(GameWorld world, ActorId id) => world.Actors.Exists(id) ? world.Actors.NameOf(id) : "person " + id.Value;

        private static string Company(GameWorld world, string id) => (world.Companies.Find(id) ?? world.Companies.FindGone(id))?.Settings.Name ?? id;

        private static string Borrower(GameWorld world, BorrowerKind kind, long number)
        {
            if (kind == BorrowerKind.Person) return Person(world, new ActorId(number));
            if (kind == BorrowerKind.Firm) return world.Firms.Find((int)number)?.Name ?? "business " + number;
            if (kind == BorrowerKind.Bank) return BankName(world, (int)number);
            return world.Companies.At((int)number)?.Settings.Name ?? "company " + number;
        }

        private static string BankName(GameWorld world, int number) => (world.HasBanks ? world.Banks.Find(number)?.Name : null) ?? "bank " + number;

        /// <summary>What an action does, as an order.</summary>
        public static string Describe(GameWorld world, Command? action)
        {
            switch (action)
            {
                case SetBaseRate c: return "Set the base rate to " + Percent(c.Rate) + ".";
                case SetRatePolicy c: return c.Automatic ? "Let the game set the base rate again." : "Set the base rate only by hand.";
                case TriggerMacroShock c:
                    string size = Percent(c.Size < Fix.Zero ? -c.Size : c.Size);
                    return c.Shock == MacroShockKind.Demand ? "Make spending " + (c.Size < Fix.Zero ? "fall" : "rise") + " by " + size + "." : "Make costs " + (c.Size < Fix.Zero ? "fall" : "rise") + " by " + size + ".";
                case SetTaxRate c: return "Set the " + GameWorld.TaxName(c.Tax, c.Bracket).TrimEnd(',') + " to " + Percent(c.Rate) + ".";
                case SetBondGoal c: return c.Automatic ? "Let the game decide about buying bonds again." : c.Goal > Fix.Zero ? "Buy bonds with new money, up to " + Percent(c.Goal) + " of a year's output." : "Stop buying bonds.";
                case LendByHand c: return "Lend " + Borrower(world, c.To, c.Borrower) + " " + c.Amount + " from the Central Bank at " + Percent(c.Rate) + ".";
                case CallLoan c: return "Call back " + (world.Reserve.Loans.Find(loan => loan.Number == c.Loan) is ReserveLoan open ? "the loan of " + open.Name : "loan " + c.Loan) + ".";
                case SetCreditStop c: return c.Stopped ? "Stop the Central Bank from lending to " + Borrower(world, c.To, c.Borrower) + "." : "Let the Central Bank lend to " + Borrower(world, c.To, c.Borrower) + " again.";
                case DecideCompany c:
                    string name = Company(world, c.Company);
                    return c.Step == CompanyStep.Rescue ? "Rescue " + name + " with a loan and new shares." : c.Step == CompanyStep.Reorganize ? "Send " + name + " to bankruptcy court." : c.Step == CompanyStep.Close ? "Close " + name + " and sell everything it has." : "Take " + name + " off the exchange. Shareholders get the last price.";
                case RenameCompany c: return "Rename " + c.Company + " to " + c.Name + " (" + c.Ticker + ").";
                case SetLaunchApproval c: return c.Needed ? "Let no company join the stock market without a yes." : "Let companies join the stock market by themselves.";
                case DecideLaunch c: return (c.Approved ? "Allow" : "Refuse") + " the launch of " + (world.HasMarket && FindLaunch(world, c.Launch) is Launch launch ? launch.Settings.Name : "company " + c.Launch) + ".";
                case SetAccountState c: return c.State == AccountState.Open ? "Open the account of " + Person(world, c.Person) + " again." : c.State == AccountState.Frozen ? "Freeze the account of " + Person(world, c.Person) + ", so no money can be moved." : "Suspend " + Person(world, c.Person) + ", who can then do nothing.";
                case CorrectScore c: return "Correct the credit score of " + Person(world, c.Person) + " by " + (c.Points < 0 ? "-" : "+") + Math.Abs(c.Points) + " points.";
                case GiveMoney c: return "Give " + c.Amount + " to " + Person(world, c.Person) + ".";
                case AgeFamily c: return "Let " + c.Years + (c.Years == 1 ? " year" : " years") + " pass for " + Person(world, c.Person) + " and their family.";
                case TakeBack c: return "Take " + c.Amount + " from the bank account of " + Person(world, c.Person) + ".";
                case StartEvent c: return "Start an event: " + (world.EventKind(c.Event)?.Title.ToLowerInvariant() ?? c.Event) + EventPlace(world, c) + (c.AtOnce ? ", at once." : ", with warning signs.");
                case StopMakers c:
                    int good = world.Goods.Settings.Find(c.Good);
                    string where = world.Goods.Settings.Regions.Find(region => region.Id == c.Region)?.Name ?? c.Region, what = good < 0 ? c.Good : world.Goods.Settings.Goods[good].Name;
                    return c.Share > Fix.Zero ? "Stop " + Percent(c.Share) + " of the makers of " + what.ToLowerInvariant() + " in " + where + " for " + c.Days + " days." : "Let the makers of " + what.ToLowerInvariant() + " in " + where + " work again.";
                case SetBankRules c:
                    return "Make banks keep capital of at least " + Percent(c.Lowest) + " plus a buffer of " + Percent(c.Buffer) + ", and " + Percent(c.Reserves) + " of savings in cash. Insure savings up to " + c.InsuredLimit + "." + (c.Automatic ? " The game may move the buffer." : "");
                case DecideBank c:
                    string bank = BankName(world, c.Bank);
                    switch (c.Step)
                    {
                        case BankStep.Examine: return "Examine " + bank + " today.";
                        case BankStep.StopLending: return c.Days == 0 ? "Let " + bank + " lend more again." : "Stop " + bank + " from lending more for " + c.Days + " days.";
                        case BankStep.TakeOver: return "Take over the management of " + bank + ".";
                        case BankStep.GiveBack: return "Give " + bank + " back to its managers.";
                        case BankStep.Rescue: return "Rescue " + bank + " with new money. Its owners lose most of it.";
                        default: return "Take away the charter of " + bank + ". Another bank takes it over, or it is sold off.";
                    }
                case DecideBankApplication c: return (c.Approved ? "Say yes to" : "Refuse") + " the application for " + (world.HasBanks ? world.Banks.Applications.Find(item => item.Number == c.Application)?.Name : null ?? "a bank") + ".";
                case GrantRole c: return "Make " + Person(world, c.Person) + " " + RoleName(c.Role) + ".";
                case NoteRollback c: return "Went to another copy of the world. It had reached " + c.From.Words + ". Actions undone: " + c.Actions + "." + (c.Undone.Length == 0 ? "" : " Undone by this: " + c.Undone);
                default: return "Unknown action.";
            }
        }

        private static Launch? FindLaunch(GameWorld world, int number)
        {
            foreach (Launch launch in world.Launches) if (launch.Number == number) return launch;
            return null;
        }
    }
}
