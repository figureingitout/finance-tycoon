using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>What shows when no run is open: saved runs, starting a new one, and copies.</summary>
    internal sealed class StartScreens
    {
        private readonly ScreenKit _kit;
        private readonly AppTools _tools;
        private static readonly int[] YearChoices = { 10, 20, 30, 50 };
        private static readonly long[] TargetChoices = { 1_000_000, 10_000_000, 100_000_000, 1_000_000_000, 100_000_000_000 };
        private static readonly int[] HoldChoices = { 0, 30, 90, 365 };
        private const int MostYears = 100;

        /// <summary>Holding first place this long shows that it was no accident.</summary>
        private const int HoldForRichest = 90;

        private string _name = "";

        /// <summary>The ID of the way to begin, or empty for the ordinary one.</summary>
        private string _start = "";
        private Gender _gender = Gender.Man;
        private int _deleting;
        private GameMode _mode = GameMode.WealthTarget;
        private int _years = 10;

        /// <summary>The ID of the challenge, or empty for the first one.</summary>
        private string _challenge = "";

        /// <summary>In dollars. Zero is first place on the rich list, and below zero is whatever is typed.</summary>
        private long _target = 1_000_000;
        private string _typedTarget = "5000000";
        private int _holdDays;
        private string _cash = "";
        private bool _surprises = true;
        private bool _worldEvents = true;
        private bool _aging = true;
        private Difficulty _difficulty = Difficulty.Normal;

        /// <summary>The ID of the city to begin in, or empty for the map's ordinary one.</summary>
        private string _city = "";

        public StartScreens(ScreenKit kit, AppTools tools)
        {
            _kit = kit;
            _tools = tools;
        }

        public Page Build()
        {
            GameSession session = _kit.Session;
            StartInfo beginning = Beginning;
            var page = new Page { Screen = "start", Subject = "start", Title = "Bricks & Tickers" };
            foreach (CloudConflict conflict in session.Conflicts) AddConflict(page, conflict);
            bool any = false;
            foreach (SlotInfo slot in session.Slots())
            {
                if (slot.State == SlotState.Empty) continue;
                if (!any) page.Heading("Your runs");
                any = true;
                AddRun(page, slot);
            }
            if (any || session.Records().HasAny)
                page.Add("records", new RowItem { Icon = "medal", Title = "Best runs", Detail = "Your records on this iPhone, for each way to play", Tap = _kit.Sheet("Open", "Open your best runs", "records") });
            ChallengeInfo? challenge = Challenge;
            if (any) page.Heading("New run");
            else
            {
                page.Add("room", new PictureItem { Name = "home-room", Shows = "Your rented room at night" });
                page.Text("welcome", challenge != null ? challenge.About + " Win or lose, you can play on afterwards." : "You are " + beginning.Age + ", you rent a room, and you have a few hundred dollars. Work, save, buy your first share or your first building, and see how far you get.", Tone.Normal);
            }
            page.Add("name", new FieldItem { Label = "Your name", Hint = "Player", Value = _name, MostLetters = RunRules.LongestName, Typed = text => _name = text });
            var genders = page.Add("gender", new ChipsItem { Title = "You are a" });
            Choice(genders, "Man", "Play as a man", _gender == Gender.Man, () => _gender = Gender.Man);
            Choice(genders, "Woman", "Play as a woman", _gender == Gender.Woman, () => _gender = Gender.Woman);

            // Everything here has a good answer already, so a new player can start at once.
            if (challenge != null) page.Add("beginning", new RowItem { Icon = "study", Title = beginning.Name, Detail = "The challenge brings its own beginning, with " + Words.Money(challenge.Cash) + " in the bank." });
            else page.Add("beginning", new RowItem { Icon = "study", Title = beginning.Name, Detail = beginning.About, Tap = _kit.Sheet("Change", "Pick who you are at the start. Now: " + beginning.Name, "beginnings") });
            AddHome(page);
            page.Add("rules", new RowItem { Icon = "goal", Title = Rules(), Detail = RulesDetail(), Tap = _kit.Sheet("Change", "Pick how to play. Now: " + Rules(), "howtoplay") });
            if (challenge == null && ChallengeScreens.All(_kit).Count > 0)
                page.Add("challenges", new RowItem { Icon = "medal", Title = "Challenges", Detail = "Harder ways to begin, each with a medal to win", Tap = _kit.Sheet("Open", "Open the challenges", "challenges") });
            page.Add("begin", new ButtonsItem()).All.Add(PageButton.Do("Start playing", "Start a new run", Start, ButtonStyle.Main));

            if (session.CloudProblem.Length > 0) page.Add("cloud-problem", new CardItem { Kind = CardKind.Alert, Title = "iCloud sync has a problem", Detail = session.CloudProblem });
            page.Add("copies", new RowItem { Icon = "runs", Title = "Copies and iCloud", Detail = "Add a run from the Files app", Tap = _kit.Sheet("Open", "Open copies and iCloud", "copies") });
            page.Text("note", Words.Disclaimer);
            return page;
        }

        /// <summary>The first way to begin is the ordinary one.</summary>
        private StartInfo Beginning => Challenge is ChallengeInfo challenge ? _kit.Session.Pack.Settings.Life.FindStart(challenge.Start)! : _kit.Session.Pack.Settings.Life.Starts.Find(start => start.Id == _start) ?? _kit.Session.Pack.Settings.Life.Starts[0];

        /// <summary>The challenge that is picked, or null in the other ways to play.</summary>
        private ChallengeInfo? Challenge
        {
            get
            {
                List<ChallengeInfo> all = ChallengeScreens.All(_kit);
                return _mode != GameMode.Challenge || all.Count == 0 ? null : all.Find(item => item.Id == _challenge) ?? all[0];
            }
        }

        /// <summary>Picking one here also picks the way to play.</summary>
        public void AddChallenges(Page page)
        {
            page.Title = "Challenges";
            page.Text("about", ChallengeAbout);
            ChallengeScreens.AddList(page, _kit, Challenge?.Id ?? "", id => (_mode, _challenge) = (GameMode.Challenge, id));
            if (Challenge != null) page.Footer.Add(PageButton.Do("Take this one", "Play this challenge", () => { _kit.Nav.CloseAllSheets(); return ""; }, ButtonStyle.Main));
        }

        private const string ChallengeAbout = "Each one has a hard beginning or tight rules, and one way to win it. Win or lose, you can play on afterwards.";

        public void AddBeginnings(Page page)
        {
            page.Title = "Who you are at the start";
            foreach (StartInfo start in _kit.Session.Pack.Settings.Life.Starts)
            {
                string id = start.Id;
                page.Add("start " + id, new RowItem { Title = start.Name, Detail = start.About, Chosen = start == Beginning, Tap = PageButton.Do("Pick", "Begin as: " + start.Name, () => { _start = id; _kit.Nav.CloseAllSheets(); return ""; }) });
            }
        }

        public void AddCopies(Page page)
        {
            GameSession session = _kit.Session;
            page.Title = "Copies and iCloud";
            IReadOnlyList<string> copies = session.Copies();
            foreach (string copy in copies) page.Row("copy " + copy, copy, "Tap to add it as a run", "", PageButton.Do("Add", "Add the run in " + copy, () => Add(copy)));
            page.Text("about", (copies.Count == 0 ? "There are no copies here yet. " : "") + "To add a copied run, put its " + GameSession.FileEnding + " file in this game's folder in the Files app, under On My iPhone.");
            if (session.HasCloud)
                page.Text("cloud", "iCloud sync: " + (session.CloudProblem.Length > 0 ? "problem. " + session.CloudProblem : session.CloudReady ? "on. Runs stay the same on all your devices."
                    : "waiting. It needs iCloud Drive to be on in Settings, and can take a minute to connect. Runs are always saved on this device."));
        }

        /// <summary>Goes back to the runs when there is a new one to see.</summary>
        private string Add(string copy)
        {
            int before = _kit.Session.Slots().Count(slot => slot.State != SlotState.Empty);
            string message = _kit.Session.Import(copy);
            if (_kit.Session.Slots().Count(slot => slot.State != SlotState.Empty) > before) _kit.Nav.CloseAllSheets();
            return message;
        }

        // ---- Choosing a home city ---------------------------------------------------------------------------

        private MapSettings? Map => _kit.Session.Pack.Settings.Map;
        private int City => Map == null ? -1 : _city.Length == 0 ? Map.HomeCity : Map.FindCity(_city);

        private void AddHome(Page page)
        {
            if (Map == null) return;
            City city = Map.Cities[City];
            page.Add("home-city", new RowItem
            {
                Icon = "property", Title = city.Name + ", " + Map.StateOf(City).Name, Detail = "Rent " + StateScreens.Against(city.Rent).ToLowerInvariant() + ", pay " + StateScreens.Against(city.Pay).ToLowerInvariant() + "\n" + (Map.StateOf(City).IncomeTax == Fix.Zero ? "No state income tax" : "State income tax " + StateScreens.Tax(Map.StateOf(City).IncomeTax)),
                Tap = _kit.Sheet("Change", "Pick another state and city to live in", "homecity"),
            });
        }

        /// <summary>First the state, then the city.</summary>
        public void AddHomeCity(Page page, string about)
        {
            CountryView country = FirstDay.Country(Map!, City);
            PageButton Open(StateView state) => _kit.Sheet("Open", "See the cities of " + state.Name, "homecity:" + state.Index);
            if (about.Length == 0)
            {
                page.Title = "Pick your state";
                page.Add("map", new MapItem { Scene = CountryMap.Country(country, Open) });
                page.Text("about", "Rent, pay, prices and taxes differ from place to place. You can buy property anywhere, and you can move later.");
                foreach (StateView state in StateScreens.ByName(country.States))
                    page.Add("state " + state.Index, new RowItem { Title = state.Name, Detail = string.Join(", ", new List<int>(state.Cities).ConvertAll(city => country.Cities[city].Name)), Value = StateScreens.Tax(state.IncomeTax), Note = "income tax", NoteTone = Tone.Quiet, Chosen = state.Index == country.Cities[country.Home].State, Tap = Open(state) });
                return;
            }
            StateView picked = country.States[int.Parse(about, CultureInfo.InvariantCulture)];
            page.Title = picked.Name;
            PageButton Live(CityQuote city) => PageButton.Do("Live here", "Live in " + city.Place, () => { _city = city.Id; _kit.Nav.CloseAllSheets(); return ""; });
            page.Add("map", new MapItem { Scene = CountryMap.State(country, picked, Live) });
            page.Add("taxes", new FiguresItem().Add("Income tax", StateScreens.Tax(picked.IncomeTax)).Add("Property tax a year", StateScreens.Tax(picked.PropertyTax)));
            foreach (int index in picked.Cities)
            {
                CityQuote city = country.Cities[index];
                page.Add("city " + index, new RowItem { Title = city.Name, Detail = city.About + "\nRent " + StateScreens.Against(city.Rent).ToLowerInvariant() + "\nOther prices " + StateScreens.Against(city.Prices).ToLowerInvariant() + "\nPay " + StateScreens.Against(city.Pay).ToLowerInvariant(), Chosen = index == country.Home, Tap = Live(city) });
            }
        }

        // ---- Choosing how to play ---------------------------------------------------------------------------

        /// <summary>The choice as it stands, such as "Reach $1 million".</summary>
        private string Rules()
        {
            if (Challenge is ChallengeInfo challenge) return challenge.Name;
            if (_mode == GameMode.Sandbox) return "Play without a goal";
            if (_mode == GameMode.TimeBased) return "Get rich in " + Words.Count(_years, "year");
            if (_target == 0) return "Become the richest in the world";
            return "Reach " + (_target > 0 ? Money.FromUnits(_target).Said : Words.TryMoney(_typedTarget, out Money typed) ? Words.Money(typed) : "an amount you type");
        }

        private string RulesDetail() => Challenge is ChallengeInfo challenge ? challenge.About : (_mode == GameMode.WealthTarget ? (_holdDays == 0 ? "As fast as you can" : "And hold it for " + (_holdDays == 365 ? "a year" : _holdDays + " days")) + ". " : "") + (_aging ? "You grow old, and your children play on." : "Nobody grows old.");

        public void AddRules(Page page)
        {
            page.Title = "How to play";
            var modes = page.Add("mode", new ChipsItem());
            Choice(modes, "Money goal", "Play for a money goal", _mode == GameMode.WealthTarget, () => _mode = GameMode.WealthTarget);
            Choice(modes, "Years", "Play a number of years", _mode == GameMode.TimeBased, () => _mode = GameMode.TimeBased);
            if (ChallengeScreens.All(_kit).Count > 0) Choice(modes, "Challenge", "Play a challenge", _mode == GameMode.Challenge, () => _mode = GameMode.Challenge);
            Choice(modes, "Sandbox", "Play without a goal", _mode == GameMode.Sandbox, () => _mode = GameMode.Sandbox);
            if (_mode == GameMode.WealthTarget) AddTarget(page);
            else if (_mode == GameMode.TimeBased) AddYears(page);
            else if (_mode == GameMode.Challenge)
            {
                page.Text("mode-about", ChallengeAbout);
                ChallengeScreens.AddList(page, _kit, Challenge?.Id ?? "", id => _challenge = id);
            }
            else AddSandbox(page);
            page.Add("aging", new ToggleItem
            {
                Title = "Grow old", On = _aging, Detail = _mode == GameMode.Challenge && _aging ? "From 65 on, any month can be your last. A challenge has to be won in one lifetime." : _aging ? "From 65 on, any month can be your last. Then you play on as one of your children." : "Nobody dies. You can still marry and have children.",
                Tap = PageButton.Do("Grow old", _aging ? "Play without growing old" : "Play with growing old", () => { _aging = !_aging; return ""; }),
            });
        }

        private void AddTarget(Page page)
        {
            page.Text("mode-about", "Reach a fortune in as few days as you can. You can keep playing after you win.");
            var targets = page.Add("target", new ChipsItem());
            foreach (long dollars in TargetChoices)
            {
                long choice = dollars;
                Choice(targets, Money.FromUnits(dollars).Said, "The goal is " + Money.FromUnits(dollars).Said, _target == dollars, () => _target = choice);
            }
            Choice(targets, "Richest in the world", "The goal is to be the richest person in the world", _target == 0, () => { _target = 0; _holdDays = HoldForRichest; });
            Choice(targets, "Another amount", "Type an amount as the goal", _target < 0, () => _target = -1);
            if (_target < 0) page.Add("target-field", new FieldItem { Label = "Net worth to reach", Value = _typedTarget, Hint = "5000000", Numeric = true, Typed = text => _typedTarget = text });
            if (_target == 0) page.Text("target-note", "This means passing people who start with hundreds of billions, and whose fortunes move with the market. It can take many decades.");
            page.Text("hold-about", "Hold the goal for");
            var holds = page.Add("hold", new ChipsItem());
            foreach (int days in HoldChoices)
            {
                int choice = days;
                Choice(holds, days == 0 ? "Just reach it" : days == 365 ? "A year" : days + " days", days == 0 ? "Reaching the goal is enough" : "Hold the goal for " + days + " days", _holdDays == days, () => _holdDays = choice);
            }
        }

        private void AddYears(Page page)
        {
            page.Text("mode-about", "Get as rich as you can before the time is up. Your score is your net worth and your place in the world on the last day. If you go bankrupt, you play on with what is left.");
            var years = page.Add("years", new ChipsItem());
            foreach (int count in YearChoices)
            {
                int choice = count;
                Choice(years, count + " years", "Play " + count + " years", _years == count, () => _years = choice);
            }
            page.Add("years-exact", new StepperItem
            {
                Title = "Length", Value = Words.Count(_years, "year"), Detail = "About " + Hours(_years) + " of play. Some of it passes while the app is closed",
                Less = PageButton.Do("One year less", "One year less", () => { _years = Math.Max(1, _years - 1); return ""; }), More = PageButton.Do("One year more", "One year more", () => { _years = Math.Min(MostYears, _years + 1); return ""; }),
            });
        }

        private static string Hours(int years)
        {
            long minutes = (long)years * 365 * LocalGameService.MillisecondsPerDay / 60_000;
            return minutes < 60 ? minutes + " minutes" : Words.Count((minutes + 30) / 60, "hour");
        }

        private void AddSandbox(Page page)
        {
            page.Text("mode-about", "No goal and no end. You can change how the run begins.");
            page.Add("cash", new FieldItem { Label = "Cash at the start", Value = _cash, Hint = "The usual amount", Numeric = true, Typed = text => _cash = text });
            page.Add("surprises", new ToggleItem
            {
                Title = "Surprises", On = _surprises, Detail = _surprises ? "Surprise bills and layoffs can happen." : "No surprise bills and no layoffs.",
                Tap = PageButton.Do("Surprises", _surprises ? "Turn surprises off" : "Turn surprises on", () => { _surprises = !_surprises; return ""; }),
            });
            page.Add("world-events", new ToggleItem
            {
                Title = "World events", On = _worldEvents, Detail = _worldEvents ? "Recessions, booms, hacks and other big news can happen." : "No recessions, booms or other big news.",
                Tap = PageButton.Do("World events", _worldEvents ? "Turn world events off" : "Turn world events on", () => { _worldEvents = !_worldEvents; return ""; }),
            });
            page.Text("difficulty-about", _difficulty == Difficulty.Easy ? "Easy: living costs less, jobs are easier to get, and trouble is rarer. Markets are the same."
                : _difficulty == Difficulty.Hard ? "Hard: living costs more, jobs are harder to get, and trouble is more common. Markets are the same." : "Normal: everyday life as in the other ways to play.");
            var levels = page.Add("difficulty", new ChipsItem());
            foreach (Difficulty level in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                Difficulty choice = level;
                Choice(levels, level.ToString(), "Everyday life is " + level.ToString().ToLowerInvariant(), _difficulty == level, () => _difficulty = choice);
            }
        }

        private static void Choice(ChipsItem chips, string label, string spoken, bool selected, Action pick)
        {
            PageButton button = PageButton.Do(label, spoken, () => { pick(); return ""; });
            button.Selected = selected;
            chips.Choices.Add(button);
        }

        private string Start()
        {
            ChallengeInfo? challenge = Challenge;
            string start = challenge == null ? Beginning.Id : "";
            string name = _name.Trim();
            var rules = new RunRules { Mode = _mode, Start = start, PlayerName = name.Length == 0 ? "Player" : name, Gender = _gender, Aging = _aging, City = _city };
            if (challenge != null) rules.Challenge = challenge.Id;
            else if (_mode == GameMode.TimeBased) rules.Years = _years;
            else if (_mode == GameMode.WealthTarget)
            {
                Money typed = Money.Zero;
                if (_target < 0 && !Words.TryMoney(_typedTarget, out typed)) return "Enter a goal such as 5000000.";
                rules.Target = _target < 0 ? typed : Money.FromUnits(_target);
                rules.HoldDays = _holdDays;
            }
            else
            {
                string cash = _cash.Trim();
                if (cash == "0") rules.StartingCash = Money.Zero;
                else if (cash.Length > 0)
                {
                    if (!Words.TryMoney(cash, out Money amount)) return "Enter the cash at the start, such as 5000, or leave it empty.";
                    rules.StartingCash = amount;
                }
                rules.Surprises = _surprises;
                rules.WorldEvents = _worldEvents;
                rules.Difficulty = _difficulty;
            }
            string? problem = rules.Problem();
            if (problem != null) return problem;
            _kit.Settings.Count(challenge != null ? "action challenge " + challenge.Id : "action start " + start);
            _kit.Settings.Count("mode " + _mode);
            return _kit.Session.Start(_tools.NewSeed(), rules);
        }

        private void AddRun(Page page, SlotInfo slot)
        {
            int number = slot.Slot;
            if (slot.Header == null)
            {
                var damaged = page.Add("slot " + number, new CardItem { Kind = CardKind.Alert, Title = "Slot " + number + " is damaged", Detail = "Neither the save nor its backup can be opened." });
                AddDelete(damaged, number, "slot " + number);
                return;
            }
            SaveHeader header = slot.Header;
            var card = page.Add("slot " + number, new CardItem
            {
                Kind = CardKind.Step, Title = header.PlayerName + ", " + Words.Money(header.NetWorth), Detail = header.GameDate.Words + ", " + (header.Goal.Length > 0 ? header.Goal : ModeName(header.Mode)) + ", " + header.EraName + "\n" + Words.PlayTime(header.PlayMilliseconds)
                    + ", seed " + header.Seed + (slot.State == SlotState.BackupOnly ? "\nThe newest save is damaged. The one before it is fine." : ""),
            });
            card.Actions.Add(PageButton.Do("Open", "Open " + header.PlayerName + "'s run", () => _kit.Session.Open(number), ButtonStyle.Main));
            AddDelete(card, number, header.PlayerName + "'s run");
        }

        private void AddDelete(CardItem card, int slot, string name)
        {
            if (_deleting != slot)
            {
                card.Actions.Add(PageButton.Do("Delete", "Delete " + name, () => { _deleting = slot; return "Tap Delete for good to confirm. This cannot be undone."; }, ButtonStyle.Quiet));
                return;
            }
            card.Actions.Add(PageButton.Do("Keep", "Keep " + name, () => { _deleting = 0; return "Nothing was deleted."; }));
            card.Actions.Add(PageButton.Do("Delete for good", "Delete " + name + " for good", () => { _deleting = 0; return _kit.Session.Delete(slot); }, ButtonStyle.Quiet));
        }

        /// <summary>Two versions of one run, side by side. Neither is touched until the player chooses.</summary>
        private void AddConflict(Page page, CloudConflict conflict)
        {
            string key = "conflict " + conflict.Slot + " ";
            page.Heading(conflict.Here.PlayerName + "'s run was played on two devices");
            Choice(page, key + "here", conflict, "On this device", Describe(conflict.Here), "Keep this one", "Keep the copy on this device", CloudChoice.KeepHere);
            Choice(page, key + "cloud", conflict, "In iCloud", Describe(conflict.Cloud), "Keep this one", "Keep the copy in iCloud", CloudChoice.KeepCloud);
            Choice(page, key + "both", conflict, "Not sure?", "Keeping both makes two separate runs.", "Keep both", "Keep both copies", CloudChoice.KeepBoth);
        }

        private void Choice(Page page, string key, CloudConflict conflict, string title, string detail, string label, string spoken, CloudChoice choice) =>
            page.Add(key, new CardItem { Kind = CardKind.Step, Title = title, Detail = detail }).Actions.Add(PageButton.Do(label, spoken, () => _kit.Session.Resolve(conflict, choice)));

        private static string Describe(SaveHeader header) => "Saved " + DateTimeOffset.FromUnixTimeMilliseconds(header.SavedAt).ToLocalTime().ToString("MMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture)
            + "\nGame date " + header.GameDate.Words + ", net worth " + Words.Money(header.NetWorth) + "\n" + Words.PlayTime(header.PlayMilliseconds);

        private static string ModeName(GameMode mode) => mode == GameMode.TimeBased ? "time-based" : mode == GameMode.WealthTarget ? "wealth target" : mode == GameMode.Challenge ? "challenge" : "sandbox";
    }
}
