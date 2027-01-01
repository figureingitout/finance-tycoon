using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class SaveTests
{
    private const string Folder = "saves";

    /// <summary>A disk in memory that can lose power after any number of steps.</summary>
    private sealed class FakeDisk : ISaveDisk
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public int StepsUntilPowerCut = int.MaxValue;

        public byte[]? Read(string path) => Files.TryGetValue(path, out byte[]? bytes) ? bytes : null;

        public void Write(string path, byte[] bytes)
        {
            if (StepsUntilPowerCut == 1) Files[path] = bytes[..(bytes.Length / 2)];
            Step();
            Files[path] = bytes;
        }

        public void Move(string from, string to)
        {
            Step();
            Files[to] = Files[from];
            Files.Remove(from);
        }

        public void Delete(string path)
        {
            Step();
            Files.Remove(path);
        }

        private void Step()
        {
            if (--StepsUntilPowerCut <= 0) throw new IOException("The power went out.");
        }
    }

    private static LocalGameService NewGame(ulong seed = 5, RunRules? rules = null) => new(seed, TestPack.Modern, rules);

    private static string Slot(string ending) => Path.Combine(Folder, "slot-1" + ending);

    /// <summary>If a field were left out of saving, the copy would drift apart from the original.</summary>
    [Fact]
    public void A_loaded_game_is_identical_and_stays_identical()
    {
        Parallel.ForEach(new ulong[] { 1, 2, 3, 4 }, seed =>
        {
            GameWorld world = ScriptedRun.Play(seed, TestPack.Modern.Settings, 6);
            byte[] bytes = SaveFile.Create(new SaveHeader { EraId = "modern" }, world, new RunRecord(), false).ToBytes();
            GameWorld loaded = SaveFile.FromBytes(bytes).Restore(TestPack.Modern);
            Assert.Equal(world.ModuleHashes(), loaded.ModuleHashes());
            Assert.Equal(world.Log.Count, loaded.Log.Count);
            for (int i = 0; i < 24 * 500; i++)
            {
                world.Tick();
                loaded.Tick();
                if (i % 900 != 0) continue;
                var shift = new WorkShift("delivery");
                Assert.Equal(world.Submit(world.Player, 100_000 + i, shift).Code, loaded.Submit(loaded.Player, 100_000 + i, shift).Code);
            }
            Assert.Equal(world.ModuleHashes(), loaded.ModuleHashes());
        });
    }

    [Fact]
    public void All_three_modes_and_their_choices_are_saved()
    {
        RunRules[] choices =
        {
            RunRules.TimeBased(30), RunRules.WealthTarget(Money.FromUnits(1_000_000_000_000), 90), RunRules.WealthTarget(Money.Zero),
            new() { StartingCash = Money.FromUnits(5_000_000), Surprises = false, Difficulty = Difficulty.Hard, PlayerName = "Zoë", Start = "graduate" },
        };
        foreach (RunRules rules in choices)
        {
            SaveFile saved = SaveFile.FromBytes(NewGame(9, rules).Save("phone", 1).ToBytes());
            RunRules back = LocalGameService.Open(saved, TestPack.Modern).World.Rules;
            Assert.Equal((rules.Mode, rules.Years, rules.Target, rules.HoldDays), (back.Mode, back.Years, back.Target, back.HoldDays));
            Assert.Equal((rules.StartingCash, rules.Surprises, rules.Difficulty), (back.StartingCash, back.Surprises, back.Difficulty));
            Assert.Equal((rules.PlayerName, rules.Mode), (saved.Header.PlayerName, saved.Header.Mode));
        }
        Assert.Equal(Money.FromUnits(5_000_000), NewGame(9, choices[3]).World.GetAccount(NewGame(9, choices[3]).World.PlayerCash).Balance);
    }

    [Theory]
    [InlineData(GameMode.TimeBased, 0, false)]
    [InlineData(GameMode.TimeBased, 30, true)]
    [InlineData((GameMode)9, 0, false)]
    public void Nonsense_choices_are_refused(GameMode mode, int years, bool good)
    {
        var rules = new RunRules { Mode = mode, Years = years };
        if (good) NewGame(1, rules);
        else Assert.Throws<ArgumentException>(() => NewGame(1, rules));
        Assert.Throws<ArgumentException>(() => NewGame(1, new RunRules { PlayerName = "  " }));
        Assert.Throws<ArgumentException>(() => NewGame(1, new RunRules { Start = "royalty" }));
        Assert.Throws<ArgumentException>(() => NewGame(1, new RunRules { Mode = GameMode.TimeBased, Years = 10, StartingCash = Money.FromUnits(1) }));
    }

    [Fact]
    public void The_list_of_slots_shows_mode_era_seed_worth_and_play_time()
    {
        var store = new SaveStore(Folder, new FakeDisk());
        LocalGameService game = NewGame(77, RunRules.TimeBased(20));
        for (int i = 0; i < 50; i++) game.Update(400);
        store.Save(3, game.Save("phone", 1_234));
        SlotInfo slot = store.List()[2];
        Assert.Equal((3, SlotState.Good), (slot.Slot, slot.State));
        SaveHeader header = slot.Header!;
        Assert.Equal((GameMode.TimeBased, "Modern", 77UL, 20_000L, 1_234L), (header.Mode, header.EraName, header.Seed, header.PlayMilliseconds, header.SavedAt));
        Assert.Equal(game.World.NetWorthOf(game.World.PlayerPerson), header.NetWorth);
        Assert.Equal(SaveStore.Slots - 1, store.List().Count(s => s.State == SlotState.Empty));
        Assert.Equal(1, store.FreeSlot());
    }

    /// <summary>Cuts the power at every step of saving. Afterwards a good game must always load, old or new.</summary>
    [Fact]
    public void Losing_power_at_any_moment_never_loses_the_game()
    {
        Parallel.For(0, 3, history =>
        {
            for (int cut = 1; cut <= 4; cut++)
            {
                var disk = new FakeDisk();
                var store = new SaveStore(Folder, disk);
                LocalGameService game = NewGame();
                for (int i = 0; i <= history; i++) store.Save(1, game.Save("phone", i));
                game.SkipToNextQuarter();
                disk.StepsUntilPowerCut = cut;
                bool saved = true;
                try { store.Save(1, game.Save("phone", 100)); }
                catch (IOException) { saved = false; }
                disk.StepsUntilPowerCut = int.MaxValue;

                long day = store.Load(1).File.Header.SavedAt;
                Assert.True(day == 100 || (!saved && day == history), $"history {history}, cut {cut}, loaded {day}");
                Assert.True(store.Look(1).State is SlotState.Good or SlotState.BackupOnly);
                store.Save(1, game.Save("phone", 200));
                Assert.Equal(200, store.Load(1).File.Header.SavedAt);
            }
        });
    }

    [Fact]
    public void A_damaged_save_falls_back_to_the_one_before_and_says_so()
    {
        var disk = new FakeDisk();
        var store = new SaveStore(Folder, disk);
        LocalGameService game = NewGame();
        store.Save(1, game.Save("phone", 1));
        store.Save(1, game.Save("phone", 2));
        byte[] damaged = disk.Files[Slot(".save")];
        damaged[damaged.Length / 2] ^= 1;

        LoadedSave loaded = store.Load(1);
        Assert.Equal(1, loaded.File.Header.SavedAt);
        Assert.Contains("damaged", loaded.Warning);
        Assert.Equal(SlotState.BackupOnly, store.Look(1).State);
        Assert.True(disk.Files.ContainsKey(Slot(".save")), "Nothing is deleted just for being damaged.");

        // Saving again must not push the damaged file over the good backup.
        disk.StepsUntilPowerCut = 2;
        Assert.Throws<IOException>(() => store.Save(1, game.Save("phone", 3)));
        disk.StepsUntilPowerCut = int.MaxValue;
        disk.Files.Remove(Slot(".new"));
        Assert.Equal(1, store.Load(1).File.Header.SavedAt);

        disk.Files[Slot(".backup")] = new byte[] { 1, 2, 3 };
        Assert.Equal(SlotState.Damaged, store.Look(1).State);
        Assert.Contains("cannot be opened", Assert.Throws<InvalidDataException>(() => store.Load(1)).Message);
        Assert.Contains("empty", Assert.Throws<InvalidDataException>(() => store.Load(2)).Message);
    }

    [Fact]
    public void Changing_any_byte_of_a_save_is_noticed()
    {
        byte[] good = NewGame().Save("phone", 1).ToBytes();
        const int Checks = 5_000;
        int apart = good.Length / Checks;
        Parallel.For(0, Checks, step =>
        {
            int i = step < 400 ? step : step * apart;
            var bad = (byte[])good.Clone();
            bad[i] ^= 0x20;
            try
            {
                // The checksum's own letters may change case and nothing else.
                SaveFile.FromBytes(bad);
                Assert.Fail("Byte " + i + " was changed and not noticed.");
            }
            catch (InvalidDataException) { }
        });
        for (int length = 0; length < good.Length; length += good.Length / 500)
            Assert.Throws<InvalidDataException>(() => SaveFile.FromBytes(good[..length]));
    }

    /// <summary>The same file with a format number that no game has yet.</summary>
    internal static byte[] Newer(byte[] save)
    {
        int end = Array.IndexOf(save, (byte)' ', 12);
        return save[..12].Concat("9999"u8.ToArray()).Concat(save[end..]).ToArray();
    }

    [Fact]
    public void A_save_from_a_newer_version_asks_for_an_update()
    {
        byte[] bytes = NewGame().Save("phone", 1).ToBytes();
        bytes = Newer(bytes);
        Assert.Contains("newer version", Assert.Throws<InvalidDataException>(() => SaveFile.FromBytes(bytes)).Message);
    }

    [Fact]
    public void Old_saves_are_upgraded_one_version_at_a_time()
    {
        Action<JObject, JObject>[] steps =
        {
            (_, body) => body["path"] = "2",
            (_, body) => body["path"] = body["path"] + "3",
            (header, body) => { body["path"] = body["path"] + "4"; header["new"] = 1; },
        };
        foreach ((int from, string path) in new[] { (1, "234"), (2, "34"), (3, "4"), (4, "") })
        {
            JObject header = new(), body = new() { ["path"] = "" };
            SaveMigrations.Run(steps, from, header, body);
            Assert.Equal(path, (string?)body["path"]);
        }
        Assert.True(SaveMigrations.Steps.Length == SaveFile.Format - 1, "Every new format needs a step from the one before.");
    }

    /// <summary>One file from every released save format stays here for good. It must always open and keep playing.</summary>
    [Fact]
    public async Task Saves_from_every_released_version_still_open()
    {
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "golden", "saves"));
        Assert.True(files.Length == SaveFile.Format, "Every format needs its own sample file.");
        foreach (string file in files)
        {
            LocalGameService game = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(file)), TestPack.Modern);
            GameWorld world = game.World;
            int format = int.Parse(Path.GetFileNameWithoutExtension(file).Substring("format-".Length));
            Assert.Equal(format >= 17 ? new[] { "good:structural_steel", "peach" } : new string[0], (await game.GetPriceAlertsAsync()).Select(alert => alert.About).Order(StringComparer.Ordinal));

            // The city of the sample for format 27 has no lot 345.
            Assert.Equal(format >= 20 ? format == 27 ? new[] { 12 } : new[] { 345, 12 } : new int[0], await game.GetSavedLotsAsync());
            Assert.Equal(format >= 24 ? 2 : 0, world.Estate.Holdings.Count(lot => game.Record.SignOn(lot.Lot) == "RILEY & CO."));
            Assert.Equal(format >= 24 ? new[] { 2028, 2027 } : new int[0], (await game.GetYearsAsync()).Select(year => year.Year));
            InvestorTests.AddsUp(world);
            if (format >= 28) Assert.True(world.FundOf(world.Player) is { } fund && fund.Units > fund.Mine && world.Broker.AccountOf(fund.Actor)!.Lots.Exists(lot => lot.Shares < 0));
            else Assert.Null(world.FundOf(world.Player));
            if (format >= 36) Assert.True(world.ManagerOf(world.Player) is { } house && house.Fees > Money.Zero && world.EtfsOf(house) is { Count: 2 } etfs && etfs.TrueForAll(etf => world.Assets.OthersIn(etf) > Money.Zero) && etfs.Exists(etf => etf.Made!.Next != null));
            else Assert.True(world.ManagerOf(world.Player) == null && world.Assets.Made.Count == 0);
            if (format >= 37) Assert.Contains(world.Grounds, ground => ground.Firm > 0 && world.Estate.Map.Cities[world.Estate.Map.Neighborhoods[ground.Neighborhood].City].Id == "new_yarrow");
            if (format >= 41) Assert.True(world.Giants.Count == 2 && world.Giants.All(giant => giant.IsBuilding && giant.Spent > Money.Zero) && world.Stadiums.Count == 1 && world.Giants.Any(giant => giant.Team != null));
            else Assert.True(world.HasGiants && world.Giants.Count == 0);
            Assert.True(world.HasGiving);
            if (format >= 42) Assert.True(world.NamedGifts.Count == 2 && world.NamedGifts[0].IsOpen && world.NamedGifts[1].Owed > Money.Zero && world.NamedGifts[1].Block >= 0 && world.FindName(world.Player)!.Deeds.Count > 3);
            else Assert.Empty(world.NamedGifts);
            Assert.Equal("Riley", world.Actors.NameOf(world.Player));
            Assert.Equal("office_clerk", world.PlayerPerson.Job);
            Assert.Equal(GameDate.Of(2029, 1, 1), world.Today);
            Assert.True(world.HasMarket);
            if (!file.Contains("format-1.")) Assert.True(world.PlayerBroker!.Lots.Count >= 2 && world.PlayerBroker.Orders.Count > 0);
            if (file.Contains("format-4")) Assert.True(world.PlayerPerson.Credit.Accounts.Count >= 3 && world.Broker.SharesOf(world.PlayerBroker!, world.Assets.Find("gold_fund")) > 0);
            if (file.Contains("format-5")) Assert.Contains(world.Firms.Firms, firm => firm.Owner == world.Player && firm.Debt > Money.Zero && firm.Contracts.Count > 0);
            if (file.Contains("format-6")) Assert.True(world.Storage.Rooms.Count > 0 && world.Goods.Sent.Count >= 2 && world.Goods.Sent.ToList().Exists(load => load.Firm > 0));
            if (file.Contains("format-7")) Assert.True(world.Offers.Count > 0 && world.Launches.Any(launch => launch.Bids.Count > 0) && world.Companies.Companies.Any(company => company.Boss == world.Player.Value));
            Assert.True(world.HasEstate && world.Estate.Map.HomeCities == 60 && world.PlayerPerson.City >= 0);
            if (file.Contains("format-8"))
            {
                List<Holding> mine = world.Estate.Holdings.Where(lot => lot.Owner == world.Player).ToList();
                Assert.True(mine.Exists(lot => lot.IsHome) && mine.Exists(lot => lot.Loan != 0 && lot.Let > 0) && mine.Exists(lot => lot.Tenant >= 0) && mine.Exists(lot => lot.UsedBy == Estate.ForStorage));
                Assert.Contains(await game.GetNewsAsync(NewsGroup.You), item => item.Topic == NoticeTopic.Property && item.Company == mine.Find(lot => lot.Loan != 0)!.Lot.ToString());
                Assert.True(mine.Exists(lot => world.JobOn(lot.Lot)?.State == JobState.Building) && mine.Exists(lot => world.Estate.AuctionOf(lot.Lot) != null));
            }
            if (file.Contains("format-9")) Assert.True(world.Reserve.OwnerActed && world.Reserve.Stakes.Count > 0 && world.Companies.Companies.Any(company => company.InCourt) && world.Reserve.Loans.Any(loan => loan.Kind == BorrowerKind.Firm));
            if (file.Contains("format-10")) Assert.True(world.Banks.OwnerLoans.Count > 0 && world.Banks.Failures.Count > 0 && world.Banks.Applications.Count > 0 && world.Banks.Banks.Any(bank => bank.Owner == world.Player));
            Assert.Equal(format >= 34, world.Banks.Banks.Any(bank => bank.Style == BankStyle.Aggressive && bank.Owner == world.Player));
            if (file.Contains("format-11")) Assert.True(world.PlayerBroker!.Contracts.Count >= 3 && world.PlayerBroker.Contracts.Exists(item => item.Interest != Money.Zero));
            if (file.Contains("format-12")) Assert.Contains(world.Companies.Companies, company => company.Story is { IsOver: false } story && story.Lines.Count > 1);
            if (file.Contains("format-30")) Assert.Contains(world.Estate.Holdings, lot => lot.Owner == world.Player && lot.Paint.Equals(new HomePaint(3, 4, 5)));
            if (format >= 31) Assert.True(world.GuestOf(world.Player) is { IsPlaying: true, Firm: 0 } guest && guest.Rounds > 3 && world.Firms.Firms.Any(firm => firm.Owner == world.Player && firm.Kind.IsCasino && firm.Tables.Limits == TableLimits.High && firm.Tables.Past.Count > 0));
            else Assert.Null(world.GuestOf(world.Player));
            Assert.Equal(format >= 32, world.GuestOf(world.Player)?.Poker is { IsOver: false });
            if (format >= 33) Assert.Contains(world.Estate.Holdings, lot => lot.Owner == world.Player && lot.Herds.Count > 0 && lot.HerdCosts > Money.Zero);
            if (file.Contains("format-13")) Assert.True(world.Firms.Firms.Any(firm => firm.HasIdea) && world.Goal.IsDone && world.Rules.HoldDays == 20 && (await game.GetAchievementsAsync()).Count(item => item.IsEarned) >= 10);
            else if (format < 14) Assert.False((await game.GetGoalAsync()).IsDone);
            Assert.Equal(format >= 14, world.Rules.Aging);
            if (format >= 16) Assert.Contains(world.WorldEvents, item => !item.IsOver && item.HasStruck && item.Lines.Count > 1);
            else Assert.True(world.WorldEvents.Count == 0 && world.Rules.WorldEvents);
            Family family = world.FamilyOf(world.Player);
            if (format < 15)
            {
                // Games from before this was kept ask for it. A marriage stays as it is, whatever the answer.
                Relative? partner = family.Partner;
                Assert.Equal(Gender.Unknown, family.Gender);
                if (partner != null) Assert.NotEqual(Gender.Unknown, partner.Gender);
                Assert.True((await game.SubmitAsync(new SayGender(0, partner?.Gender ?? Gender.Woman))).Accepted);
                Assert.Same(partner, family.Partner);
                if (partner == null) Assert.True(family.Candidates.Count == 3 && family.Candidates.TrueForAll(item => item.Gender == Gender.Man));
            }
            else Assert.NotEqual(Gender.Unknown, family.Gender);
            if (world.Rules.Aging) Assert.True(family.Partner?.Tie == FamilyTie.Married && family.Children().Count > 0 && family.IsExpecting && family.Trusts.Any(trust => world.TrustWorth(trust) > Money.Zero));
            else Assert.True(family.Partner == null && family.Relatives.Count == 0 && family.Trusts.Count == 0);
            if (format >= 15)
            {
                List<Firm> mine = world.Firms.OwnersFirms(world.Player);
                Assert.True(mine.Exists(world.Firms.HasShares) && mine.Exists(firm => firm.Parent != 0) && mine.Exists(firm => firm.Trust >= 0));
            }
            else Assert.DoesNotContain(world.Firms.Firms, firm => firm.Parent != 0 || firm.Trust >= 0 || world.Firms.HasShares(firm));
            if (format >= 25) Assert.True(world.PastRivals.Count > 0 && world.Rivals.Any(rival => rival.Lots.Count > 0) && world.Rivals.Any(rival => rival.Remarks.Exists(item => item.Answer == RivalAnswer.Tease)));
            else Assert.True(world.RivalsRace && world.Rivals.Count == 0);
            WeeklyView week = await game.GetWeeklyAsync();
            if (format >= 26) Assert.True(week.Picked != null && world.Choices.Any(choice => choice.IsWaiting) && world.Choices.Any(choice => choice.IsOver && choice.End >= 0 && world.EndOf(choice).Length > 0));
            else Assert.True(week.Offers.Count == 3 && week.DoneEver == 0 && world.HasChoices && world.Choices.Count == 0);
            Assert.Equal(format >= 27 ? 2 : 0, world.Things.Count);
            if (format >= 27) Assert.Contains(world.Things, thing => thing.GivenTo.Length > 0);
            Assert.True(world.HasCoins && world.Coins.Coins.Count >= 8 && world.Coins.Coins.All(coin => coin.Listing >= 0));
            if (format >= 39)
            {
                WalletCoins wallet = Broker.WalletOf(world.PlayerBroker!, world.FindListing("vaporloom"))!;
                Assert.True(wallet.Locked > 0 && wallet.Leaving > 0 && wallet.Free > 0 && wallet.Earned > Money.Zero);
            }
            else Assert.True(world.PlayerBroker == null || world.PlayerBroker.Wallet.Count == 0);
            BrokerAccount? account = world.PlayerBroker;
            if (format >= 40) Assert.True(account!.Options.Exists(item => item.Contracts > 0) && account.Options.Exists(item => item.Contracts < 0) && account.OptionOrders.Exists(order => order.Legs.Count == 2) && account.OptionHistory.Count >= 3);
            else Assert.True(account == null || account.Options.Count + account.OptionOrders.Count + account.OptionHistory.Count == 0);
            Assert.Equal(50, world.RichList().Count);
            Assert.Equal(53, world.Contracts.Contracts.Count);
            Assert.Equal(format >= 38, world.Trade!.Loads.Any(load => load.IsExport) && world.Trade.Loads.Any(load => !load.IsExport && load.Firm == 0) && world.Trade.Loads.Any(load => load.Firm != 0));
            Assert.Equal(format >= 38, world.Estate.Holdings.Any(lot => lot.Owner == world.Player && lot.Let > 0 && world.Estate.Map.IsAbroad(world.Estate.CityOf(lot.Lot))));
            Assert.Equal(format >= 38, world.OfficeIn(world.PlayerPerson, world.Estate.Map.Cities[world.Estate.Map.FindCity("munich")].State) != null);
            Assert.True(world.Banks.Banks.Count >= 15);
            Assert.Equal(40, world.Goods.Goods.Count);
            Assert.True(world.Firms.Firms.Count >= 32);
            Assert.Equal(14, world.Assets.Funds.Count);
            Assert.InRange(world.Life.ScoreOf(world.PlayerPerson, world.Today).Value, 500, 850);
            TestPack.Run(world, 400);
            Assert.NotEmpty(world.Rivals);
            Assert.NotEmpty(world.Choices);
            Assert.True(world.Goods.Loads.Count > 100, Path.GetFileName(file) + " has only " + world.Goods.Loads.Count + " loads on the way.");
            Assert.Empty(world.Goods.Goods.Where(good => good.Missing != 0).Select(good => Path.GetFileName(file) + " " + good.Settings.Id + " " + good.Missing));
            Assert.Equal(Money.Zero, world.LedgerSum());
            for (int hour = 0; hour < 12; hour++) world.Tick();
            Assert.True(world.Exchange.Listings[0].VolumeToday > 0);
        }
    }

    /// <summary>
    /// Games begun before there were 250 companies had another number of accounts. Their broker then lent out the money of
    /// some small company, so large purchases on credit could not be paid, and the loan was written down all the same.
    /// </summary>
    [Fact]
    public void The_broker_in_an_old_save_lends_its_own_money()
    {
        for (int format = 2; format <= SaveFile.Format; format++)
        {
            SaveFile file = SaveFile.FromBytes(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-" + format + ".tycoonsave")));
            bool owed = format >= 4 && format <= 6;
            GameWorld world = LocalGameService.Open(file, TestPack.Modern).World;
            AccountView lender = world.GetAccount(world.Broker.Lender);
            Assert.Equal("Brokerage firm", world.Actors.NameOf(lender.Owner));
            Assert.Equal(AccountKind.Outside, lender.Kind);
            if (owed) Assert.Equal(Money.Zero, world.PlayerBroker!.Loan);

            world.TakeEvents();
            world.Tick();
            List<GameEvent> told = world.TakeEvents();
            Assert.Equal(owed, told.Exists(item => item.Message.Contains("wrote off your loan")));
            Assert.DoesNotContain(told, item => item.Message.Contains("gave back"));
            if (format % 4 != 2) continue;

            // Far more than any small company has.
            BrokerAccount account = world.PlayerBroker!;
            Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new GiveMoney(world.Player, Money.FromUnits(900_000_000_000))));
            Send(world.Player, new MoveBrokerageCash(Money.FromUnits(800_000_000_000), true));
            Send(world.Player, new SetMargin(true));
            while (!world.IsStockMarketOpen || world.Hour < 11) world.Tick();
            Company giant = world.Companies.Companies.Where(company => company.State == CompanyState.Listed).MaxBy(company => Exchange.Cost(world.Exchange.Listings[company.Listing].Last, company.Shares).Cents)!;
            Money before = world.GetAccount(world.Broker.Lender).Balance, loan = account.Loan;
            long shares = Exchange.Affordable(Money.FromUnits(1_000_000_000_000), world.Exchange.Listings[giant.Listing].Last);
            Send(world.Player, new PlaceOrder(giant.Settings.Id, TradeSide.Buy, TradeType.Market, shares, 0, false));
            Assert.True(account.Loan > loan + Money.FromUnits(100_000_000_000), "format " + format + " lent " + account.Loan);
            Assert.Equal(before - world.GetAccount(world.Broker.Lender).Balance, account.Loan - loan);
            Assert.True(world.Broker.SharesOf(account, giant.Listing) >= shares / 2);
            TestPack.Run(world, 48);
            Assert.Equal(Money.Zero, world.LedgerSum());

            // What those games were left with: an order that broke off, and a loan nobody paid out.
            Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new GiveMoney(world.Player, Money.FromUnits(900_000_000_000))));
            Send(world.Player, new MoveBrokerageCash(Money.FromUnits(800_000_000_000), true));
            while (!world.IsStockMarketOpen || world.Hour < 11) world.Tick();
            AccountId right = world.Broker.Lender;
            world.Broker.UseLender(world.Companies.Companies.MinBy(company => world.GetAccount(company.Account).Balance.Cents)!.Account);
            long most = Exchange.Affordable(world.Broker.BuyingPower(account), world.Exchange.Listings[giant.Listing].Last);
            var order = new PlaceOrder(giant.Settings.Id, TradeSide.Buy, TradeType.Market, most / 10 * 9, 0, false);
            Assert.Equal(0, world.Exchange.Unpaid);
            Money owing = account.Loan;
            Send(world.Player, order);
            Assert.True(world.Exchange.Unpaid > 0 && account.Loan - owing < Money.FromUnits(1_000_000_000) && !account.Orders.Exists(item => item.Type == TradeType.Market));

            // An order that waits for its price meets sellers minute by minute. It goes, and time moves on.
            long waits = world.Exchange.Unpaid, last = world.Exchange.Listings[giant.Listing].Last;
            Send(world.Player, new PlaceOrder(giant.Settings.Id, TradeSide.Buy, TradeType.Limit, most / 2, Exchange.RoundPrice(last * 999 / 1000), true));
            Send(world.Player, new WatchMarket(giant.Listing));
            long tick = world.CurrentTick;
            world.PassMinutes(24 * 60);
            Assert.Equal(tick + 24, world.CurrentTick);
            Assert.True(world.Exchange.Unpaid > waits && !account.Orders.Exists(item => item.Type == TradeType.Limit && item.Shares == most / 2));
            Send(world.Player, new WatchMarket());
            world.Broker.UseLender(right);
            world.Broker.ForgiveLoans();
            Assert.Equal(Money.Zero, account.Loan);
            Send(world.Player, new PlaceOrder(giant.Settings.Id, TradeSide.Buy, TradeType.Market, most / 2, 0, false));
            TestPack.Run(world, 2);
            Assert.Equal(Money.Zero, world.LedgerSum());

            void Send(ActorId actor, Command command)
            {
                CommandResult result = world.Submit(actor, world.Actors.LastNumber(actor) + 1, command);
                Assert.True(result.Accepted, "format " + format + ": " + result.Message);
            }
        }
    }

    /// <summary>
    /// Two games played in 0.27.1 from a save of format 22: $4 trillion from the owner, 800 purchases that broke off and
    /// wrote down loans nobody paid out, and money moved in to pay those off. In the first $68.5 billion of false loans is
    /// left. In the second all of it was paid, and a hundred days went by.
    /// </summary>
    [Theory]
    [InlineData("false-loan", 68_536_855_913, 206)]
    [InlineData("false-loan-paid", 0, 276)]
    public void Money_paid_towards_false_loans_comes_back(string name, long owed, long billionsPaid)
    {
        GameWorld world = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "damaged", name + ".tycoonsave"))), TestPack.Modern).World;
        BrokerAccount account = world.PlayerBroker!;
        Assert.Equal(Money.Zero, account.Loan);
        Assert.Equal(Money.Zero, world.LedgerSum());

        // All the money that ever came in, in the bank, at the broker or in what the shares cost.
        Money all = world.GetAccount(world.PlayerCash).Balance + world.Broker.Cash(account) - account.GainsTaken - account.DividendsPaid + account.CostsPaid;
        foreach (Sim.Markets.Lot lot in account.Lots)
        {
            if (!world.Broker.IsContract(lot.Listing)) all += lot.Cost;
        }
        Assert.InRange((all - Money.FromUnits(4_008_045_370_568)).Cents, -2_000_000_000_00, 2_000_000_000_00);
        Assert.True(world.Broker.FreeCash(account) >= Money.FromUnits((billionsPaid - 2) * 1_000_000_000));

        world.TakeEvents();
        world.Tick();
        List<GameEvent> told = world.TakeEvents();
        GameEvent back = told.Find(item => item.Message.Contains("gave back"));
        Assert.Contains("gave back $" + billionsPaid, back.Message);
        Assert.Equal(owed > 0, told.Exists(item => item.Message.Contains("wrote off your loan of $" + (owed / 1_000_000_000))));
    }

    /// <summary>Twelve companies got new names after format 17, also in what happened before.</summary>
    [Fact]
    public void Old_saves_use_the_new_company_names()
    {
        var old = new Regex("Peach|Orinoco|Oakshire|Goldenfry|Moonbean|Palisade|Hopalong|Ledgerloom|Vaultcoin|Sunspan|Cinderpeak|Harborlight|New Yarrow|Libertyford|Windychester|Los Anglers|Northland|Westvale|Eastmark|Southmere");
        foreach (int format in new[] { 3, 9, 13, 17 })
        {
            byte[] file = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-" + format + ".tycoonsave"));
            Assert.Matches(old, Unpack(file));
            LocalGameService game = LocalGameService.Open(SaveFile.FromBytes(file), TestPack.Modern);
            string now = Unpack(game.Save("phone", 1).ToBytes());
            Assert.DoesNotMatch(old, now);
            Assert.Contains("Quaymantle Property Trust", now);
        }
    }

    [Fact]
    public void Landlords_in_an_old_game_get_a_fairer_rating_but_no_dearer_shares()
    {
        // The sample of format 23 comes from before landlords and power companies were rated by what they own.
        LocalGameService game = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-23.tycoonsave"))), TestPack.Modern);
        GameWorld world = game.World;
        List<Company> landlords = world.Companies.Companies.Where(c => c.State == CompanyState.Listed && !c.InCourt && c.Settings.Sector == Sector.RealEstate).ToList();
        Assert.Contains(landlords, c => c.Settings.Id == "towerbeam" && c.Rating <= CreditRating.BBB);
        foreach (Company c in landlords)
        {
            long before = c.Value;
            world.Companies.Revalue(world.Today);
            Assert.InRange(c.Value, before * 97 / 100, before * 103 / 100);
        }
    }

    [Fact]
    public void No_large_company_jumps_when_a_quarter_ends_without_news()
    {
        var world = new GameWorld(2, TestPack.Modern.Settings, new RunRules());
        for (int quarter = 0; quarter < 4; quarter++)
        {
            do world.Tick();
            while (world.Hour != 6 || world.Today.Day != 1 || (world.Today.Month - 1) % 3 != 0);
            var before = world.Companies.Companies.Where(c => c.State == CompanyState.Listed && !world.Companies.IsSmall(c)).Select(c => (Company: c, c.Value)).ToList();
            world.Tick();
            foreach ((Company c, long value) in before)
            {
                if (c.LastNews != world.Today) Assert.InRange(c.Value, value * 3 / 4, value * 4 / 3);
            }
        }
    }

    /// <summary>One of the made-up currencies was called a crown, and so is a jewel.</summary>
    [Fact]
    public void A_crown_to_wear_does_not_become_money()
    {
        JObject body = JObject.Parse(Unpack(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-37.tycoonsave"))));
        ((JArray)body["log"]!).Add(new JObject { ["kind"] = "buy_thing", ["data"] = new JObject { ["thing"] = "crown" } });
        ((JArray)body["log"]!).Add(new JObject { ["kind"] = "place_order", ["data"] = new JObject { ["company"] = "crown" } });
        SaveMigrations.Steps[36](new JObject(), body);
        Assert.Contains(body["state"]!["things"]!["prices"]!, price => (string?)price["kind"] == "crown");
        Assert.Equal("crown", (string?)body["log"]![((JArray)body["log"]!).Count - 2]!["data"]!["thing"]);
        Assert.Equal("norwegian_krone", (string?)body["log"]!.Last!["data"]!["company"]);
    }

    private static string Unpack(byte[] save)
    {
        int start = Array.IndexOf(save, (byte)'\n', Array.IndexOf(save, (byte)'\n') + 1) + 1;
        using var zip = new GZipStream(new MemoryStream(save, start, save.Length - start), CompressionMode.Decompress);
        return new StreamReader(zip).ReadToEnd();
    }

    [Fact]
    public void Export_and_import_make_an_equal_copy_and_never_replace_a_run()
    {
        var disk = new FakeDisk();
        var store = new SaveStore(Folder, disk);
        LocalGameService game = NewGame();
        game.SkipToNextQuarter();
        store.Save(1, game.Save("phone", 1));
        store.Export(1, "shared.tycoonsave");
        Assert.Equal("Player", store.Import("shared.tycoonsave", 4).PlayerName);
        Assert.Equal(game.World.StateHash(), LocalGameService.Open(store.Load(4).File, TestPack.Modern).World.StateHash());
        Assert.Contains("in use", Assert.Throws<InvalidDataException>(() => store.Import("shared.tycoonsave", 1)).Message);
        disk.Files["junk"] = Encoding.UTF8.GetBytes("hello\nthere\n");
        Assert.Contains("not a save", Assert.Throws<InvalidDataException>(() => store.Import("junk", 5)).Message);
        Assert.Equal(SlotState.Empty, store.Look(5).State);
        store.Delete(1);
        Assert.Equal(SlotState.Empty, store.Look(1).State);
    }

    [Fact]
    public void Copies_from_two_devices_are_told_apart()
    {
        LocalGameService phone = NewGame();
        SaveFile first = phone.Save("phone", 10);
        LocalGameService tablet = LocalGameService.Open(SaveFile.FromBytes(first.ToBytes()), TestPack.Modern);
        SaveHeader later = tablet.Save("tablet", 5).Header; // The tablet's clock is behind. It must not matter.
        Assert.Equal(SaveOrder.Same, SaveHeader.Compare(first.Header, first.Header));
        Assert.Equal(SaveOrder.SecondIsNewer, SaveHeader.Compare(first.Header, later));
        Assert.Equal(SaveOrder.FirstIsNewer, SaveHeader.Compare(later, first.Header));
        Assert.Equal(SaveOrder.Diverged, SaveHeader.Compare(phone.Save("phone", 20).Header, later));
        Assert.Equal(SaveOrder.DifferentRuns, SaveHeader.Compare(NewGame().Save("phone", 1).Header, later));
    }

    [Fact]
    public async Task The_game_saves_itself_every_other_day_and_after_actions()
    {
        var disk = new FakeDisk();
        var store = new SaveStore(Folder, disk);
        LocalGameService game = NewGame();
        var saver = new AutoSaver(game, store, 1, "phone", () => 50);

        // The save is made on another thread and written by the next update after that.
        bool Saves(int milliseconds)
        {
            bool saved = saver.Update(milliseconds);
            saver.Wait();
            return saver.HasSaveReady ? saver.Update(0) : saved;
        }

        Assert.False(Saves(10_000));
        await game.SubmitAsync(new WorkShift("delivery"));
        Assert.True(Saves(10));
        await game.SubmitAsync(new WorkShift("delivery"));
        Assert.False(Saves(100), "Quick taps share a save.");
        Assert.True(saver.HasChanges);
        Assert.True(Saves(AutoSaver.ShortestGap));
        Assert.False(saver.HasChanges);
        int saves = 0;
        for (int second = 0; second < 245; second++)
        {
            game.Update(1_000);
            if (Saves(1_000)) saves++;
        }
        Assert.Equal(2, saves);
        Assert.Equal(GameDate.Of(2027, 1, 5), LocalGameService.Open(store.Load(1).File, TestPack.Modern).World.Today);
        await game.SubmitAsync(new ApplyForJob("no_such_job"));
        Assert.False(Saves(10_000), "A refused action changes nothing worth saving.");
    }

    [Fact]
    public async Task Saving_at_once_replaces_a_save_that_is_still_being_made()
    {
        var disk = new FakeDisk();
        var store = new SaveStore(Folder, disk);
        LocalGameService game = NewGame();
        var saver = new AutoSaver(game, store, 1, "phone", () => 50);
        await game.SubmitAsync(new WorkShift("delivery"));
        Assert.False(saver.Update(AutoSaver.ShortestGap));
        Assert.True(saver.HasChanges, "It is not on the disk yet.");
        game.Update(60_000);
        long tick = game.World.CurrentTick;
        saver.SaveNow();
        Assert.False(saver.HasChanges);
        Assert.False(saver.Update(0));
        Assert.Equal(tick, LocalGameService.Open(store.Load(1).File, TestPack.Modern).World.CurrentTick);
    }

    [Fact]
    public async Task Time_away_follows_the_players_setting()
    {
        const long day = LocalGameService.MillisecondsPerDayAway, saved = 1_000_000;
        SaveFile Closed(bool allowed)
        {
            LocalGameService game = NewGame(5, new RunRules { Surprises = false });
            game.CatchUpAllowed = allowed;
            return SaveFile.FromBytes(game.Save("phone", saved).ToBytes());
        }

        Assert.Null(LocalGameService.Open(Closed(false), TestPack.Modern).CatchUp(saved + day * 5));
        LocalGameService back = LocalGameService.Open(Closed(true), TestPack.Modern);
        Assert.Null(back.CatchUp(saved - day * 50));
        Assert.Null(back.CatchUp(saved + day / 24 - 1));
        AwayReport report = back.CatchUp(saved + day * 3 + 5)!;
        Assert.Equal((3, false), (report.Days, report.StoppedEarly));
        Assert.Equal(GameDate.Of(2027, 1, 4), (await back.GetClockAsync()).Date);
        Assert.Null(back.CatchUp(saved + day * 3 + 5));

        LocalGameService yearLater = LocalGameService.Open(Closed(true), TestPack.Modern);
        Assert.Equal(7, yearLater.CatchUp(saved + day * 1_000_000)!.Days);
    }

    [Fact]
    public async Task Time_away_stops_when_something_needs_the_player()
    {
        LocalGameService game = NewGame(5, new RunRules { Surprises = false });
        game.CatchUpAllowed = true;
        await game.SubmitAsync(new TransferMoney(game.World.PlayerCash, game.World.MoneyIssuer, Money.FromUnits(400)));
        SaveFile save = game.Save("phone", 0);
        AwayReport report = LocalGameService.Open(save, TestPack.Modern).CatchUp(long.MaxValue / 2)!;
        Assert.True(report.StoppedEarly);
        Assert.Equal(3, report.Days); // The first food bill is on Monday, January 4.
        Assert.Contains("could not pay", Assert.Single(report.Yours).Text);
        Assert.True(report.NetWorthAfter < report.NetWorthBefore);
    }

    [Fact]
    public void Real_files_on_a_real_disk_work_too()
    {
        string folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SaveStore(folder);
            LocalGameService game = NewGame();
            for (int i = 1; i <= 3; i++) store.Save(2, game.Save("phone", i));
            Assert.Equal(3, store.Load(2).File.Header.SavedAt);
            Assert.Equal(new[] { "slot-2.backup", "slot-2.save" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order());
            File.WriteAllText(Path.Combine(folder, "slot-2.save"), "");
            Assert.Equal(2, store.Load(2).File.Header.SavedAt);
            store.Delete(2);
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_phones_save_check_passes_and_cleans_up()
    {
        string folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
        Assert.StartsWith("Saves passed: ", SaveCheck.Run(TestPack.Modern, folder));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_twenty_year_save_is_small()
    {
        GameWorld world = ScriptedRun.Play(8, TestPack.Modern.Settings, 20);
        byte[] bytes = SaveFile.Create(new SaveHeader { EraId = "modern" }, world, new RunRecord(), false).ToBytes();
        Assert.True(world.Log.Count > 2_000);
        // About 5.4 MB of text for some 90 companies and 30 banks, most of it price history. It was 4.8 MB without banks.
        // The compression library of each system gets it down to between 3 and 3.9 MB. The 36 cities that came with the
        // United States map take 70 KB of that, for the prices and rents of their neighborhoods, which does not grow.
        // Since trading goes on day and night, the charts of the last day and the last week take 500 KB more: five-minute
        // candles for 24 hours and hourly ones for a week, of everything on the exchange. That does not grow either.
        // The chart of ten days in half hours adds about 250 KB. With 250 companies there is three times as much history:
        // between 7 and 9 MB, depending on the machine that packs it. The many computer traders and what they own add 0.6 MB,
        // and the livelier exchange 0.3 MB. Neither grows with the years. Linux packs all of it into 7.5 MB, Windows into 9.5.
        Assert.True(bytes.Length < 10_500_000, bytes.Length + " bytes");
    }
}
