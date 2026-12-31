using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Tycoon.Service
{
    public enum FeedbackKind
    {
        Idea = 0,
        Problem = 1,

        /// <summary>A game report that the player chose to send from a test build.</summary>
        Report = 2,
    }

    /// <summary>One note to the maker of the game, exactly as it is sent.</summary>
    public sealed class FeedbackNote
    {
        /// <summary>A random number made for this note, so that sending it twice still counts once. It says nothing about the player.</summary>
        public string Id = "";
        public FeedbackKind Kind;
        public string Text = "";

        /// <summary>The screen it is about, or empty.</summary>
        public string Screen = "";
        public string Version = "";
        public string Device = "";

        internal JObject ToJson() => new JObject
        {
            ["id"] = Id, ["kind"] = Kind == FeedbackKind.Idea ? "idea" : Kind == FeedbackKind.Report ? "report" : "problem", ["body"] = Text, ["screen"] = Screen, ["app_version"] = Version, ["device"] = Device,
        };

        /// <summary>Null if something is missing.</summary>
        internal static FeedbackNote? From(JToken token)
        {
            if (!(token is JObject from)) return null;
            string Read(string name) => from[name]?.Type == JTokenType.String ? (string)from[name]! : "";
            var note = new FeedbackNote { Id = Read("id"), Kind = Read("kind") == "problem" ? FeedbackKind.Problem : Read("kind") == "report" ? FeedbackKind.Report : FeedbackKind.Idea, Text = Read("body"), Screen = Read("screen"), Version = Read("app_version"), Device = Read("device") };
            return Guid.TryParse(note.Id, out _) && note.Text.Length > 0 ? note : null;
        }
    }

    /// <summary>Sends one note over the internet.</summary>
    public interface IFeedbackSender
    {
        /// <returns>The answer's HTTP status, or 0 if nothing answered. Never throws.</returns>
        Task<int> SendAsync(string json);
    }

    /// <summary>
    /// Notes from the player. They wait in a file on the phone until they are sent, so the game never needs the
    /// internet. Only what the player wrote here is sent, never anything about a run, unless they send a game report.
    /// </summary>
    public sealed class FeedbackBox
    {
        public const int MostLetters = 4_000, MostInReport = 16_000;
        public const int MostWaiting = 50;
        private const int LongestScreen = 80, LongestVersion = 40, LongestDevice = 120;
        private const long FirstWait = 30_000, LongestWait = 3_600_000;

        private readonly string _file, _version, _device;
        private readonly IFeedbackSender _sender;
        private readonly Func<long> _now;
        private readonly List<FeedbackNote> _waiting = new List<FeedbackNote>();
        private long _nextTry, _wait = FirstWait;
        private bool _sending;

        /// <param name="now">Milliseconds since 1970.</param>
        public FeedbackBox(string file, IFeedbackSender sender, Func<long> now, string version, string device)
        {
            _file = file;
            _sender = sender;
            _now = now;
            _version = Clean(version, LongestVersion);
            _device = Clean(device, LongestDevice);
            if (_version.Length == 0) _version = "?";
            Load();
        }

        public IReadOnlyList<FeedbackNote> Waiting => _waiting;

        /// <summary>What is sent along with each note.</summary>
        public string Device => _device;

        /// <summary>Set for a child, where the law makes apps look at the player's age. Then nothing is written or sent.</summary>
        public bool IsClosed { get; set; }

        /// <summary>Goes up whenever a note is sent, so a screen knows it should change.</summary>
        public int SentCount { get; private set; }

        public bool Add(FeedbackKind kind, string text, string screen, out string message)
        {
            if (IsClosed)
            {
                message = "Notes cannot be sent from here.";
                return false;
            }
            text = Clean(text, kind == FeedbackKind.Report ? MostInReport : MostLetters);
            if (text.Length < 3)
            {
                message = "Write a few words first.";
                return false;
            }
            if (_waiting.Count >= MostWaiting)
            {
                message = "There are already " + MostWaiting + " notes waiting. Connect to the internet to send them, or delete some.";
                return false;
            }
            var note = new FeedbackNote { Id = Guid.NewGuid().ToString(), Kind = kind, Text = text, Screen = Clean(screen, LongestScreen), Version = _version, Device = _device };
            _waiting.Add(note);
            if (!Save())
            {
                _waiting.Remove(note);
                message = "Your note could not be kept on this iPhone. Is its storage full?";
                return false;
            }
            TrySoon();
            message = "Thank you! It is sent as soon as there is internet.";
            return true;
        }

        public void Delete(string id)
        {
            if (_waiting.RemoveAll(note => note.Id == id) > 0) Save();
        }

        /// <summary>Tries again without waiting, such as when the player comes back to the app.</summary>
        public void TrySoon()
        {
            _nextTry = 0;
            _wait = FirstWait;
        }

        /// <summary>Call often. Sends at most one note at a time, and waits longer after each try that failed.</summary>
        public async Task UpdateAsync()
        {
            if (IsClosed || _sending || _waiting.Count == 0 || _now() < _nextTry) return;
            _sending = true;
            FeedbackNote note = _waiting[0];
            try
            {
                int status = await _sender.SendAsync(note.ToJson().ToString(Formatting.None));

                // 409 means that it arrived before, and only the answer got lost.
                if ((status >= 200 && status < 300) || status == 409)
                {
                    _waiting.Remove(note);
                    SentCount++;
                    TrySoon();
                    Save();
                    return;
                }

                // Another note goes first next time, so one that is refused cannot hold up the rest.
                if (_waiting.Remove(note)) _waiting.Add(note);
                _nextTry = _now() + _wait;
                _wait = Math.Min(LongestWait, _wait * 2);
            }
            finally
            {
                _sending = false;
            }
        }

        /// <summary>Without characters that a database refuses, and not too long.</summary>
        private static string Clean(string text, int most)
        {
            var clean = new StringBuilder();
            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            for (int i = 0; i < text.Length; i++)
            {
                char letter = text[i];
                bool pair = char.IsHighSurrogate(letter) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
                if (clean.Length + (pair ? 2 : 1) > most) break;
                if (pair) clean.Append(letter).Append(text[++i]);
                else if (!char.IsSurrogate(letter) && (letter == '\n' || !char.IsControl(letter))) clean.Append(letter);
            }
            return clean.ToString().Trim();
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_file)) return;
                foreach (JToken token in JArray.Parse(File.ReadAllText(_file)))
                {
                    if (FeedbackNote.From(token) is FeedbackNote note && _waiting.Count < MostWaiting) _waiting.Add(note);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is JsonException)
            {
                // Notes that cannot be read are lost. The game goes on.
            }
        }

        private bool Save()
        {
            try
            {
                var all = new JArray();
                foreach (FeedbackNote note in _waiting) all.Add(note.ToJson());
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                string next = _file + ".new";
                File.WriteAllText(next, all.ToString(Formatting.None));
                if (File.Exists(_file)) File.Replace(next, _file, null);
                else File.Move(next, _file);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
