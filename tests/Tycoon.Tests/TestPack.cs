using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Tests;

/// <summary>The real modern era pack, with optional edits held in memory.</summary>
internal sealed class TestPack : IPackFiles
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "content", "eras", "modern");
    public static readonly EraPack Modern = EraPack.Load(new FolderPackFiles(Folder));

    private readonly Dictionary<string, string?> _files = new()
    {
        ["pack.json"] = File.ReadAllText(Path.Combine(Folder, "pack.json")),
        ["life.json"] = File.ReadAllText(Path.Combine(Folder, "life.json")),
        ["credit.json"] = File.ReadAllText(Path.Combine(Folder, "credit.json")),
        ["tax.json"] = File.ReadAllText(Path.Combine(Folder, "tax.json")),
        ["macro.json"] = File.ReadAllText(Path.Combine(Folder, "macro.json")),
        ["look.json"] = File.ReadAllText(Path.Combine(Folder, "look.json")),
        ["assets.json"] = File.ReadAllText(Path.Combine(Folder, "assets.json")),
        ["companies.json"] = File.ReadAllText(Path.Combine(Folder, "companies.json")),
        ["goods.json"] = File.ReadAllText(Path.Combine(Folder, "goods.json")),
        ["freight.json"] = File.ReadAllText(Path.Combine(Folder, "freight.json")),
        ["launches.json"] = File.ReadAllText(Path.Combine(Folder, "launches.json")),
        ["banks.json"] = File.ReadAllText(Path.Combine(Folder, "banks.json")),
        ["states.json"] = File.ReadAllText(Path.Combine(Folder, "states.json")),
        ["trade.json"] = File.ReadAllText(Path.Combine(Folder, "trade.json")),
        ["world.json"] = File.ReadAllText(Path.Combine(Folder, "world.json")),
        ["country.json"] = File.ReadAllText(Path.Combine(Folder, "country.json")),
        ["map.json"] = File.ReadAllText(Path.Combine(Folder, "map.json")),
        ["contracts.json"] = File.ReadAllText(Path.Combine(Folder, "contracts.json")),
        ["coins.json"] = File.ReadAllText(Path.Combine(Folder, "coins.json")),
        ["forecasts.json"] = File.ReadAllText(Path.Combine(Folder, "forecasts.json")),
        ["people.json"] = File.ReadAllText(Path.Combine(Folder, "people.json")),
        ["family.json"] = File.ReadAllText(Path.Combine(Folder, "family.json")),
        ["stories.json"] = File.ReadAllText(Path.Combine(Folder, "stories.json")),
        ["events.json"] = File.ReadAllText(Path.Combine(Folder, "events.json")),
        ["choices.json"] = File.ReadAllText(Path.Combine(Folder, "choices.json")),
        ["rivals.json"] = File.ReadAllText(Path.Combine(Folder, "rivals.json")),
        ["pulls.json"] = File.ReadAllText(Path.Combine(Folder, "pulls.json")),
        ["casino.json"] = File.ReadAllText(Path.Combine(Folder, "casino.json")),
        ["giants.json"] = File.ReadAllText(Path.Combine(Folder, "giants.json")),
        ["giving.json"] = File.ReadAllText(Path.Combine(Folder, "giving.json")),
        ["things.json"] = File.ReadAllText(Path.Combine(Folder, "things.json")),
        ["investors.json"] = File.ReadAllText(Path.Combine(Folder, "investors.json")),
        ["challenges.json"] = File.ReadAllText(Path.Combine(Folder, "challenges.json")),
        ["businesses.json"] = File.ReadAllText(Path.Combine(Folder, "businesses.json")),
    };

    public string? Read(string name) => _files.GetValueOrDefault(name);

    public TestPack Replace(string file, string old, string with)
    {
        string text = _files[file]!;
        if (!text.Contains(old, StringComparison.Ordinal)) throw new ArgumentException($"{file} does not contain {old}");
        _files[file] = text.Replace(old, with, StringComparison.Ordinal);
        return this;
    }

    public TestPack Remove(string file)
    {
        _files[file] = null;
        return this;
    }

    public static GameWorld NewWorld(ulong seed = 1, RunRules? rules = null) => new(seed, Modern.Settings, rules);

    /// <summary>A world without a stock market, for long runs that test something else.</summary>
    public static GameWorld NewQuietWorld(ulong seed = 1, RunRules? rules = null) => new(seed, Modern.Settings.OnlyPeople(), rules);

    /// <summary>A world with goods and private businesses but no stock market.</summary>
    public static GameWorld NewBusinessWorld(ulong seed = 1, RunRules? rules = null) => new(seed, Modern.Settings.WithoutMarket(), rules);

    /// <summary>Whether this company paid for another one in that quarter. That money is not in its own statement.</summary>
    public static bool TookOver(GameWorld world, Company company, Statement quarter) =>
        world.Companies.Gone.Any(gone => gone.Buyer == company.Listing && gone.Ends.Year == quarter.Year && (gone.Ends.Month + 2) / 3 == quarter.Quarter);

    public static void Run(GameWorld world, int days)
    {
        for (int i = 0; i < days * GameClock.TicksPerDay; i++) world.Tick();
    }
}
