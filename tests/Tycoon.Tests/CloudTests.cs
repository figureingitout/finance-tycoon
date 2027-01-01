using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public sealed class CloudTests : IDisposable
{
    private sealed class FakeCloud : ICloudFolder
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public bool IsReady { get; set; } = true;
        public int Changes { get; set; }
        public IReadOnlyList<string> Names() => Files.Keys.Order().ToArray();
        public byte[]? Read(string name) => Files.GetValueOrDefault(name);
        public void Write(string name, byte[] bytes) => Files[name] = bytes;
        public void Delete(string name) => Files.Remove(name);
    }

    private sealed class Device
    {
        public readonly SaveStore Store;
        public readonly CloudSync Sync;
        private readonly string _name;

        public Device(string root, string name, ICloudFolder cloud)
        {
            _name = name;
            Store = new SaveStore(Path.Combine(root, name));
            Sync = new CloudSync(Store, cloud, name);
        }

        public void Play(int slot, int days)
        {
            LocalGameService game = LocalGameService.Open(Store.Load(slot).File, TestPack.Modern);
            TestPack.Run(game.World, days);
            Store.Save(slot, game.Save(_name, 0));
        }

        public int DayOf(int slot) => (int)(Store.Look(slot).Header!.GameDate.DayNumber - TestPack.Modern.Settings.Start.DayNumber);
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly FakeCloud _cloud = new();
    private readonly Device _phone, _tablet;

    public CloudTests()
    {
        _phone = new Device(_root, "phone", _cloud);
        _tablet = new Device(_root, "tablet", _cloud);
        _phone.Store.Save(1, new LocalGameService(1, TestPack.Modern).Save("phone", 0));
        _phone.Sync.Run(0);
        _tablet.Sync.Run(0);
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void A_newer_copy_moves_in_both_directions_without_asking()
    {
        Assert.Equal(0, _tablet.DayOf(1));
        _tablet.Play(1, 5);
        _tablet.Sync.Run(0);
        _phone.Sync.Run(0);
        Assert.Equal(5, _phone.DayOf(1));
        _phone.Play(1, 3);
        _phone.Sync.Run(0);
        _tablet.Sync.Run(0);
        Assert.Equal(8, _tablet.DayOf(1));
        Assert.Empty(_phone.Sync.Conflicts.Concat(_tablet.Sync.Conflicts));
    }

    [Theory]
    [InlineData(CloudChoice.KeepHere, 2, 1)]
    [InlineData(CloudChoice.KeepCloud, 9, 1)]
    [InlineData(CloudChoice.KeepBoth, 2, 2)]
    public void Copies_that_both_moved_on_wait_for_the_player(CloudChoice choice, int day, int runs)
    {
        _phone.Play(1, 9);
        _tablet.Play(1, 2);
        _phone.Sync.Run(0);
        byte[] before = _cloud.Files.Values.Single();
        _tablet.Sync.Run(0);
        _tablet.Sync.Run(0);
        CloudConflict conflict = Assert.Single(_tablet.Sync.Conflicts);
        Assert.Equal((2, before), (_tablet.DayOf(1), _cloud.Files.Values.Single()));

        _tablet.Sync.Resolve(conflict, choice);
        Assert.Equal(day, _tablet.DayOf(1));
        _tablet.Sync.Run(0);
        _phone.Sync.Run(0);
        Assert.Empty(_phone.Sync.Conflicts.Concat(_tablet.Sync.Conflicts));
        Assert.Equal(day, _phone.DayOf(1));
        foreach (Device device in new[] { _phone, _tablet })
            Assert.Equal(runs, device.Store.List().Count(s => s.Header != null));
        if (runs == 2) Assert.Equal(9, _phone.DayOf(2));
    }

    [Fact]
    public void The_run_being_played_is_never_replaced()
    {
        _tablet.Play(1, 5);
        _tablet.Sync.Run(0);
        _phone.Sync.Run(1);
        Assert.Equal(0, _phone.DayOf(1));
    }

    [Fact]
    public void A_deleted_run_stays_deleted_and_other_devices_keep_theirs()
    {
        string run = _phone.Store.Look(1).Header!.RunId;
        _phone.Store.Delete(1);
        _phone.Sync.Forget(run);
        _tablet.Play(1, 1);
        _tablet.Sync.Run(0);
        _phone.Sync.Run(0);
        Assert.Equal(SlotState.Empty, _phone.Store.Look(1).State);
        Assert.Equal(1, _tablet.DayOf(1));
    }

    [Fact]
    public void Damaged_copies_never_replace_good_ones()
    {
        string name = _cloud.Files.Keys.Single();
        _cloud.Files[name] = Encoding.UTF8.GetBytes("rubbish");
        _phone.Sync.Run(0);
        Assert.Equal(SlotState.Good, _phone.Store.Look(1).State);
        Assert.NotNull(SaveFile.FromBytes(_cloud.Files[name]));

        foreach (string file in Directory.GetFiles(Path.Combine(_root, "phone"))) File.WriteAllText(file, "rubbish");
        byte[] good = _cloud.Files[name];
        _phone.Sync.Run(0);
        Assert.Same(good, _cloud.Files[name]);
        Assert.Equal(SlotState.Good, _phone.Store.Look(2).State);
    }

    [Fact]
    public void A_copy_from_a_newer_game_is_left_alone()
    {
        string name = _cloud.Files.Keys.Single();
        byte[] newer = SaveTests.Newer(_cloud.Files[name]);
        _cloud.Files[name] = newer;
        Assert.Contains("newer version", Assert.Throws<InvalidDataException>(() => _phone.Sync.Run(0)).Message);
        Assert.Same(newer, _cloud.Files[name]);
    }

    [Fact]
    public void Nothing_happens_when_signed_out_or_full()
    {
        _cloud.IsReady = false;
        _phone.Play(1, 4);
        _phone.Sync.Run(0);
        _cloud.IsReady = true;
        _tablet.Sync.Run(0);
        Assert.Equal(0, _tablet.DayOf(1));

        for (int slot = 2; slot <= SaveStore.Slots; slot++) _phone.Store.Save(slot, new LocalGameService(1, TestPack.Modern).Save("phone", 0));
        _tablet.Store.Save(2, new LocalGameService(1, TestPack.Modern).Save("tablet", 0));
        _tablet.Sync.Run(0);
        _phone.Sync.Run(0);
        Assert.Equal(SaveStore.Slots, _phone.Store.List().Count(s => s.Header != null));
    }

    [Fact]
    public void Importing_a_run_already_here_makes_it_a_separate_run()
    {
        SaveFile copy = _phone.Store.Load(1).File;
        _phone.Store.ImportBytes(copy.ToBytes(), 2);
        Assert.NotEqual(_phone.Store.Look(1).Header!.RunId, _phone.Store.Look(2).Header!.RunId);
        Assert.Equal(copy.Header.RunId, _tablet.Store.Look(1).Header!.RunId);
    }

    // ---- The whole session, with screens ----

    private GameSession Session(string name) => new(TestPack.Modern, new SaveStore(Path.Combine(_root, name)), name, () => 5_000, Path.Combine(_root, name + "-shared"), _cloud);

    private static async Task<Page> Show(GameSession session) =>
        (await new AppScreens(session, new DeviceSettings { Tips = false }, PageTests.Guide, new AppTools()).BuildAsync()).Page;

    private static async Task<string> Tap(GameSession session, string key, string label)
    {
        Page page = await Show(session);
        return await page.Items.Single(i => i.Key == key).Buttons.Single(b => b.Label == label).Run();
    }

    [Fact]
    public async Task Playing_in_turns_on_two_devices_never_asks()
    {
        GameSession phone = Session("phone"), tablet = Session("tablet");
        Assert.Equal("", phone.Open(1));
        TestPack.Run(phone.Game!.World, 3);
        phone.Pause();
        phone.Pause(); // Looking at the app without playing changes nothing.
        _cloud.Changes++;
        tablet.Update(16);
        Assert.Equal("", tablet.Open(1));
        Assert.Equal(TestPack.Modern.Settings.Start.AddDays(3), tablet.Game!.World.Today);
        TestPack.Run(tablet.Game.World, 4);
        tablet.Pause();

        _cloud.Changes++;
        phone.Update(16);
        Assert.Equal(OpenRunState.NewerInCloud, phone.OpenRun);
        Assert.Equal("", await Tap(phone, "newer", "Use the newer one"));
        Assert.Equal(TestPack.Modern.Settings.Start.AddDays(7), phone.Game!.World.Today);
        Assert.Equal(OpenRunState.InStep, phone.OpenRun);
        phone.Close();
        Assert.Empty(phone.Conflicts);
    }

    [Fact]
    public async Task Playing_on_two_devices_at_once_shows_both_copies()
    {
        GameSession phone = Session("phone"), tablet = Session("tablet");
        phone.Open(1);
        tablet.Open(1);
        TestPack.Run(phone.Game!.World, 3);
        TestPack.Run(tablet.Game!.World, 6);
        phone.Pause();
        tablet.Pause();
        Assert.Equal(OpenRunState.Diverged, tablet.OpenRun);
        Assert.Contains((await Show(tablet)).Items, i => i.Key == "diverged");
        tablet.Close();
        Page page = await Show(tablet);
        Assert.Contains("Game date Jan 7, 2027", page.Items.Single(i => i.Key == "conflict 1 here").Words);
        Assert.Contains("Game date Jan 4, 2027", page.Items.Single(i => i.Key == "conflict 1 cloud").Words);
        Assert.Equal("Both copies are kept, as two runs.", await Tap(tablet, "conflict 1 both", "Keep both"));
        Assert.Empty(tablet.Conflicts);
        Assert.Equal(2, tablet.Slots().Count(s => s.Header != null));
    }

    [Fact]
    public async Task Sync_waits_until_the_cloud_is_ready_and_deleting_reaches_it()
    {
        _cloud.IsReady = false;
        GameSession phone = Session("phone");
        phone.Update(16);
        var app = new AppScreens(phone, new DeviceSettings { Tips = false }, PageTests.Guide, new AppTools());
        await (await app.BuildAsync()).Page.Items.Single(i => i.Key == "copies").Buttons.Single().Run();
        Assert.Contains((await app.BuildAsync()).Sheet!.Items, i => i.Words.StartsWith("iCloud sync: waiting", StringComparison.Ordinal));
        phone.Start(5, new RunRules());
        phone.Pause();
        Assert.Single(_cloud.Files);
        _cloud.IsReady = true;
        phone.Update(16);
        Assert.Equal(2, _cloud.Files.Count);
        phone.Close();
        Assert.Equal("The run was deleted.", phone.Delete(2));
        Assert.Contains(_cloud.Files.Keys, name => name.EndsWith(".deleted", StringComparison.Ordinal));
        Session("tablet").Update(16);
        Assert.Single(_tablet.Store.List(), s => s.Header != null);
    }
}
