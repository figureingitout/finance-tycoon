using System.Globalization;
using System.Text;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// How a run and its world are doing, in a few lines for the game report. The player's name and the names of runs,
    /// businesses and banks stay out.
    /// </summary>
    internal static class RunReport
    {
        private static readonly Fix BigMove = Fix.Ratio(5, 100);

        public static string Make(GameWorld world, long playMilliseconds)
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
            AddWorld(text, world);
            return text.ToString();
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
