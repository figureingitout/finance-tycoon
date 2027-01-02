using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    public enum NotePermission
    {
        NotAsked = 0,
        Denied = 1,
        Allowed = 2,
    }

    /// <summary>What a notification is about, which the player can turn on and off one by one.</summary>
    public enum NoteKind
    {
        /// <summary>A price the player asked about.</summary>
        Prices = 0,

        /// <summary>An unpaid bill, a margin call, a lost job. Time stops until the player comes back.</summary>
        Trouble = 1,

        /// <summary>Finished orders, dividends and results of what the player owns.</summary>
        Shares = 2,

        /// <summary>Pay, rent, tax and payments on debts.</summary>
        Money = 3,

        /// <summary>Family, goals, property, businesses and everything else.</summary>
        Life = 4,

        /// <summary>The game has gone as far as it goes without the player.</summary>
        Waiting = 5,
    }

    /// <summary>One notification for the phone to show at a set time.</summary>
    public sealed class PhoneNote
    {
        /// <summary>In milliseconds since 1970.</summary>
        public long At;
        public string Title = "";
        public string Text = "";

        /// <summary>Makes no sound and does not light up the screen, so that a night is not disturbed by small things.</summary>
        public bool Quiet;

        /// <summary>What a tap opens: the run, and the place in it.</summary>
        public string Opens = "";
    }

    /// <summary>The phone's own notifications. Nothing goes over the internet: the phone keeps them and shows each at its time.</summary>
    public interface IPhoneNotes
    {
        NotePermission Permission { get; }

        /// <summary>Lets the phone ask the player. The answer shows up in <see cref="Permission"/> a little later.</summary>
        void Ask();

        /// <summary>Opens this game's page in the phone's own settings.</summary>
        void OpenSettings();

        /// <summary>Replaces everything planned before.</summary>
        void Plan(IReadOnlyList<PhoneNote> notes);

        /// <summary>Takes back what is planned and what is still on the lock screen.</summary>
        void Clear();
    }

    /// <summary>Turns what will happen while the app is closed into a few notifications.</summary>
    public static class NotePlan
    {
        /// <summary>More than this in one notification is only counted.</summary>
        private const int MostNamed = 3;
        private const char Gap = '|';

        public static List<PhoneNote> Make(AwayForecast forecast, DeviceSettings settings, string run)
        {
            var notes = new List<PhoneNote>();
            if (!settings.Notes) return notes;
            var small = new List<ForeseenNews>();
            for (int i = 0; i < forecast.Items.Count; i++)
            {
                ForeseenNews news = forecast.Items[i];
                NoteKind? kind = KindOf(news.Item);
                if (kind != null && settings.Tells(kind.Value))
                {
                    if (kind == NoteKind.Prices || kind == NoteKind.Trouble) notes.Add(One(news, run, false));
                    else small.Add(news);
                }

                // Small things of one day come together, so that the phone does not buzz all the time.
                bool dayEnds = i == forecast.Items.Count - 1 || forecast.Items[i + 1].Date != news.Date;
                if (!dayEnds || small.Count == 0) continue;
                notes.Add(small.Count == 1 ? One(small[0], run, true) : Several(small, run));
                small.Clear();
            }
            if (!forecast.StoppedEarly && forecast.Days.Count > 0 && settings.Tells(NoteKind.Waiting))
                notes.Add(new PhoneNote { At = forecast.Until, Quiet = true, Title = "Your game waits for you", Text = "It is " + forecast.Ends.Words + " in the game. Time goes on when you come back.", Opens = run + Gap });
            notes.Sort((a, b) => a.At.CompareTo(b.At));
            return notes;
        }

        /// <summary>Null for news that nobody needs to be told about on their lock screen.</summary>
        public static NoteKind? KindOf(NewsItem item)
        {
            if (item.Kind == NoticeKind.Quiet || item.Group == NewsGroup.Economy) return null;
            if (item.Group == NewsGroup.Companies) return NoteKind.Shares;
            if (item.Topic == NoticeTopic.PriceAlert) return NoteKind.Prices;
            if (item.Kind == NoticeKind.Urgent) return NoteKind.Trouble;
            switch (item.Topic)
            {
                case NoticeTopic.Orders:
                case NoticeTopic.Dividends:
                case NoticeTopic.Interest:
                case NoticeTopic.Margin: return NoteKind.Shares;
                case NoticeTopic.Work:
                case NoticeTopic.Living:
                case NoticeTopic.Debts:
                case NoticeTopic.Taxes: return NoteKind.Money;
                case NoticeTopic.Property:
                case NoticeTopic.Offices:
                case NoticeTopic.Storage:
                case NoticeTopic.OwnBusiness:
                case NoticeTopic.Bank: return item.Kind == NoticeKind.Income || item.Kind == NoticeKind.Payment ? NoteKind.Money : NoteKind.Life;
                default: return NoteKind.Life;
            }
        }

        private static PhoneNote One(ForeseenNews news, string run, bool quiet) => new PhoneNote
        {
            At = news.At, Quiet = quiet, Title = TitleOf(news.Item), Text = news.Item.Text, Opens = run + Gap + Routes.For(news.Item),
        };

        private static PhoneNote Several(List<ForeseenNews> news, string run)
        {
            var lines = new List<string>();
            for (int i = 0; i < news.Count && i < MostNamed; i++) lines.Add(news[i].Item.Text);
            if (news.Count > MostNamed) lines.Add("And " + (news.Count - MostNamed) + " more.");

            // If all of it is about one thing, a tap goes straight there. Otherwise it opens that day, where each line leads on.
            string place = Routes.For(news[0].Item);
            if (news.Exists(item => Routes.For(item.Item) != place)) place = Routes.NewsOf(news[0].Date);
            return new PhoneNote { At = news[news.Count - 1].At, Quiet = true, Title = news[0].Date.Words + " in your game", Text = string.Join("\n", lines), Opens = run + Gap + place };
        }

        private static string TitleOf(NewsItem item)
        {
            if (item.Group == NewsGroup.Companies) return "A company you own shares in";
            switch (item.Topic)
            {
                case NoticeTopic.PriceAlert: return "Price alert";
                case NoticeTopic.Work: return "Your job";
                case NoticeTopic.Study: return "Your course";
                case NoticeTopic.Living: return "Your bills";
                case NoticeTopic.Debts: return "Your debts";
                case NoticeTopic.Taxes: return "Your taxes";
                case NoticeTopic.Orders: return "Your shares";
                case NoticeTopic.Dividends: return "Dividend";
                case NoticeTopic.Interest: return "Interest";
                case NoticeTopic.Margin: return "Your broker";
                case NoticeTopic.OwnBusiness: return "Your business";
                case NoticeTopic.Storage: return "Your goods";
                case NoticeTopic.Property: return "Your property";
                case NoticeTopic.Travel: return "Your trip";
                case NoticeTopic.Offices: return "Your office";
                case NoticeTopic.Bank: return "Your bank";
                case NoticeTopic.Rich: return "The rich list";
                case NoticeTopic.Goal: return "Your goal";
                case NoticeTopic.Achievement: return "Achievement";
                case NoticeTopic.Year: return "Your year";
                case NoticeTopic.Rival: return "Your rival";
                case NoticeTopic.Choice: return "Your choice";
                case NoticeTopic.Fund: return "Your hedge fund";
                case NoticeTopic.Etfs: return "Your ETFs";
                case NoticeTopic.Things: return "Boats, cars and art";
                case NoticeTopic.Giants: return "Your giant project";
                case NoticeTopic.Casino: return "Casino";
                case NoticeTopic.Giving: return "Your gifts";
                case NoticeTopic.Weekly: return "Weekly goal";
                case NoticeTopic.Family: return "Your family";
                default: return "Your game";
            }
        }

        /// <summary>Reads what a tapped notification opens.</summary>
        public static bool TryOpen(string opens, out string run, out string place)
        {
            int at = opens.IndexOf(Gap);
            run = at < 0 ? "" : opens.Substring(0, at);
            place = at < 0 ? "" : opens.Substring(at + 1);
            return run.Length > 0;
        }
    }

    /// <summary>The page where the player decides what the phone may tell them.</summary>
    internal sealed class NoteScreens
    {
        private readonly ScreenKit _kit;
        private readonly AppTools _tools;

        public NoteScreens(ScreenKit kit, AppTools tools)
        {
            _kit = kit;
            _tools = tools;
        }

        private static readonly (NoteKind Kind, string Title, string Detail)[] Kinds =
        {
            (NoteKind.Prices, "Price alerts", "A price you asked about is reached."),
            (NoteKind.Trouble, "When something needs you", "A bill you cannot pay, a margin call, a lost job. The game stops until you are back."),
            (NoteKind.Shares, "Your shares", "Finished orders, dividends, and results of companies you own shares in."),
            (NoteKind.Money, "Money in and out", "Pay, rent, tax and payments on debts."),
            (NoteKind.Life, "Family, goals and business", "Birthdays, achievements, tenants, new openings."),
            (NoteKind.Waiting, "When the game waits", "Once, when it has gone as far as it goes without you."),
        };

        public static string Summary(DeviceSettings settings, IPhoneNotes? phone) =>
            phone == null ? "Only on an iPhone" : !settings.Notes ? "Off" : phone.Permission == NotePermission.Denied ? "Blocked in your iPhone's settings" : "On";

        public Task AddAsync(Page page)
        {
            DeviceSettings settings = _kit.Settings;
            LocalGameService game = _kit.Game;
            IPhoneNotes? phone = _tools.Notes;
            page.Title = "Notifications";
            page.Text("about", "Your iPhone can tell you what happens in your game while it is closed. It works without internet, and nothing about you or your game is sent anywhere.");
            if (phone == null)
            {
                page.Text("none", "This only works on an iPhone.", Tone.Normal);
                return Task.CompletedTask;
            }
            page.Add("notes", new ToggleItem
            {
                Title = "Notifications", Detail = settings.Notes ? "On" : "Off. Your iPhone will ask you once if that is all right.", On = settings.Notes,
                Tap = PageButton.Do("Notifications", "Notifications", () =>
                {
                    settings.Notes = !settings.Notes;
                    if (settings.Notes && phone.Permission == NotePermission.NotAsked) phone.Ask();
                    if (!settings.Notes) phone.Clear();
                    return "";
                }),
            });
            if (!settings.Notes) return Task.CompletedTask;
            if (phone.Permission == NotePermission.Denied)
            {
                var card = page.Add("denied", new CardItem { Kind = CardKind.Alert, Title = "Your iPhone blocks them", Detail = "Allow notifications for this game in your iPhone's settings, then come back." });
                card.Actions.Add(PageButton.Do("Open settings", "Open this game's page in the iPhone's settings", () => { phone.OpenSettings(); return ""; }, ButtonStyle.Main));
            }
            if (!game.CatchUpAllowed)
            {
                var card = page.Add("waits", new CardItem { Kind = CardKind.Alert, Title = "This run stands still while the app is closed", Detail = "So there is nothing to tell you. Let time pass, and a game day takes four hours, for up to " + LocalGameService.LongestCatchUpDays + " game days. It stops if something needs you." });
                card.Actions.Add(PageButton.Do("Let time pass", "Let time pass while the app is closed", () =>
                {
                    game.CatchUpAllowed = true;
                    _kit.Session.Save();
                    return "Time now passes while the app is closed. You can change that in Settings.";
                }, ButtonStyle.Main));
            }
            page.Heading("Tell me about");
            foreach ((NoteKind kind, string title, string detail) in Kinds)
            {
                NoteKind target = kind;
                bool on = settings.Tells(kind);
                page.Add("kind " + kind, new ToggleItem { Title = title, Detail = detail, On = on, Tap = PageButton.Do(title, title, () => { settings.Tell(target, !on); return ""; }) });
            }
            page.Text("together", "Only the first two make a sound. Everything else of one game day comes together in one silent notification.");
            page.Row("alerts", "Price alerts", "Set and delete them", "", _kit.Go("Open", "Open your price alerts", "alerts"));
            return Task.CompletedTask;
        }
    }
}
