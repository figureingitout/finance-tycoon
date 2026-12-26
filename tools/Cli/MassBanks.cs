using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lets the banks run for many years with nobody at the controls and checks that banking stays believable and stable.</summary>
    internal static class MassBanks
    {
        private sealed class Track
        {
            public readonly List<double> Deposits = new(), Ratio = new(), Return = new(), Lent = new(), Bonds = new(), Losses = new(), Costs = new(), Margin = new(), Trust = new(), Score = new(), Extra = new();
        }

        private sealed class Game
        {
            public Track[] Sizes = Array.Empty<Track>();
            public int Closed, Sold, Rescued, Runs, Listed, Fewest = 999;
            public double Worry, Insurance;
            public readonly List<double> Share = new();
            public bool Conserved = true;
        }

        private static double Of(Fix value) => (double)value.Raw / Fix.Scale;
        private static double Of(Money value) => value.Cents / 100.0;

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            BanksSettings banks = pack.Settings.Banks!;
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)(first + i), years));
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s. Deposits in millions of the first year's money.");
            bool good = true;
            for (int i = 0; i < banks.Sizes.Count; i++)
            {
                Console.WriteLine();
                Console.WriteLine($"{banks.Sizes[i].Name,-24}{"lowest",10}{"5%",10}{"middle",10}{"95%",10}{"highest",10}");
                double[] Line(string name, Func<Track, List<double>> of, string format)
                {
                    double[] all = games.SelectMany(game => of(game.Sizes[i])).Order().ToArray();
                    if (all.Length == 0) return new double[5];
                    double At(double share) => all[(int)(share * (all.Length - 1))];
                    var line = new[] { all[0], At(0.05), At(0.5), At(0.95), all[^1] };
                    Console.WriteLine($"{name,-24}{string.Concat(line.Select(x => x.ToString(format).PadLeft(10)))}");
                    return line;
                }
                Line("Deposits", t => t.Deposits, "#,0");
                double[] ratio = Line("Capital ratio", t => t.Ratio, "0.0%"), back = Line("Return on capital", t => t.Return, "0.0%");
                Line("Loans of deposits", t => t.Lent, "0%");
                Line("Bonds of deposits", t => t.Bonds, "0%");
                Line("Interest margin", t => t.Margin, "0.0%");
                Line("Losses of loans", t => t.Losses, "0.00%");
                Line("Costs of income", t => t.Costs, "0%");
                Line("Trust", t => t.Trust, "0%");
                Line("Controls", t => t.Score, "0");
                Line("Extra for savers", t => t.Extra, "0.00%");
                good &= ratio[2] > 0.10 && ratio[2] < 0.20 && back[2] > 0.05 && back[2] < 0.16;
            }
            Console.WriteLine();
            double decades = seeds * years / 10.0;
            double failed = games.Sum(g => g.Closed + g.Sold) / decades, rescued = games.Sum(g => g.Rescued) / decades;
            double[] share = games.SelectMany(g => g.Share).Order().ToArray();
            Console.WriteLine($"Per ten years: {failed:0.00} failures ({games.Sum(g => g.Sold) / decades:0.00} taken over), {rescued:0.00} rescues, {games.Sum(g => g.Runs) / decades:0.00} runs, {games.Sum(g => g.Listed) / decades:0.00} repairs of listed banks");
            Console.WriteLine($"Most failures and rescues in one game: {games.Max(g => g.Closed + g.Sold + g.Rescued)} in game {first + Array.IndexOf(games, games.MaxBy(g => g.Closed + g.Sold + g.Rescued))}. Fewest banks at any time: {games.Min(g => g.Fewest)}. Highest worry: {games.Max(g => g.Worry):0%}");
            Console.WriteLine($"All banks hold {share[0]:0%} to {share[^1]:0%} of the deposits there are, in the middle {share[share.Length / 2]:0%}. Insurance fund at the end: {games.Min(g => g.Insurance):0.0} to {games.Max(g => g.Insurance):0.0} billion.");
            good &= games.All(g => g.Conserved) && failed < 4 && rescued < 0.5 && games.Min(g => g.Fewest) >= 14 && share[0] > 0.08 && share[^1] < 1;
            Console.WriteLine(games.All(g => g.Conserved) ? "Money is conserved in every game." : "PROBLEM: money appeared or was lost.");
            Console.WriteLine(good ? "Banking is stable." : "PROBLEM: some of these numbers are not believable.");
            return good ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings.OnlyBanks());
            BankEngine banks = world.Banks;
            var game = new Game { Sizes = banks.Settings.Sizes.Select(_ => new Track()).ToArray() };
            GameDate last = world.Today;
            int seen = 0;
            while (world.Today.Year < pack.Settings.Start.Year + years)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents())
                {
                    if (item.Kind != GameEventKind.BankNews) continue;
                    if (item.Message.StartsWith("People line up", StringComparison.Ordinal)) game.Runs++;
                }
                if (world.Today == last) continue;
                last = world.Today;
                game.Worry = Math.Max(game.Worry, Of(banks.Worry));
                game.Fewest = Math.Min(game.Fewest, banks.Banks.Count);
                if (last.Day != 2 || last.Month % 3 != 1) continue;
                if (world.LedgerSum() != Money.Zero) game.Conserved = false;
                for (; seen < banks.Failures.Count && banks.Failures.Count < 60; seen++)
                {
                    BankEnd end = banks.Failures[seen].End;
                    if (end == BankEnd.Closed) game.Closed++;
                    else if (end == BankEnd.Sold) game.Sold++;
                    else game.Rescued++;
                }
                if (last.Month != 1) continue;
                double level = Of(world.Macro.PriceLevel), all = 0;
                foreach (Bank bank in banks.Banks)
                {
                    all += Of(bank.Deposits);
                    if (bank.Reports.Count < 4) continue;
                    Track t = game.Sizes[banks.Settings.PlaceOf(bank.Size)];
                    double deposits = Math.Max(1, Of(bank.Deposits)), capital = Of(banks.CapitalOf(bank));
                    t.Deposits.Add(deposits / level / 1e6);
                    t.Ratio.Add(Of(banks.RatioOf(bank)));
                    t.Return.Add(Of(bank.LastYear(r => r.Profit)) / capital);
                    t.Lent.Add(Of(bank.Lent) / deposits);
                    t.Bonds.Add(Of(bank.Bonds) / deposits);
                    t.Margin.Add(Of(bank.LastYear(r => r.Interest + r.BondIncome - r.PaidToSavers - r.OtherInterest)) / Of(banks.AssetsOf(bank)));
                    t.Losses.Add(Of(bank.LastYear(r => r.Losses)) / Math.Max(1, Of(bank.Lent)));
                    t.Costs.Add(Of(bank.LastYear(r => r.Costs)) / Of(bank.LastYear(r => r.Interest + r.BondIncome + r.Fees - r.PaidToSavers - r.OtherInterest)));
                    t.Trust.Add(Of(bank.Trust));
                    t.Score.Add(Of(bank.ControlScore));
                    t.Extra.Add(Of(bank.Plan.DepositExtra));
                }
                game.Share.Add(all / Of(world.Macro.AnnualGdp * banks.Settings.Market));
            }
            game.Insurance = Of(banks.InsuranceFund) / 1e9;
            game.Listed = banks.Banks.Where(bank => bank.IsListed).Sum(bank => bank.Notes.Count(note => note.Text.StartsWith("The company behind", StringComparison.Ordinal)));
            return game;
        }
    }
}
