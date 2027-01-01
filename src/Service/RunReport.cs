using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// How a run and its world are doing, in a few lines for the game report. The player's name and the names of runs,
    /// businesses and banks stay out.
    /// </summary>
    internal static class RunReport
    {
        private const int MostShown = 12;
        private static readonly Fix BigMove = Fix.Ratio(5, 100);

        public static string Make(GameWorld world, RunMarks marks, WeeklyGoals week, long playMilliseconds)
        {
            var text = new StringBuilder("\nTHE RUN\n");
            RunRules rules = world.Rules;
            Line(text, "seed", world.Seed.ToString(CultureInfo.InvariantCulture));
            Line(text, "began as", (rules.Start.Length == 0 ? "?" : rules.Start) + ", " + rules.Mode + ", " + rules.Difficulty);
            Line(text, "game days, minutes played", Whole(world.Today.DayNumber - world.Started.DayNumber) + ", " + Whole(playMilliseconds / 60_000));
            Line(text, "date", world.Today.Words);
            Line(text, "net worth", world.NetWorthOf(world.PlayerPerson).Said);
            Line(text, "in the bank", world.GetAccount(world.PlayerCash).Balance.Said);
            if (world.PlayerBroker is BrokerAccount broker)
                Line(text, "shares held, sold short, broker's loan", world.Broker.HeldValue(broker).Said + ", " + world.Broker.ShortValue(broker).Said + ", " + broker.Loan.Said);
            int firms = 0, lots = 0, banks = 0;
            if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player) firms++;
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (lot.Owner == world.Player) lots++;
            if (world.HasBanks) foreach (Bank bank in world.Banks.Banks) if (bank.Owner == world.Player) banks++;
            Line(text, "businesses, buildings and lots, banks", Whole(firms) + ", " + Whole(lots) + ", " + Whole(banks));
            if (world.Reserve.OwnerActed) Line(text, "owner's menu", "used");
            AddOwned(text, world);
            AddLife(text, world, marks, week);
            AddWorld(text, world);
            return text.ToString();
        }

        /// <summary>What the wealth is made of, and how each business, bank and kind of building does.</summary>
        private static void AddOwned(StringBuilder text, GameWorld world)
        {
            text.Append("\nWHAT THE PLAYER OWNS, minus debts\n");
            Money[] parts = RunWatch.PartsOf(world);
            for (int i = 0; i < parts.Length; i++) if (parts[i] != Money.Zero) Line(text, RunWatch.PartName(i), parts[i].Said);
            if (world.PlayerBroker is BrokerAccount broker) Line(text, "different things held, contracts, waiting orders", Whole(broker.Lots.Count) + ", " + Whole(broker.Contracts.Count) + ", " + Whole(broker.Orders.Count));
            int shown = 0;
            if (world.HasFirms)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner != world.Player || ++shown > MostShown) continue;
                    FirmReport? quarter = firm.Reports.Count == 0 ? null : firm.Reports[firm.Reports.Count - 1];
                    Line(text, "business " + firm.Kind.Id + (firm.IsAbroad ? " in " + world.Trade!.Settings.Countries[firm.Country].Name : "") + ", places, staff, cash, debt, last quarter's sales and profit", Whole(firm.Sites) + ", " + Whole(firm.Staff) + ", " + world.GetAccount(firm.Account).Balance.Said + ", " + firm.Debt.Said
                        + (quarter == null ? ", none yet" : ", " + quarter.Sales.Said + ", " + quarter.OwnProfit.Said));
                }
            }
            if (world.HasBanks)
            {
                foreach (Bank bank in world.Banks.Banks)
                {
                    if (bank.Owner != world.Player) continue;
                    BankReport? quarter = bank.Reports.Count == 0 ? null : bank.Reports[bank.Reports.Count - 1];
                    Line(text, "bank " + bank.Size.Id + ", deposits, own money against loans, lent to its owner, last quarter's profit", bank.Deposits.Said + ", " + Percent(world.Banks.RatioOf(bank)) + ", " + bank.OwnerLoans.Said + ", " + (quarter == null ? "none yet" : quarter.Profit.Said));
                }
            }
            if (world.HasEstate) AddLots(text, world);
            AddAbroad(text, world);
            if (world.HasThings && world.Things.Count > 0)
            {
                var things = new List<string>();
                foreach (Thing thing in world.Things) things.Add(thing.Kind + " " + world.ValueOf(thing).Said);
                Line(text, "boats, cars and other things", string.Join(", ", things));
            }
        }

        private static void AddLots(StringBuilder text, GameWorld world)
        {
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int let = 0, empty = 0, works = 0;
            Money rent = Money.Zero, costs = Money.Zero, owed = Money.Zero;
            foreach (Holding lot in world.Estate.Holdings)
            {
                if (lot.Owner != world.Player) continue;
                string kind = lot.Building < 0 ? "empty lot" : world.Estate.Map.Buildings[lot.Building].Id;
                kinds.TryGetValue(kind, out int before);
                kinds[kind] = before + 1;
                if (lot.Let > 0) let++;
                else if (lot.Letting) empty++;
                if (world.JobOn(lot.Lot) != null) works++;
                rent += lot.LastRent;
                costs += lot.LastCosts;
                owed += Sim.Life.LifeEngine.OwedOn(world.PlayerPerson, lot.Loan);
            }
            if (kinds.Count == 0) return;
            var list = new List<string>();
            foreach (KeyValuePair<string, int> kind in kinds) list.Add(Whole(kind.Value) + " " + kind.Key);
            Line(text, "buildings", string.Join(", ", list));
            Line(text, "let, looking for a tenant, being worked on, last month's rent and costs, owed on them", Whole(let) + ", " + Whole(empty) + ", " + Whole(works) + ", " + rent.Said + ", " + costs.Said + ", " + owed.Said);
        }

        /// <summary>What the player owns in each other country, and the loads on their way from and to them.</summary>
        private static void AddAbroad(StringBuilder text, GameWorld world)
        {
            if (world.HasEstate && world.Estate.Map.Nations.Count > 0)
            {
                foreach (Nation nation in world.Estate.Map.Nations)
                {
                    int lots = 0;
                    Money worth = Money.Zero, rent = Money.Zero, costs = Money.Zero;
                    foreach (Holding lot in world.Estate.Holdings)
                    {
                        if (lot.Owner != world.Player || world.Estate.Map.NationOf(world.Estate.CityOf(lot.Lot)) != nation) continue;
                        lots++;
                        worth += world.Estate.ValueOf(lot);
                        rent += lot.LastRent;
                        costs += lot.LastCosts;
                    }
                    if (lots > 0) Line(text, "in " + world.Estate.Map.States[nation.State].Name + ", buildings and lots, worth, last month's rent and costs", Whole(lots) + ", " + worth.Said + ", " + rent.Said + ", " + costs.Said);
                }
            }
            if (!(world.Trade is TradeEngine trade)) return;
            int coming = 0, going = 0, ordered = 0, late = 0;
            Money paid = Money.Zero;
            foreach (TradeLoad load in trade.Loads)
            {
                if (load.Owner != world.Player) continue;
                if (load.IsExport) going++;
                else if (load.Firm != 0) ordered++;
                else coming++;
                if (load.Late > 0) late++;
                paid += load.Cost;
            }
            if (coming + going + ordered > 0) Line(text, "loads from other countries, to them, for businesses, late, what they cost", Whole(coming) + ", " + Whole(going) + ", " + Whole(ordered) + ", " + Whole(late) + ", " + paid.Said);
        }

        /// <summary>Work, debts, family and goals. No names.</summary>
        private static void AddLife(StringBuilder text, GameWorld world, RunMarks marks, WeeklyGoals week)
        {
            text.Append("\nTHE PLAYER'S LIFE\n");
            Sim.Life.Person person = world.PlayerPerson;
            Line(text, "age, job, pay a year, studying", Whole(person.AgeOn(world.Today)) + ", " + (person.Job.Length == 0 ? "none" : person.Job) + ", " + person.YearlyPay.Said + ", " + (person.Course.Length == 0 ? "nothing" : person.Course));
            Line(text, "credit score, owed, unpaid bills, bankruptcies", Whole(world.Life.ScoreOf(person, world.Today).Value) + ", " + person.Credit.Owed().Said + ", " + Whole(person.Overdue.Count) + ", " + Whole(person.Credit.Bankruptcies.Count));
            if (world.HasFamilies)
            {
                Family family = world.FamilyOf(world.Player);
                Line(text, "partner, children, trusts, generations before", (family.Partner == null ? "none" : family.Partner.Tie.ToString()) + ", " + Whole(family.Children().Count) + ", " + Whole(family.Trusts.Count) + ", " + Whole(family.Ancestors.Count));
            }
            if (world.HasRivals)
            {
                foreach (Rival rival in world.Rivals)
                    Line(text, "rival " + rival.Name + ", worth, mood, won, lost, remarks", world.WorthOf(rival).Said + ", " + Whole(rival.Mood) + ", " + Whole(rival.Won) + ", " + Whole(rival.Lost) + ", " + Whole(rival.Remarks.Count));
            }
            if (world.HasChoices && world.Choices.Count > 0)
            {
                var told = new List<string>();
                foreach (Choice choice in world.Choices)
                    told.Add(choice.Story + (choice.IsOpen ? " open" : choice.Picked == Choice.Passed ? " not answered" : " " + Whole(choice.Picked + 1)) + (choice.IsWaiting ? ", goes on" : ""));
                Line(text, "story choices and the answer picked", string.Join("; ", told));
            }
            Line(text, "weekly goals reached, in a row, best", Whole(week.DoneEver) + ", " + Whole(week.Streak) + ", " + Whole(week.BestStreak));
            Line(text, "goal", GoalReader.Short(world).Length == 0 ? "none" : GoalReader.Short(world) + (world.Goal.IsDone ? ", over" : ""));
            var earned = new List<string>();
            foreach (EarnedAchievement item in marks.Earned) earned.Add(item.Id);
            Line(text, "achievements, " + Whole(earned.Count) + " of " + Whole(Honors.All.Count), earned.Count == 0 ? "none" : string.Join(", ", earned));
        }

        /// <summary>Whether the economy and the exchange still behave after many years.</summary>
        private static void AddWorld(StringBuilder text, GameWorld world)
        {
            text.Append("\nTHE WORLD\n");
            Line(text, "inflation, jobless, base rate, ten years", Percent(world.Macro.Inflation) + ", " + Percent(world.Macro.Unemployment) + ", " + Percent(world.Macro.BaseRate) + ", " + Percent(world.Macro.Yield10Year));
            Line(text, "price level, size of the economy", world.Macro.PriceLevel.ToDecimal().ToString("0.00", CultureInfo.InvariantCulture) + ", " + world.Macro.AnnualGdp.Said);
            if (!world.HasMarket) return;
            int listed = 0, gone = 0, up = 0, down = 0, big = 0, halted = 0;
            Fix most = Fix.Zero;
            foreach (Company company in world.Companies.Companies)
            {
                if (company.State > CompanyState.Failing)
                {
                    gone++;
                    continue;
                }
                listed++;
                Sim.Markets.Listing book = world.Exchange.Listings[company.Listing];
                if (book.IsHalted) halted++;
                if (book.PreviousClose <= 0) continue;
                Fix move = Fix.Ratio(book.Last - book.PreviousClose, book.PreviousClose), size = move < Fix.Zero ? -move : move;
                if (move > Fix.Zero) up++;
                else if (move < Fix.Zero) down++;
                if (size >= BigMove) big++;
                most = Fix.Max(most, size);
            }
            if (world.Exchange.Unpaid > 0) Line(text, "BROKEN: trades nobody paid for since the game was opened", Whole(world.Exchange.Unpaid));
            Line(text, "index (10,000,000 at the start)", Whole(world.Index.Value));
            Line(text, "shares listed, gone, halted", Whole(listed) + ", " + Whole(gone) + ", " + Whole(halted));
            Line(text, "at " + Whole(world.Hour) + ":00, up, down, moved 5% or more, furthest", Whole(up) + ", " + Whole(down) + ", " + Whole(big) + ", " + Percent(most));
        }

        private static void Line(StringBuilder text, string what, string value) => text.Append("  ").Append(what).Append(": ").Append(value).Append('\n');
        private static string Whole(long number) => number.ToString(CultureInfo.InvariantCulture);
        private static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }
}
