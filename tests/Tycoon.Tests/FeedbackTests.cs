using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Notes to the maker of the game: they are never lost, never sent twice, and carry nothing else.</summary>
public sealed class FeedbackTests : IDisposable
{
    internal sealed class FakeMail : IFeedbackSender
    {
        public readonly List<JObject> Sent = new();
        public int Tries, Answer = 201;
        public Func<JObject, int>? Choose;

        public Task<int> SendAsync(string json)
        {
            Tries++;
            JObject note = JObject.Parse(json);
            int answer = Choose?.Invoke(note) ?? Answer;
            if (answer is >= 200 and < 300) Sent.Add(note);
            return Task.FromResult(answer);
        }
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly FakeMail _mail = new();
    private long _now = 1_000_000;

    private FeedbackBox Open() => new(Path.Combine(_folder, "feedback.json"), _mail, () => _now, "0.16.0", "iPhone, iOS");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task A_note_waits_through_a_restart_and_is_sent_once_there_is_internet()
    {
        _mail.Answer = 0;
        FeedbackBox box = Open();
        Assert.True(box.Add(FeedbackKind.Problem, "  The chart is empty.\r\nIt was fine before. ", "One investment", out string message));
        Assert.EndsWith(".", message);
        await box.UpdateAsync();
        await box.UpdateAsync();
        Assert.Equal(1, _mail.Tries);
        Assert.Single(box.Waiting);

        _mail.Answer = 201;
        box = Open();
        await box.UpdateAsync();
        Assert.Empty(box.Waiting);
        Assert.Empty(Open().Waiting);
        JObject note = Assert.Single(_mail.Sent);
        Assert.Equal(new[] { "app_version", "body", "device", "id", "kind", "screen" }, note.Properties().Select(item => item.Name).Order());
        Assert.Equal("The chart is empty.\nIt was fine before.", (string)note["body"]!);
        Assert.Equal("problem", (string)note["kind"]!);
        Assert.Equal("One investment", (string)note["screen"]!);
    }

    [Fact]
    public async Task Failed_tries_come_further_and_further_apart()
    {
        _mail.Answer = 503;
        FeedbackBox box = Open();
        box.Add(FeedbackKind.Idea, "More cities", "", out _);
        for (int second = 0; second < 86_400; second++)
        {
            await box.UpdateAsync();
            _now += 1_000;
        }
        Assert.InRange(_mail.Tries, 20, 40);
        box.TrySoon();
        int before = _mail.Tries;
        await box.UpdateAsync();
        Assert.Equal(before + 1, _mail.Tries);
    }

    [Fact]
    public async Task Nothing_is_sent_while_the_box_is_closed_for_a_child()
    {
        FeedbackBox box = Open();
        Assert.True(box.Add(FeedbackKind.Idea, "Written before the age was known", "", out _));
        box.IsClosed = true;
        Assert.False(box.Add(FeedbackKind.Idea, "More cities", "", out string message));
        Assert.NotEmpty(message);
        for (int i = 0; i < 10; i++)
        {
            box.TrySoon();
            await box.UpdateAsync();
            _now += 86_400_000;
        }
        Assert.Equal(0, _mail.Tries);
        Assert.Single(box.Waiting);
    }

    [Fact]
    public async Task One_that_arrived_before_counts_as_sent_and_a_refused_one_does_not_hold_up_the_rest()
    {
        FeedbackBox box = Open();
        box.Add(FeedbackKind.Idea, "refused", "", out _);
        box.Add(FeedbackKind.Idea, "known", "", out _);
        box.Add(FeedbackKind.Idea, "fine", "", out _);
        _mail.Choose = note => (string)note["body"]! switch { "refused" => 400, "known" => 409, _ => 201 };
        for (int i = 0; i < 10; i++)
        {
            await box.UpdateAsync();
            _now += 3_600_000;
        }
        Assert.Equal("refused", Assert.Single(box.Waiting).Text);
        Assert.Equal("fine", (string)Assert.Single(_mail.Sent)["body"]!);
        box.Delete(box.Waiting[0].Id);
        Assert.Empty(Open().Waiting);
    }

    [Fact]
    public void Text_is_cut_and_cleaned_and_the_box_has_an_end()
    {
        FeedbackBox box = Open();
        Assert.False(box.Add(FeedbackKind.Idea, " \n a ", "", out _));
        Assert.True(box.Add(FeedbackKind.Idea, "a\0b\ud83dc \ud83d\ude00" + new string('x', 5_000), new string('s', 200), out _));
        FeedbackNote note = box.Waiting[0];
        Assert.StartsWith("abc \ud83d\ude00x", note.Text);
        Assert.Equal(FeedbackBox.MostLetters, note.Text.Length);
        Assert.Equal(80, note.Screen.Length);
        for (int i = 1; i < FeedbackBox.MostWaiting; i++) Assert.True(box.Add(FeedbackKind.Idea, "Note " + i, "", out _));
        Assert.False(box.Add(FeedbackKind.Idea, "One more", "", out string full));
        Assert.Contains("waiting", full);
        File.WriteAllText(Path.Combine(_folder, "feedback.json"), "[{\"id\":3},7");
        Assert.Empty(Open().Waiting);
    }
}
