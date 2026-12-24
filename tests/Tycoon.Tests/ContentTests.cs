using System;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Xunit;

namespace Tycoon.Tests;

public class ContentTests
{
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
}
