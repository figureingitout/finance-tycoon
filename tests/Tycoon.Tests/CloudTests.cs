using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
        byte[] newer = (byte[])_cloud.Files[name].Clone();
        newer[12] = (byte)'9';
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
}
