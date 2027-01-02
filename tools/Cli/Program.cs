using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Charts;
using Tycoon.Cli;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

const string Help = """
    tycoon validate <pack folder>
        Check an era pack and list every problem.
    tycoon run <pack folder> [--seeds 200] [--years 30] [--seed 1]
        Play many games with nobody at the controls and check the economy stays believable.
    tycoon economy <pack folder> [--seeds 200] [--years 30]
        The same without goods and businesses, which is 20 times faster.
    tycoon goods <pack folder> [--seeds 40] [--years 50]
        Trade all goods for many years and check that prices stay believable and nothing is lost.
    tycoon traders <pack folder> [--seeds 40] [--years 8]
        Buy, keep, send and sell goods in different ways and check that none is a money machine.
    tycoon firms <pack folder> [--seeds 100] [--years 10]
        Buy and run private businesses in several ways and check that accounts balance and skill pays.
    tycoon groups <pack folder> [--seeds 12] [--years 3]
        Own businesses that own shares and other businesses, and check that no trick makes money.
    tycoon lives <pack folder> [--seeds 200] [--years 10]
        Play many lives in four styles, from idle to skilled, and check that nobody gets stuck.
    tycoon market <pack folder> [--seeds 8] [--years 5] [--from-trick 24] [--to-trick 28]
        Run the stock market with a dozen kinds of player and check that prices are believable and no trick beats it.
    tycoon active <pack folder> [--seeds 8] [--days 40]
        Watch prices minute by minute and measure how far they move and how much trades in half an hour.
    tycoon orders <pack folder> [--seeds 1] [--part 1]
        Send orders of every size into every kind of market, by day, at night and on a weekend, and measure how far they move prices.
        Part 2 tries to push prices up and down and gain from it.
    tycoon setups <pack folder> [--seeds 8] [--years 5]
        Trade on what the chart tools show and check that it is worth something, but never a sure thing.
    tycoon companies <pack folder> [--seeds 40] [--years 10] [--seed 1]
        Follow every listed company with nobody at the controls and check who fails, who is bought and who joins.
    tycoon launches <pack folder> [--seeds 20] [--years 5]
        Follow every share launch with a few simple bidders and check that none of them is a money machine.
    tycoon bosses <pack folder> [--seeds 80] [--years 4]
        Take over listed companies, run them in different ways, and check that only skill pays.
    tycoon founders <pack folder> [--seeds 8] [--years 6]
        Buy a private business, make it large enough, take it public, and check that idle money is no way to profit.
    tycoon check-launches <pack folder> <file.json or file.csv>
        Check a list of new companies. Every problem names the file, the line and the fix.
    tycoon preview-launches <pack folder> <file.json or file.csv> [--seed 1]
        Show what each company would look like, then list them all in a throwaway game.
    tycoon futures <pack folder> [--seeds 8] [--years 6]
        Trade futures and currencies in many ways and check that none is a money machine.
    tycoon etfs <pack folder> [--seeds 8] [--part 1] [--from-trick 1] [--to-trick 9]
        Try to gain without risk from being both the maker of an ETF and a trader. With --part 2, see how ETFs find buyers over --years.
    tycoon coins <pack folder> [--seeds 200] [--years 10]
        Measure how far coins swing, what a buyer earns and what becomes of small coins.
    tycoon option-tricks <pack folder> [--seeds 4] [--years 3] [--part 1]
        Let computer players repeat one trick with options, to see that none is a sure win. Part 2 is only those on paper, part 3 only the rich who push prices.
    tycoon coin-tricks <pack folder> [--seeds 4] [--years 3]
        Trade coins in many ways and check that none is a money machine.
    tycoon funds <pack folder> [--seeds 12] [--years 20]
        Measure what each fund earns a year when it is kept, with payouts put back in.
    tycoon forecasts <pack folder> <file> [--seeds 200] [--years 10]
        Work out what public facts say about goods and interest rates to come. Futures are priced with the result.
        Reads the games from the folder <file>.games if it is there.
    tycoon forecast-games <pack folder> <output folder> [--seeds 200] [--years 10] [--part 1] [--parts 1]
        Play some of the games for the forecasts, so that several computers can share the work.
    tycoon pulls <pack folder> <file> [--seeds 60]
        Work out what events do to interest rates, bonds, gold, currencies and goods. Their prices hold the result.
    tycoon giants <pack folder> [--seeds 6] [--seed 1]
        Build each giant project to the end, answer trouble in different ways, and check what it costs and brings over 40 years.
    tycoon sample-save <pack folder> <file>
        Write the fixed sample save that every later version must still open.
    tycoon record <pack folder> <file> [--seed 1] [--years 10]
        Play one game with scripted actions and save its replay.
    tycoon replay <pack folder> <file>
        Play a replay again and check it gives the same result.
    tycoon cities <pack folder> [--seeds 200] [--years 10]
        Play the property market and check prices, rents and empty space.
    tycoon abroad <pack folder> [--seeds 200] [--years 10]
    tycoon shipping <pack folder> [--seeds 8] [--years 6]
    tycoon firms-abroad <pack folder> [--seeds 17] [--years 5]
        Play the property markets of all countries and compare what buildings bring in dollars with those at home.
    tycoon lots <pack folder> [--seeds 200]
        Count the lots, buildings and values of a map.
    tycoon landlords <pack folder> [--seeds 200] [--years 10]
        Check that owning, letting and borrowing on buildings pays about what it should.
    tycoon builders <pack folder> [--seeds 200] [--years 10]
        Check that building businesses win jobs, finish them and stay alive.
    tycoon worlds <pack folder> [--seeds 200] [--years 10] [--seed 1]
        Play whole games, stock market included, and check that each reaches its last day.
    tycoon banks <pack folder> [--seeds 200] [--years 50] [--seed 1]
        Follow every bank with nobody at the controls and check that few fail and money is never lost.
    tycoon bankers <pack folder> [--seeds 200] [--years 10] [--seed 1]
        Check that owning a bank pays for care, and that lending to yourself is no free money.
    tycoon styles <pack folder> [--seeds 200] [--years 10] [--seed 1]
        Choose careful, balanced or aggressive for a bank, leave it alone, and check that each choice is what it says.
    tycoon rich <pack folder> [--seeds 200] [--years 10] [--seed 1]
        Follow the richest people in the world and check that fortunes stay believable.
    tycoon goals <pack folder> [--seeds 200] [--years 10] [--seed 1]
        Play whole runs with simple players and check how long the goals take.
    tycoon challenges <pack folder> [--seeds 200] [--years 10] [--part 1]
        Play one of the challenges, counted from 1, with players who try and players who do not, and check that it can be won and lost.
    tycoon families <pack folder> [--seeds 24] [--years 160]
        Follow families over several lifetimes and check marriages, children, deaths and what is passed on.
    tycoon choices <pack folder> [--seeds 200] [--years 10]
        What each choice pays on average, and how often choices come up in games of different sizes.
    tycoon rivals <pack folder> [--seeds 200] [--years 10]
        How often rivals speak and give up, for a poor player and for two who get rich.
    tycoon speed <pack folder> [--seed 1] [--years 10]
        Time what a player waits for: a skipped quarter, saving, opening and the maps. Run it from the repository folder.
    tycoon render <pack folder> <output folder> [--seed 1] [--years 10]
        Draw the charts as SVG files.
    tycoon screens <pack folder> <output folder> [--seed 1] [--years 4] [--only-estate 1] [--only-bank 1] [--only-banks 1] [--only-contracts 1] [--only-goals 1] [--only-family 1] [--only-groups 1] [--only-grand 1] [--only-events 1] [--only-lessons 1] [--only-alerts 1] [--only-states 1] [--only-stocks 1] [--only-moments 1] [--only-desk 1] [--only-first 1] [--only-sky 1] [--only-years 1] [--only-rivals 1] [--only-choices 1] [--only-things 1] [--only-investors 1] [--only-beach 1] [--only-ranches 1] [--only-casino 1] [--only-etfs 1] [--only-giants 1] [--only-giving 1] [--only-challenges 1] [--only-abroad 1] [--only-trade 1] [--only-firms-abroad 1] [--only-coins 1] [--only-options 1] [--large 1]
        Play a sensible life, then write every screen as a web page. Run it from the repository folder.
    tycoon turning <pack folder> <output file> [--seed 1] [--part 1]
        Write how a neighborhood, counted from 1, turns from side to side, for tools/shoot-turning.js. Run it from the repository folder.
    """;

try
{
    return await RunAsync(args);
}
catch (Exception error) when (error is PackException or InvalidDataException or IOException or ArgumentException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0 || args[0] is "help" or "--help")
    {
        Console.WriteLine(Help);
        return args.Length == 0 ? 2 : 0;
    }

    var places = new List<string>();
    var options = new Dictionary<string, int> { ["--seeds"] = args[0] == "orders" ? 1 : args[0] is "etfs" or "market" or "active" or "futures" or "setups" ? 8 : args[0] == "giants" ? 6 : args[0] is "coin-tricks" or "option-tricks" ? 4 : 200, ["--years"] = args[0] switch { "run" or "economy" => 30, "market" or "setups" => 5, "futures" => 6, "coin-tricks" or "option-tricks" => 3, "screens" => 4, _ => 10 }, ["--seed"] = 1, ["--days"] = 40, ["--only-estate"] = 0, ["--only-bank"] = 0, ["--only-banks"] = 0, ["--only-contracts"] = 0, ["--only-goals"] = 0, ["--only-family"] = 0, ["--only-groups"] = 0, ["--only-grand"] = 0, ["--only-events"] = 0, ["--only-lessons"] = 0, ["--only-alerts"] = 0, ["--only-states"] = 0, ["--only-stocks"] = 0, ["--only-coins"] = 0, ["--only-options"] = 0, ["--only-moments"] = 0, ["--only-desk"] = 0, ["--only-first"] = 0, ["--only-sky"] = 0, ["--only-years"] = 0, ["--only-rivals"] = 0, ["--only-choices"] = 0, ["--only-things"] = 0, ["--only-investors"] = 0, ["--only-beach"] = 0, ["--only-ranches"] = 0, ["--only-casino"] = 0, ["--only-etfs"] = 0, ["--only-giants"] = 0, ["--only-giving"] = 0, ["--only-challenges"] = 0, ["--only-abroad"] = 0, ["--only-trade"] = 0, ["--only-firms-abroad"] = 0, ["--large"] = 0, ["--only-pages"] = 0, ["--part"] = 1, ["--parts"] = 1, ["--from-trick"] = 0, ["--to-trick"] = 99 };
    for (int i = 1; i < args.Length; i++)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal))
        {
            places.Add(args[i]);
            continue;
        }
        if (!options.ContainsKey(args[i])) throw new ArgumentException("Unknown option " + args[i] + ".\n\n" + Help);
        if (i + 1 >= args.Length || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1 || value > 1_000_000)
            throw new ArgumentException(args[i] + " needs a whole number from 1 to 1000000.");
        options[args[i++]] = value;
    }
    int wanted = args[0] is "validate" or "people" or "groups" or "firms" or "run" or "economy" or "lives" or "market" or "active" or "orders" or "funds" or "setups" or "goods" or "giants" or "challenges" or "cities" or "abroad" or "shipping" or "firms-abroad" or "landlords" or "builders" or "lots" or "traders" or "companies" or "launches" or "bosses" or "founders" or "worlds" or "speed" or "banks" or "bankers" or "styles" or "futures" or "rich" or "goals" or "families" or "coins" or "options" or "coin-tricks" or "option-tricks" or "rivals" or "choices" or "etfs" ? 1 : 2;
    if (args[0] is not ("validate" or "etfs" or "people" or "groups" or "firms" or "run" or "economy" or "lives" or "market" or "active" or "orders" or "funds" or "setups" or "goods" or "giants" or "challenges" or "cities" or "abroad" or "shipping" or "firms-abroad" or "landlords" or "builders" or "lots" or "traders" or "companies" or "launches" or "bosses" or "founders" or "worlds" or "speed" or "banks" or "bankers" or "styles" or "check-launches" or "preview-launches" or "futures" or "rich" or "goals" or "families" or "coins" or "options" or "coin-tricks" or "option-tricks" or "rivals" or "choices" or "forecasts" or "forecast-games" or "pulls" or "sample-save" or "record" or "replay" or "render" or "screens" or "turning") || places.Count != wanted)
        throw new ArgumentException(Help);

    var files = new FolderPackFiles(places[0]);
    if (args[0] == "validate")
    {
        // A folder of help text is checked the same way.
        bool guide = File.Exists(Path.Combine(places[0], "glossary.json"));
        IReadOnlyList<PackProblem> problems = guide ? GuideBook.Validate(files) : EraPack.Validate(files);
        foreach (PackProblem problem in problems) Console.WriteLine(problem);
        Console.WriteLine(problems.Count == 0 ? guide ? "The guide is good." : "The pack is good." : problems.Count + " problem(s) found.");
        return problems.Count == 0 ? 0 : 1;
    }

    EraPack pack = EraPack.Load(files);
    int years = Math.Min(options["--years"], 200);
    switch (args[0])
    {
        case "run":
            return MassRun.Run(pack, options["--seeds"], years, true, options["--seed"]);
        case "economy":
            return MassRun.Run(pack, options["--seeds"], years, false, options["--seed"]);
        case "goods":
            return MassGoods.Run(pack, options["--seeds"], years);
        case "landlords":
            return MassLandlords.Run(pack, options["--seeds"], years);
        case "builders":
            return MassBuilders.Run(pack, options["--seeds"], years);
        case "lots":
            return LotStats.Run(pack, (ulong)options["--seeds"]);
        case "cities":
            return MassCities.Run(pack, options["--seeds"], years);
        case "abroad":
            return MassAbroad.Check(pack, options["--seeds"], years);
        case "firms-abroad":
            return MassFirmsAbroad.Run(pack, options["--seeds"], years);
        case "shipping":
            return MassShipping.Run(pack, options["--seeds"], years);
        case "traders":
            return MassTraders.Run(pack, options["--seeds"], years);
        case "groups":
            return MassGroups.Run(pack, options["--seeds"], years);
        case "firms":
            return MassFirms.Run(pack, options["--seeds"], years);
        case "families":
            return MassFamilies.Run(pack, options["--seeds"], years);
        case "lives":
            return MassLives.Run(pack, options["--seeds"], years);
        case "market":
            return MassMarket.Run(pack, options["--seeds"], years, options["--from-trick"], options["--to-trick"]);
        case "coins":
            return MassCoins.Run(pack, options["--seeds"], years);
        case "options":
            return options["--part"] == 4 ? MassOptions.LastDay(pack, options["--seeds"], years) : options["--part"] == 3 ? MassOptions.Crazes(pack, options["--seeds"], years) : MassOptions.Moves(pack, options["--seeds"], years, options["--part"] == 2);
        case "coin-tricks":
            return MassCoinTraders.Run(pack, options["--seeds"], years);
        case "option-tricks":
            return MassOptionTraders.Run(pack, options["--seeds"], years, options["--part"]);
        case "funds":
            return FundCheck.Run(pack, options["--seeds"], years);
        case "etfs":
            return options["--part"] == 2 ? EtfCheck.Grow(pack, options["--seeds"], years) : EtfCheck.Run(pack, options["--seeds"], options["--from-trick"], options["--to-trick"]);
        case "people":
            return PeopleTrial.Run(pack, (ulong)options["--seed"], options["--days"]);
        case "active":
            return ActiveCheck.Run(pack, options["--seeds"], options["--days"], options["--part"]);
        case "orders":
            return OrderCheck.Run(pack, options["--seeds"], options["--part"], options["--from-trick"], options["--to-trick"]);
        case "setups":
            return SetupCheck.Run(pack, options["--seeds"], years);
        case "futures":
            return options["--only-events"] == 1 ? EventBets.Run(pack, options["--seeds"]).Exists(check => !check.Passed) ? 1 : 0 : MassFutures.Run(pack, options["--seeds"], years);
        case "companies":
            return MassCompanies.Run(pack, options["--seeds"], years, options["--seed"]);
        case "launches":
            return MassLaunches.Run(pack, options["--seeds"], years);
        case "founders":
            return MassFounders.Run(pack, options["--seeds"], years);
        case "worlds":
            return MassWorlds.Run(pack, options["--seeds"], years, options["--seed"]);
        case "banks":
            return MassBanks.Run(pack, options["--seeds"], years, options["--seed"]);
        case "bankers":
            return MassBankers.Run(pack, options["--seeds"], years, options["--seed"]);
        case "styles":
            return MassStyles.Run(pack, options["--seeds"], years, options["--seed"]);
        case "rich":
            return MassRich.Run(pack, options["--seeds"], years, options["--seed"]);
        case "goals":
            return MassGoals.Run(pack, options["--seeds"], years, options["--seed"]);
        case "challenges":
            return ChallengeCheck.Run(pack, options["--seeds"], years, pack.Settings.Challenges!.All[Math.Min(options["--part"], pack.Settings.Challenges.All.Count) - 1]);
        case "choices":
            return MassChoices.Run(pack, options["--seeds"], years);
        case "rivals":
            return MassRivals.Run(pack, options["--seeds"], years, options["--only-goals"] == 1);
        case "speed":
            await SpeedCheck.PagesAsync(pack, GuideBook.Load(new FolderPackFiles("content/guide")), Directory.GetFiles("tests/Tycoon.Tests/golden/saves", "format-*.tycoonsave").OrderBy(file => file.Length).ThenBy(file => file, StringComparer.Ordinal).Last());
            if (options["--only-pages"] == 1) return 0;
            return await SpeedCheck.RunAsync(pack, GuideBook.Load(new FolderPackFiles("content/guide")), (ulong)options["--seed"], years);
        case "bosses":
            return MassBosses.Run(pack, options["--seeds"], years, options["--part"], options["--parts"]);
        case "check-launches":
            return LaunchFiles.Check(pack, places[1]) == null ? 1 : 0;
        case "preview-launches":
            return LaunchFiles.Preview(pack, places[1], (ulong)options["--seed"]);
        case "forecasts":
            return MakeForecasts.Run(pack, places[1], options["--seeds"], years);
        case "forecast-games":
            return MakeForecasts.PlayPart(pack, places[1], options["--seeds"], years, options["--part"], options["--parts"]);
        case "pulls":
            return MakePulls.Run(pack, places[1], options["--seeds"]);
        case "giants":
            return MassGiants.Run(pack, options["--seeds"], options["--seed"]);
        case "sample-save":
            File.WriteAllBytes(places[1], SampleSave.Make(pack, (ulong)options["--seed"], (ulong)options["--seeds"]));
            return 0;
        case "record":
        {
            GameWorld world = ScriptedRun.Play((ulong)options["--seed"], pack.Settings, years);
            var replay = Replay.Record(world);
            File.WriteAllText(places[1], replay.ToJson() + "\n");
            Console.WriteLine($"Saved {replay.Commands.Count} commands over {years} years. Final hash {replay.FinalHash:x16}.");
            return 0;
        }
        case "replay":
        {
            ReplayOutcome outcome = Replay.FromJson(File.ReadAllText(places[1])).Run(pack.Settings);
            Console.WriteLine(outcome.Message);
            return outcome.Matched ? 0 : 1;
        }
        case "turning":
            return await TurnPictures.WriteAsync(pack, GuideBook.Load(new FolderPackFiles("content/guide")), places[1], (ulong)options["--seed"], options["--part"], options["--parts"] == 2);
        case "screens":
            await ScreenPictures.WriteAsync(pack, GuideBook.Load(new FolderPackFiles("content/guide")), ".", places[1], (ulong)options["--seed"], years, options["--only-estate"] == 1, options["--only-bank"] == 1, options["--only-banks"] == 1, options["--only-contracts"] == 1, options["--only-goals"] == 1, options["--only-family"] == 1, options["--only-groups"] == 1, options["--only-grand"] == 1, options["--only-events"] == 1, options["--only-lessons"] == 1, options["--only-alerts"] == 1, options["--only-states"] == 1, options["--only-stocks"] == 1, options["--only-moments"] == 1, options["--only-desk"] == 1, options["--only-first"] == 1, options["--only-sky"] == 1, options["--only-years"] == 1, options["--only-rivals"] == 1, options["--only-choices"] == 1, options["--only-things"] == 1, options["--only-investors"] == 1, options["--only-beach"] == 1, options["--only-casino"] == 1, options["--only-etfs"] == 1, options["--only-abroad"] == 1, options["--only-trade"] == 1, options["--only-firms-abroad"] == 1, options["--large"] == 1, options["--only-ranches"] == 1, options["--only-coins"] == 1, options["--only-options"] == 1, options["--only-giants"] == 1, options["--only-giving"] == 1, options["--only-challenges"] == 1);
            return 0;
        default:
            await RenderAsync(pack, places[1], (ulong)options["--seed"], years);
            return 0;
    }
}

static async Task RenderAsync(EraPack pack, string folder, ulong seed, int years)
{
    Directory.CreateDirectory(folder);
    var game = new LocalGameService(seed, pack);
    for (int quarter = 0; quarter < years * 4; quarter++) game.SkipToNextQuarter();
    CompanyView company = (await game.GetCompanyAsync((await game.GetMarketAsync()).Quotes[0].Id))!;
    foreach (ChartRange range in new[] { ChartRange.Day, ChartRange.Week, ChartRange.TenDays, ChartRange.Month, ChartRange.Quarter, ChartRange.Year, ChartRange.All })
    {
        File.WriteAllText(Path.Combine(folder, "price-" + range.ToString().ToLowerInvariant() + ".svg"),
            SvgWriter.Write(ChartScreens.Price(company.Quote.Name, company.Candles, range, ChartTools.Default, 390, 560, 13)));
    }
    File.WriteAllText(Path.Combine(folder, "economy.svg"), SvgWriter.Write(ChartScreens.Economy((await game.GetClockAsync()).Date, await game.GetPublishedAsync(MacroNewsKind.RateDecision),
        await game.GetPublishedAsync(MacroNewsKind.Inflation), await game.GetPublishedAsync(MacroNewsKind.Jobs), 390, 360, 13)));
    Console.WriteLine("Charts saved to " + folder);
}
