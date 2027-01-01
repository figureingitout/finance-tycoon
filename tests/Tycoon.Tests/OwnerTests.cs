using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The owner's menu that only test builds have.</summary>
public sealed class OwnerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly AppScreens _app;

    public OwnerTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, new DeviceSettings { Tips = false }, PageTests.Guide, new AppTools { NewSeed = () => 7, Extra = new OwnerScreens(Path.Combine(_folder, "copies")) });
        Assert.Equal("", _session.Start(7, new RunRules()));
        _app.BuildAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameWorld World => _session.Game!.World;

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label, string? key = null)
    {
        Page page = await Front();
        IEnumerable<PageButton> buttons = key == null ? page.AllButtons() : page.Items.Single(i => i.Key == key).Buttons;
        return await buttons.First(b => b.Label == label).Run();
    }

    private async Task Type(string key, string text) => ((FieldItem)(await Front()).Items.Single(i => i.Key == key)).Typed(text);

    [Fact]
    public async Task There_is_no_way_in_without_the_test_build()
    {
        var plain = new AppScreens(_session, new DeviceSettings(), PageTests.Guide, new AppTools());
        await plain.BuildAsync();
        plain.Show("settings");
        Assert.DoesNotContain((await plain.BuildAsync()).Page.Items, i => i.Key == "extra");
        plain.Show("owner");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => plain.BuildAsync());

        _app.Show("settings");
        await Tap("Open", "extra");
        Assert.Equal("Owner's menu", (await Front()).Title);
    }

    [Fact]
    public async Task The_owner_can_give_and_lend_money_to_the_player()
    {
        TestPack.Run(World, 3);
        Money before = World.GetAccount(World.PlayerCash).Balance, sum = World.LedgerSum();
        _app.Show("owner");
        await Tap("Open", "money");
        await Type("give", "2,500,000");
        await Tap("Give it");
        await Tap("Choose", "reason " + (int)OwnerReason.Test);
        await Tap("Do it");
        Assert.Equal(before + Money.FromUnits(2_500_000), World.GetAccount(World.PlayerCash).Balance);

        await Tap("Lend");
        await Tap("Choose", "reason " + (int)OwnerReason.Test);
        await Tap("Do it");
        Assert.Equal(before + Money.FromUnits(3_500_000), World.GetAccount(World.PlayerCash).Balance);
        Assert.Contains(World.PlayerPerson.Credit.Accounts, account => account.Balance == Money.FromUnits(1_000_000));
        Assert.Equal(sum, World.LedgerSum());
        Assert.Contains(OwnerLog.Read(World), entry => entry.Text.StartsWith("Give $2,500,000", StringComparison.Ordinal));

        // It is paid back like any other loan.
        TestPack.Run(World, 95);
        Assert.Contains(World.PlayerPerson.Credit.Accounts, account => account.Balance > Money.FromUnits(900_000) && account.Balance < Money.FromUnits(1_000_000));
        Assert.True(World.Reserve.OwnerActed);
    }

    [Fact]
    public async Task An_action_needs_a_reason_is_logged_and_can_be_undone_by_going_back()
    {
        TestPack.Run(World, 3);
        Fix before = World.Macro.BaseRate;
        GameDate day = World.Today;
        _app.Show("ownerbank");
        await Type("rate", "abc");
        Assert.Equal("Type a number first.", await Tap("Set the rate"));
        await Type("rate", "7.5");
        Assert.Equal("", await Tap("Set the rate"));
        Assert.Equal("Do this?", (await Front()).Title);
        Assert.Equal("Choose a reason first.", await Tap("Do it"));
        Assert.Equal(before, World.Macro.BaseRate);
        await Tap("Choose", "reason " + (int)OwnerReason.Stability);
        await Tap("Do it");
        Assert.Equal(Fix.Ratio(75, 1000), World.Macro.BaseRate);

        // The same heavy step has to wait for a day.
        await Type("rate", "2");
        await Tap("Set the rate");
        await Tap("Choose", "reason " + (int)OwnerReason.Test);
        Assert.Contains("already used", await Tap("Do it"));
        await Tap("Cancel");
        Assert.Equal(Fix.Ratio(75, 1000), World.Macro.BaseRate);

        List<OwnerEntry> log = OwnerLog.Read(World);
        Assert.Equal(new[] { false, true }, log.Select(e => e.Done));
        Assert.Equal("Set the base rate to 7.5%.", log[1].Text);
        Assert.Equal("Steady the economy", log[1].Reason);
        Assert.Equal(day, log[1].Date);

        TestPack.Run(World, 40);
        GameDate later = World.Today;
        _app.Show("ownerback");
        PageItem[] copies = (await Front()).Items.Where(i => i.Key.StartsWith("copy ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, copies.Length);
        await Tap("Open", copies[^1].Key);
        await Tap("Choose", "reason " + (int)OwnerReason.Correction);
        Assert.Contains("went back", await Tap("Do it"));
        Assert.Equal(day, World.Today);
        Assert.Equal(before, World.Macro.BaseRate);
        Assert.True(World.Reserve.OwnerActed);
        OwnerEntry note = Assert.Single(OwnerLog.Read(World));
        Assert.Contains(later.Words, note.Text);
        Assert.Contains("Set the base rate to 7.5%.", note.Text);

        // The run goes on in its slot, and the time that was undone is kept as well.
        int slot = _session.Slot;
        ulong hash = World.StateHash();
        _session.Close();
        Assert.Equal("", _session.Open(slot));
        Assert.Equal(hash, World.StateHash());
        await Front();
        _app.Show("ownerback");
        Assert.Contains((await Front()).Items, i => i.Words.Contains(later.Words));
        Assert.Contains("Set the base rate", OwnerLog.Export(World));
        _app.Show("settings");
        Assert.Contains((await Front()).Items, i => i.Key == "owner-acted");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Every_button_of_the_menu_works_or_says_why_not(int start)
    {
        Rng choices = Rng.ForStream((ulong)start, "owner taps");
        await _session.Game!.SubmitAsync(new OpenBrokerage(Money.FromUnits(10)));
        World.Submit(World.CentralBank, 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(900_000)));
        FirmsView firms = await _session.Game.GetFirmsAsync();
        await _session.Game.SubmitAsync(new BuyFirm(firms.ForSale[0].Number, firms.ForSale[0].Asking));
        var layout = new PageLayout(new LayoutOptions { Width = 390, Height = 812, TextScale = 1.3f });
        var seen = new SortedSet<string>();
        var done = new SortedSet<string>();
        for (int step = 0; step < 1_500; step++)
        {
            if (step % 12 == 0)
            {
                string company = World.Companies.Companies[(int)choices.NextBelow(World.Companies.Companies.Count)].Settings.Id;
                string firm = World.Firms.Firms.FirstOrDefault(f => f.Owner == World.Player)?.Number.ToString() ?? "1";
                string launch = World.Launches.Count > 0 ? World.Launches[0].Number.ToString() : "1";
                string[] places = { "owner", "ownerbank", "ownerevents", "ownergood:chips", "ownertaxes", "ownercompanies", "ownercompany:" + company, "ownerlaunch:" + launch, "ownerpeople", "ownerperson:" + World.Player.Value, "ownerlend:firm:" + firm, "ownerback", "ownerlog" };
                _app.Show(places[choices.NextBelow(places.Length)]);
            }
            AppFrame frame = await _app.BuildAsync();
            Page page = frame.Sheet ?? frame.Page;
            if (seen.Add(page.Screen) || step % 20 == 0)
            {
                Assert.Empty(page.Items.GroupBy(i => i.Key).Where(g => g.Count() > 1).Select(g => page.Screen + " " + g.Key));
                foreach (View view in layout.Screen(frame).All()) if (view.Kind == ViewKind.Text) Assert.True(view.Words.Length > 0, page.Screen);
            }
            foreach (FieldItem field in page.Items.OfType<FieldItem>()) if (choices.NextBelow(2) == 0) field.Typed(field.Numeric ? new[] { "1", "15", "-3", "", "x", "99999999999999999999", "5000" }[choices.NextBelow(7)] : field.Key == "ticker" ? "ZZ" : "Name");
            PageButton[] buttons = page.Screen == "ownerdo" ? page.AllButtons().Where(b => choices.NextBelow(3) == 0 || b.Label == "Do it").ToArray() : page.AllButtons().ToArray();
            PageButton button = buttons[choices.NextBelow(buttons.Length)];
            string message = await button.Run();
            Assert.True(message.Length == 0 || message[^1] is '.' or '\u201d', button.Spoken + ": " + message);
            if (step % 5 == 0) TestPack.Run(World, 1);
        }
        foreach (OwnerEntry entry in OwnerLog.Read(World)) Assert.DoesNotContain("Unknown", entry.Text);
        Assert.Subset(seen, new SortedSet<string> { "owner", "ownerbank", "ownerevents", "ownergood", "ownertaxes", "ownertax", "ownercompanies", "ownercompany", "ownerpeople", "ownerperson", "ownerlend", "ownerback", "ownerlog", "ownerdo" });
        Assert.Equal(Money.Zero, World.LedgerSum());
    }
}
