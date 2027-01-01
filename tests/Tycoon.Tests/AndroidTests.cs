using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Newtonsoft.Json.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What is different on an Android phone.</summary>
public sealed class AndroidTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly AppScreens _app;
    private readonly FakeFiles _files = new();

    private sealed class FakeFiles : IPhoneFiles
    {
        public readonly List<string> HandedOver = new();
        public int Picks;
        public bool IsFull;

        public bool HandOver(string path)
        {
            Assert.True(File.Exists(path));
            if (!IsFull) HandedOver.Add(Path.GetFileName(path));
            return !IsFull;
        }

        public void Pick() => Picks++;
    }

    public AndroidTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared")) { Files = _files };
        _app = new AppScreens(_session, new DeviceSettings(), PageTests.Guide, new AppTools { IsAndroid = true, OpenLink = _ => { } });
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label) => await (await Front()).AllButtons().First(button => button.Label == label).Run();

    private async Task Start()
    {
        await Tap("Start playing");
        await Front();
    }

    private static bool IsApple(string text) => new[] { "iPhone", "iCloud", "Files", "App Store", "TestFlight" }.Any(word => text.Contains(word, StringComparison.Ordinal)) && !text.Contains("Files.", StringComparison.Ordinal);

    [Fact]
    public void No_text_speaks_of_an_iPhone()
    {
        // These are only on pages, or parts of pages, that an Android phone does not show.
        string[] elsewhere = { "iCloud sync", "iCloud Drive", "iCloud cop", "in iCloud", "In iCloud", "from iCloud", "under On My iPhone", "in this game's folder in the Files app" };
        var wrong = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string name in new[] { "Screens", "Service", "Content" })
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, "Tycoon." + name + ".dll"));
            foreach (Instruction step in module.GetTypes().Where(type => type.FullName != typeof(AndroidWords).FullName).SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions))
            {
                if (step.OpCode.Code == Code.Ldstr && step.Operand is string text && !elsewhere.Any(part => text.Contains(part, StringComparison.Ordinal)) && IsApple(AndroidWords.For(text))) wrong.Add(text);
            }
        }
        foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "content", "guide"), "*.json").Where(file => Path.GetFileName(file) != "versions.json"))
        {
            foreach (JValue value in JToken.Parse(File.ReadAllText(file)).SelectTokens("$..*").OfType<JValue>())
            {
                if (value.Value is string text && IsApple(AndroidWords.For(text))) wrong.Add(text);
            }
        }
        Assert.Empty(wrong);
        Assert.Equal("Your phone blocks them. This phone, a phone.", AndroidWords.For("Your iPhone blocks them. This iPhone, an iPhone."));
    }

    [Fact]
    public async Task Copies_go_to_Downloads_and_come_back_through_a_picker()
    {
        await Start();
        string said = _session.SaveCopy();
        string file = Assert.Single(_files.HandedOver);
        Assert.Equal("Saved as " + file + ", in the Downloads folder.", said);
        _files.IsFull = true;
        Assert.Contains("could not be put", _session.SaveCopy());

        _app.ShowSheet("copies");
        await Tap("Pick a file");
        Assert.Equal(1, _files.Picks);
        Assert.Contains("run", await Tap("Add"));
        Assert.Equal(2, _session.Slots().Count(slot => slot.State != SlotState.Empty));

        _app.Show("launches");
        await Tap("Pick a file");
        Assert.Equal(2, _files.Picks);
    }

    [Fact]
    public async Task Settings_leave_out_what_only_an_iPhone_has()
    {
        await Start();
        _app.Show("settings");
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "widgets");
        _app.ShowSheet("privacy");
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "age");
    }

    [Fact]
    public async Task The_back_button_closes_a_sheet_then_goes_back_then_leaves()
    {
        Assert.Null(AppScreens.BackOf(await _app.BuildAsync()));
        await Start();
        _app.Show("settings");
        _app.ShowSheet("privacy");
        await AppScreens.BackOf(await _app.BuildAsync())!.Run();
        AppFrame frame = await _app.BuildAsync();
        Assert.Null(frame.Sheet);
        Assert.Equal("settings", frame.Page.Screen);
        for (int i = 0; AppScreens.BackOf(frame) is PageButton back; i++)
        {
            Assert.True(i < 5);
            await back.Run();
            frame = await _app.BuildAsync();
        }
        Assert.NotEqual("settings", frame.Page.Screen);
    }
}
