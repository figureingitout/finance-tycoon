using System;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Xunit;

namespace Tycoon.Tests;

public class ContentTests
{
    [Fact]
    public void An_era_without_coins_works_and_bad_coins_are_refused()
    {
        Assert.Null(EraPack.Load(new TestPack().Replace("pack.json", "    \"coins\": \"coins.json\",\n", "")).Settings.Coins);
        Assert.NotNull(TestPack.Modern.Settings.Coins);
        Assert.Contains(Problems(new TestPack().Replace("coins.json", "\"ticker\": \"VPLM\"", "\"ticker\": \"BYTN\"")), problem => problem.Contains("already used", StringComparison.Ordinal));
        Assert.Contains(Problems(new TestPack().Replace("coins.json", "\"ticker\": \"SOGGY\"", "\"ticker\": \"WBGS\"")), problem => problem.Contains("already used", StringComparison.Ordinal));
        Assert.Contains(Problems(new TestPack().Replace("coins.json", "\"swing\": 0.75", "\"swing\": 7.5")), problem => problem.Contains("swing", StringComparison.Ordinal));
        Assert.NotEmpty(Problems(new TestPack().Remove("coins.json")));
    }

    private static string[] Problems(TestPack pack) => EraPack.Validate(pack).Select(p => p.ToString()).ToArray();

    [Fact]
    public void The_modern_pack_is_good()
    {
        Assert.Empty(Problems(new TestPack()));
        Assert.Equal(GameDate.Of(2027, 1, 1), TestPack.Modern.Settings.Start);
        Assert.Equal(Fix.BasisPoints(4_125) / Fix.FromInt(10), TestPack.Modern.Settings.Macro.BaseRate);
    }

    [Theory]
    [InlineData("\"base_rate\": 0.04125", "\"base_rte\": 0.04125", "macro.json line 3: \"start.base_rte\" is not a field this file can have; check the spelling or remove it")]
    [InlineData("\"base_rate\": 0.04125", "\"base_rate\": 0.9", "macro.json line 3: \"start.base_rate\" is 0.9, but must be from 0 to 0.5")]
    [InlineData("\"base_rate\": 0.04125", "\"base_rate\": \"4%\"", "macro.json line 3: \"start.base_rate\" must be a number without quotes")]
    [InlineData("\"base_rate\": 0.04125", "\"base_rate\": 0.041250000001", "macro.json line 3: \"start.base_rate\" has more than nine decimals")]
    [InlineData("\"base_rate\": 0.04125", "\"base_rate\": 1e400", null)]
    [InlineData("\"base_rate\": 0.04125", "\"base_rate\": NaN", null)]
    [InlineData("\"base_rate\": 0.04125,", "\"base_rate\": 0.04125, \"base_rate\": 0.05,", null)]
    [InlineData("\"base_rate\": 0.04125,", "\"base_rate\": 0.04125", null)]
    public void A_bad_macro_file_is_refused_with_a_clear_message(string old, string with, string? expected)
    {
        string[] problems = Problems(new TestPack().Replace("macro.json", old, with));
        Assert.NotEmpty(problems);
        if (expected != null) Assert.Contains(expected, problems);
        Assert.All(problems, p => Assert.StartsWith("macro.json", p));
    }

    [Fact]
    public void Missing_files_and_wrong_versions_are_refused()
    {
        Assert.Equal(new[] { "pack.json: the file is missing" }, Problems(new TestPack().Remove("pack.json")));
        Assert.Equal(new[] { "macro.json: the file is missing" }, Problems(new TestPack().Remove("macro.json")));
        Assert.Contains(Problems(new TestPack().Replace("pack.json", "\"format\": 1", "\"format\": 2")), p => p.Contains("reads format 1"));
        Assert.Contains(Problems(new TestPack().Replace("pack.json", "\"macro.json\"", "\"../secrets.json\"")), p => p.Contains("plain .json file name"));
        Assert.Contains(Problems(new TestPack().Replace("pack.json", "2027-01-01", "2027-02-30")), p => p.Contains("must be a real date"));
    }

    [Fact]
    public void Loading_a_bad_pack_lists_every_problem_at_once()
    {
        TestPack pack = new TestPack().Replace("macro.json", "0.04125", "9").Replace("macro.json", "\"unemployment\": 0.040", "\"unemployment\": true");
        PackException error = Assert.Throws<PackException>(() => EraPack.Load(pack));
        Assert.Equal(2, error.Problems.Count);
    }

    [Theory]
    [InlineData("life.json", "\"always_hires\": true", "\"always_hires\": false", "nobody can get stuck without work")]
    [InlineData("life.json", "\"id\": \"cashier\"", "\"id\": \"fast_food_worker\"", "already used above")]
    [InlineData("life.json", "\"name\": \"A friend's couch\", \"monthly_cost\": 0", "\"name\": \"A friend's couch\", \"monthly_cost\": 5", "must be 0 for the first option")]
    [InlineData("life.json", "\"credential\": \"nursing_license\", \"teaches\": {\"negotiation\": 6", "\"credential\": \"nursing\", \"teaches\": {\"negotiation\": 6", "is not given by any course")]
    [InlineData("life.json", "\"housing\": \"room\"", "\"housing\": \"castle\"", "not one of the options")]
    [InlineData("life.json", "\"needs_option\": \"used_car\"", "\"needs_option\": \"tank\"", "must name a living choice")]
    [InlineData("life.json", "\"monthly_payment\": 330", "\"monthly_payment\": 100", "does not cover the interest")]
    [InlineData("life.json", "\"yearly_pay\": 35000", "\"yearly_pay\": -1", "must be from 1 to")]
    [InlineData("tax.json", "\"from\": 12800", "\"from\": 0", "must be above the bracket before it")]
    [InlineData("tax.json", "\"rate\": 0.37", "\"rate\": 0.60", "earning more always leaves people with more")]
    [InlineData("tax.json", "\"local_income\"", "\"local_incom\"", "is missing")]
    public void Bad_life_and_tax_files_are_refused_with_a_clear_message(string file, string old, string with, string expected)
    {
        string[] problems = Problems(new TestPack().Replace(file, old, with));
        Assert.Contains(problems, p => p.StartsWith(file + " line ") && p.Contains(expected));
    }
}
