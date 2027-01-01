using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Giant projects that take years: an island, a space company, a sports team and a new part of a city.</summary>
    internal sealed class GiantScreens
    {
        private readonly ScreenKit _kit;

        // What the player has typed and picked for a new project, and the new name of an old one.
        private string _about = "", _name = "", _city = "", _sport = "";
        private bool _named;
        private int _plan, _color, _second;

        public GiantScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        /// <summary>The colors of a team, in the order of the numbers that the game keeps.</summary>
        internal static readonly (string Name, string Color)[] Colors =
        {
            ("Navy blue", "1f2f56"), ("Royal blue", "2b5fc0"), ("Sky blue", "6bb3e0"), ("Teal", "1d8a8a"), ("Green", "2c7a3f"), ("Gold", "e0a81e"),
            ("Orange", "e0702a"), ("Red", "c4302b"), ("Maroon", "7a2338"), ("Purple", "5f3a93"), ("Black", "22242a"), ("White", "e8eaee"),
        };

        /// <summary>The picture after a number of finished steps. Each kind has one for every stage.</summary>
        internal static string PhotoOf(string kind, int finished) => "photo/giant-" + kind + "-" + Text(finished);

        /// <summary>One line for the profile.</summary>
        public static string Summary(GiantsView giants)
        {
            int mine = giants.Kinds.FindAll(kind => kind.Mine != null).Count;
            return mine == 0 ? "An island, a space company, a team, or a new part of a city" : Words.Count(mine, "project") + " worth " + Words.Short(giants.Worth);
        }

        // ---- All of them ------------------------------------------------------------------------------------

        public async Task AddGiantsAsync(Page page)
        {
            page.Title = "Giant projects";
            GiantsView giants = await _kit.Game.GetGiantsAsync();
            if (!giants.Exist)
            {
                page.Text("none", "Nobody builds anything like that in this world.");
                return;
            }
            page.Subtitle = Words.Money(giants.Cash) + " in the bank";
            List<GiantKindView> mine = giants.Kinds.FindAll(kind => kind.Mine != null), others = giants.Kinds.FindAll(kind => kind.Mine == null);
            if (mine.Count > 0)
            {
                page.Add("sums", new FiguresItem().Add("Yours are worth", Words.Short(giants.Worth)).Add("The work, a month", Words.Short(giants.Monthly)).Add(giants.YearlyProfit < Money.Zero ? "They cost, a year" : "They earn, a year", Words.Short(Words.Size(giants.YearlyProfit))));
                page.Heading("Yours");
                foreach (GiantKindView kind in mine)
                {
                    GiantView own = kind.Mine!;
                    page.Add("own " + kind.Id, new ListingItem
                    {
                        Photo = PhotoOf(kind.Id, own.Finished), IsTall = true, Tag = own.Trouble.Length > 0 ? "Needs you" : own.IsShort ? "No money" : own.IsPaused ? "Paused" : "", Price = own.Name, Facts = kind.Name + "\n" + StateOf(own), Place = PlaceOf(own),
                        Tap = _kit.Go("Open", "Open " + own.Name, "giant:" + Text(own.Number)),
                    });
                }
            }
            if (others.Count == 0) return;
            page.Heading(mine.Count > 0 ? "You could also begin" : "What you could begin");
            page.Text("about", "Each of these takes years and is paid month by month. You can stop after every step and keep what stands.");
            foreach (GiantKindView kind in others)
            {
                page.Add("kind " + kind.Id, new ListingItem
                {
                    Photo = PhotoOf(kind.Id, kind.Steps.Count), IsTall = true, Price = kind.Name, Facts = (kind.IsTeam ? "First step from " : "First step ") + Words.Short(kind.First) + (kind.IsTeam ? ", all of it from " : ", all of it ") + Words.Short(kind.All) + "\n" + Words.Count(kind.Steps.Count, "step") + " over about " + Words.Count(Years(kind.Months), "year"), Place = kind.About,
                    Tap = _kit.Go("Plan it", "Plan " + LowerFirst(kind.Name), "giantstart:" + kind.Id),
                });
            }
        }

        private static string PlaceOf(GiantView own) => own.Kind == "island" ? "In the sea off " + own.Place : own.Kind == "space" ? "Takes off from " + own.Place : own.Place;

        /// <summary>What goes on there now, in a few words.</summary>
        internal static string StateOf(GiantView own)
        {
            if (!own.IsBuilding) return own.Team is TeamView team && team.Week >= 0 ? RecordOf(team) + " this season" : own.IsFinished ? "All of it stands" : "Next: " + LowerFirst(own.Now!.Name);
            return own.Now!.Name + ", " + Words.Percent(own.Done, "0") + " done";
        }

        // ---- Planning a new one -----------------------------------------------------------------------------

        public async Task AddStartAsync(Page page, string about)
        {
            bool fresh = _about != "start " + about;
            if (fresh)
            {
                (_about, _named, _city, _sport) = ("start " + about, false, "", "");
                (_plan, _color, _second) = (0, 1, 11);
            }
            GiantStartView? start = await _kit.Game.GetGiantStartAsync(about, _city, _sport);
            if (start == null)
            {
                page.Title = "Not found";
                page.Text("gone", "There is nothing by this name to build.");
                return;
            }
            GiantKindView kind = start.Kind;
            page.Title = kind.Name;
            if (kind.Mine is GiantView own)
            {
                page.Text("have", "You already have one: " + own.Name + ". You can begin another one after you sell it.", Tone.Normal);
                page.Actions("open", _kit.Go("Open " + own.Name, "Open " + own.Name, "giant:" + Text(own.Number), ButtonStyle.Main));
                return;
            }
            string usual = kind.IsTeam ? TeamName(start) : kind.FirstName;
            if (!_named) _name = usual;
            _plan = Math.Min(_plan, start.Plans.Count - 1);
            page.Add("photo", new PhotoItem { Name = PhotoOf(kind.Id, kind.Steps.Count), Shows = kind.Name + ", when all of it stands" });
            page.Text("about", kind.About, Tone.Normal);
            page.Add("city", new RowItem
            {
                Icon = "property", Title = kind.NeedsSea ? "In the sea off" : kind.Id == "space" ? "Takes off from" : "Where", Detail = start.City.Place, Value = "",
                Tap = _kit.Sheet("Change", "Choose another city", "giantcity:" + kind.Id),
            });
            if (kind.IsTeam)
            {
                var sports = page.Add("sports", new ChipsItem { Title = "Sport" });
                foreach (SportView sport in start.Sports)
                {
                    PageButton chip = PageButton.Do(sport.Name, sport.Name + ". A place in the league costs " + Words.Money(sport.Price), () => { _sport = sport.Id; return ""; });
                    chip.Selected = sport.Chosen;
                    sports.Choices.Add(chip);
                }
            }
            page.Add("name", new FieldItem { Label = "Name", Value = _name, Hint = usual, MostLetters = GameWorld.LongestGiantName, Typed = text => (_name, _named) = (text, true) });
            if (kind.IsTeam)
            {
                AddColors(page, "color", "Color", _color, number => _color = number);
                AddColors(page, "second", "Second color", _second, number => _second = number);
            }
            GiantStepView first = kind.Steps[0];
            page.Heading("First: " + LowerFirst(first.Name));
            page.Text("first", first.About);
            if (start.Plans.Count > 1) AddPlans(page, start.Plans, true);
            GiantPlanView plan = start.Plans[_plan];
            page.Add("costs", CostsOf(plan));
            page.Heading("And then");
            for (int i = 1; i < kind.Steps.Count; i++)
                page.Add("step " + kind.Steps[i].Id, new RowItem { Title = kind.Steps[i].Name, Detail = kind.Steps[i].About, Value = "About " + Words.Short(kind.Steps[i].Price), Note = Length(kind.Steps[i].Months), NoteTone = Tone.Quiet });
            page.Text("rules", "You pay every month from your bank account. If there is not enough in it, the work stands still until there is, and nothing is lost. Each next step begins when you say so." + (kind.IsTeam ? " Your team plays from the day its stadium opens." : ""));
            if (start.WhyNot.Length > 0) page.Text("why not", start.WhyNot, Tone.Warning);
            else if (plan.First > start.Cash) page.Text("cash", "You have " + Words.Money(start.Cash) + " in your bank account, so you need " + Words.Money(plan.First - start.Cash) + " more " + (plan.Months == 0 ? "to buy it." : "for the first month."), Tone.Warning);
            page.Footer.Add(new PageButton(plan.Months == 0 ? "Buy it for " + Words.Short(plan.Price) : "Begin for " + Words.Short(plan.First) + " a month", (plan.Months == 0 ? "Buy it for " : "Begin. The first month costs ") + Words.Money(plan.First), () => _kit.AskAsync("begin_giant", async () =>
            {
                CommandResult result = await _kit.SubmitAsync(new BeginGiant(kind.Id, _name.Trim().Length == 0 ? usual : _name, start.City.Id, _plan, start.Sport?.Id ?? "", _color, _second));
                if (!result.Accepted) return result.Message;
                _about = "";
                if ((await _kit.Game.GetGiantsAsync()).Find(kind.Id)?.Mine is GiantView begun) _kit.Nav.Swap("giant:" + Text(begun.Number));
                return result.Message;
            }), ButtonStyle.Main));
        }

        /// <summary>The name of the city and of the players, if both fit.</summary>
        private static string TeamName(GiantStartView start)
        {
            string city = start.City.Place, players = start.Sport?.FirstName ?? start.Kind.FirstName;
            int comma = city.IndexOf(',');
            if (comma > 0) city = city.Substring(0, comma);
            string both = city + " " + players;
            return both.Length <= GameWorld.LongestGiantName ? both : players;
        }

        private static void AddColors(Page page, string key, string title, int chosen, Action<int> choose)
        {
            var item = new SwatchesItem { Title = title };
            for (int i = 0; i < Colors.Length; i++)
            {
                int number = i;
                item.Choices.Add((new PageButton(Colors[i].Name, title + ": " + Colors[i].Name, () => { choose(number); return Task.FromResult(""); }) { Selected = i == chosen }, Colors[i].Color));
            }
            page.Add(key, item);
        }

        private void AddPlans(Page page, List<GiantPlanView> plans, bool first)
        {
            foreach (GiantPlanView plan in plans)
            {
                int number = plan.Number;
                page.Add("plan " + Text(number), new RowItem
                {
                    Title = plan.Name, Detail = plan.About, Value = Words.Short(plan.Price), Note = plan.Months == 0 ? "at once" : Length(plan.Months), NoteTone = Tone.Quiet, Chosen = number == _plan,
                    Tap = PageButton.Do(number == _plan ? "Chosen" : "Choose", plan.Name + " for " + Words.Money(plan.Price), () => { _plan = number; return ""; }),
                });
            }
        }

        private static FiguresItem CostsOf(GiantPlanView plan) => plan.Months == 0
            ? new FiguresItem().Add("Costs", Words.Money(plan.Price)).Add("Yours", "At once")
            : new FiguresItem().Add("A month", Words.Short(plan.First)).Add("Takes about", Length(plan.Months)).Add("In all, about", Words.Short(plan.Price));

        /// <summary>Choosing the city, the largest first.</summary>
        public async Task AddCitiesAsync(Page page, string about)
        {
            GiantStartView? start = await _kit.Game.GetGiantStartAsync(about, _city, _sport);
            page.Title = "Choose a city";
            if (start == null)
            {
                page.Text("gone", "There is nothing by this name to build.");
                return;
            }
            if (start.Kind.NeedsSea) page.Text("sea", "These cities lie at the sea.");
            foreach (GiantCityView city in start.Cities)
            {
                string id = city.Id;
                page.Add("city " + id, new RowItem { Title = city.Place, Detail = city.About, Chosen = city.Chosen, Tap = PageButton.Do(city.Chosen ? "Chosen" : "Choose", "Choose " + city.Place, () => { _city = id; _kit.Nav.CloseSheet(); return ""; }) });
            }
        }

        // ---- One of them ------------------------------------------------------------------------------------

        private async Task<(GiantsView All, GiantView? Own)> FindAsync(Page page, string about)
        {
            GiantsView giants = await _kit.Game.GetGiantsAsync();
            GiantView? own = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? giants.Find(number) : null;
            if (own == null)
            {
                page.Title = "Not yours";
                page.Text("gone", "This project is not yours any more.");
                page.Actions("all", _kit.Go("Giant projects", "See all giant projects", "giants"));
            }
            return (giants, own);
        }

        public async Task AddGiantAsync(Page page, string about)
        {
            (GiantsView giants, GiantView? found) = await FindAsync(page, about);
            if (!(found is GiantView own)) return;
            if (_about != "giant " + about) (_about, _name, _plan) = ("giant " + about, own.Name, 0);
            page.Title = own.Name;
            page.Subtitle = PlaceOf(own);
            page.Add("photo", new PhotoItem { Name = PhotoOf(own.Kind, own.Finished), Shows = own.Name + ". " + StateOf(own) });
            if (own.Trouble.Length > 0) AddTrouble(page, own);
            if (own.Kind == "district") page.Add("map", new MapItem { Scene = GiantMap.District(own, await SkyAsync(own)) });
            page.Add("sums", new FiguresItem().Add("Worth today", Words.Short(own.Worth), _kit.Term("net_worth")).Add(own.YearlyProfit < Money.Zero ? "Costs, a year" : "Earns, a year", Words.Short(Words.Size(own.YearlyProfit)), null, Words.ToneOf(own.YearlyProfit)).Add("You paid so far", Words.Short(own.Spent)));
            if (own.IsBuilding) AddWork(page, own);
            if (own.Team != null) AddTeamRow(page, own, own.Team);
            if (own.Finished > 0) AddFinished(page, own);
            if (!own.IsBuilding && own.Now is GiantStepView next) AddNext(page, own, next, giants.Cash);
            AddUses(page, giants, own);
            page.Heading("Name and sale");
            page.Add("name", new FieldItem { Label = "Name", Value = _name, Hint = own.Name, MostLetters = GameWorld.LongestGiantName, Typed = text => _name = text, Refreshes = true });
            if (_name.Trim().Length > 0 && _name.Trim() != own.Name) page.Actions("rename", _kit.Act("Use this name", "Call it " + _name.Trim(), new RenameGiant(own.Number, _name)));
            page.Add("sell", new RowItem
            {
                Title = "Sell all of it", Detail = "Brokers and lawyers keep " + Words.Percent(own.SellingFee, "0.#") + "." + (own.IsBuilding ? " A buyer pays less for what is not finished." : ""), Value = Words.Money(own.Sells),
                Tap = new PageButton("Sell", "Sell " + own.Name + " for " + Words.Money(own.Sells), () => _kit.AskAsync("sell_giant", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new SellGiant(own.Number));
                    if (result.Accepted) _kit.Nav.Swap("giants");
                    return result.Message;
                })),
            });
        }

        private async Task<Sky> SkyAsync(GiantView own)
        {
            if (!_kit.Settings.LivingSky || !((await _kit.Game.GetCityAsync(own.City))?.Quote.Sky is SkyPlace place)) return Sky.Plain;
            ClockView clock = await _kit.Game.GetClockAsync();
            return Sky.Over(place, clock.Date, clock.Hour, clock.Minute);
        }

        private void AddTrouble(Page page, GiantView own)
        {
            page.Add("trouble", new CardItem { Kind = CardKind.Alert, Title = own.Trouble, Detail = own.TroubleText + " " + (own.IsBuilding ? "The work waits for you. " : "") + "If you say nothing until " + own.AnswerBy.Words + ", your people take the last way." });
            foreach (GiantAnswerView answer in own.Answers)
            {
                var facts = new List<string> { answer.About };
                if (answer.Risk > Fix.Zero) facts.Add("Goes wrong " + Words.Percent(answer.Risk, "0") + " of the time.");
                if (answer.Months > 0) facts.Add("Takes " + Words.Count(answer.Months, "month") + " more.");
                page.Add("answer " + Text(answer.Number), new RowItem
                {
                    Title = answer.Name, Detail = string.Join(" ", facts), Value = answer.Cost == Money.Zero ? "Free" : Words.Short(Words.Size(answer.Cost)), Note = answer.Cost < Money.Zero ? "for you" : "", NoteTone = Tone.Up,
                    Tap = _kit.Act("Do it", answer.Name + (answer.Cost > Money.Zero ? " for " + Words.Money(answer.Cost) : ""), new AnswerGiant(own.Number, answer.Number)),
                });
            }
        }

        private void AddWork(Page page, GiantView own)
        {
            GiantStepView now = own.Now!;
            page.Heading("Being built: " + LowerFirst(now.Name));
            string state = own.Trouble.Length > 0 ? "The work waits for your answer." : own.IsPaused ? "You sent the workers home. Nothing costs money until you call them back."
                : own.IsShort ? "The work stands still, because a month costs " + Words.Money(own.Monthly) + " and there was not enough in your bank account. It goes on by itself when there is."
                : own.Waits > 0 ? "The work waits for " + Words.Count(own.Waits, "month") + "." : now.About;
            page.Add("work", new RowItem { Title = Words.Percent(own.Done, "0") + " done", Detail = state, Value = own.IsPaused ? "Paused" : Length(own.MonthsLeft), Note = own.IsPaused ? "" : "to go", NoteTone = Tone.Quiet, Meter = (double)own.Done.ToDecimal() });
            page.Add("work costs", new FiguresItem().Add("A month", Words.Short(own.Monthly)).Add("Paid for this step", Words.Short(own.Paid)).Add("How", own.PlanName));
            if (own.Risk.Length > 0) page.Text("risk", "You took a risk: " + LowerFirst(own.Risk) + ". You will hear how it turns out.", Tone.Warning);
            page.Actions("pause", own.IsPaused ? _kit.Act("Call the workers back", "Go on with the work", new PauseGiant(own.Number, false), ButtonStyle.Main) : _kit.Act("Pause the work", "Send the workers home until you call them back", new PauseGiant(own.Number, true)));
        }

        private static void AddFinished(Page page, GiantView own)
        {
            page.Heading("What stands");
            foreach (GiantStepView step in own.Steps)
            {
                if (!step.IsDone) continue;
                bool earns = step.Profit >= Money.Zero, runs = step.Sales != Money.Zero || step.Keep != Money.Zero;
                page.Add("part " + step.Id, new RowItem
                {
                    Title = step.Name, Detail = (step.Months == 0 ? "Yours since " : step.Plan + ". Since ") + step.Opened.Words + ", for " + Words.Short(step.Paid), Value = Words.Short(step.Worth),
                    Note = !runs ? "" : (earns ? "earns " : "costs ") + Words.Short(Words.Size(step.Profit)) + " a year", NoteTone = earns ? Tone.Up : Tone.Down,
                });
            }
            if (own.Earned == Money.Zero && own.Team != null) return;
            page.Text("earned", own.Earned == Money.Zero ? "New places fill up over their first years, and do worse while the economy does." : "So far it has " + (own.Earned < Money.Zero ? "cost " : "brought you ") + Words.Short(Words.Size(own.Earned)) + " after running costs. Last month it " + (own.LastProfit < Money.Zero ? "cost " : "brought ") + Words.Short(Words.Size(own.LastProfit)) + ".");
        }

        private void AddNext(Page page, GiantView own, GiantStepView next, Money cash)
        {
            page.Heading("Next: " + LowerFirst(next.Name));
            page.Text("next", next.About);
            _plan = Math.Min(_plan, own.Plans.Count - 1);
            AddPlans(page, own.Plans, false);
            GiantPlanView plan = own.Plans[_plan];
            page.Add("costs", CostsOf(plan));
            if (plan.First > cash) page.Text("cash", "You have " + Words.Money(cash) + " in your bank account, so you need " + Words.Money(plan.First - cash) + " more for the first month.", Tone.Warning);
            page.Text("wait", "There is no hurry. You can begin it whenever you want, or never.");
            page.Footer.Add(_kit.Risky("begin_giant", "Begin for " + Words.Short(plan.First) + " a month", "Begin " + LowerFirst(next.Name) + ". The first month costs " + Words.Money(plan.First), new BuildGiant(own.Number, _plan), ButtonStyle.Main));
        }

        private void AddUses(Page page, GiantsView giants, GiantView own)
        {
            if (own.RestAt.Length == 0 && own.PartyAt.Length == 0) return;
            page.Heading("Go there yourself");
            if (own.RestAt.Length > 0)
            {
                bool can = giants.Today >= giants.NextWeekOff;
                page.Add("week", new RowItem
                {
                    Title = "Take a week off", Detail = own.RestAt + ". You come back rested, and closer to your family. An employer does not pay for the week." + (can ? "" : " The next one can be from " + giants.NextWeekOff.Words + "."),
                    Tap = can ? _kit.Act("Go", "Take a week off at " + own.Name, new VisitGiant(own.Number, false)) : null,
                });
            }
            if (own.PartyAt.Length > 0)
            {
                bool can = giants.Today >= giants.NextParty;
                page.Add("party", new RowItem
                {
                    Title = "Give a party", Detail = own.PartyAt + ". Everybody who matters comes, and your reputation grows." + (can ? "" : " The next one can be from " + giants.NextParty.Words + "."), Value = Words.Short(own.Party),
                    Tap = can ? _kit.Act("Invite", "Give a party at " + own.Name + " for " + Words.Money(own.Party), new VisitGiant(own.Number, true)) : null,
                });
            }
        }

        // ---- The team ---------------------------------------------------------------------------------------

        private static string RecordOf(TeamView team) => Words.Count(team.Wins, "win") + ", " + (team.HasTies ? Words.Count(team.Ties, "tie") + ", " : "") + (team.Losses == 1 ? "1 loss" : Words.Number(team.Losses) + " losses");

        private static string SeasonOf(TeamView team) => !team.Plays ? "It begins to play when its stadium stands."
            : team.Round > 0 ? "In the playoffs, with " + Words.Count(team.Left, "team") + " left"
            : team.Week >= 0 ? RecordOf(team) + ". Number " + Words.Number(team.Place) + " of " + Words.Number(team.Teams)
            : "The next season begins in " + Month(team.StartMonth);

        private void AddTeamRow(Page page, GiantView own, TeamView team) => page.Add("team", new RowItem
        {
            Icon = "giants", Title = "The team", Detail = SeasonOf(team) + (team.Titles > 0 ? ". " + Words.Count(team.Titles, "title") + " won" : ""), Value = team.SportName,
            Tap = _kit.Go("Open", "Open the team, its season and its money", "giantteam:" + Text(own.Number)),
        });

        public async Task AddTeamAsync(Page page, string about)
        {
            (_, GiantView? found) = await FindAsync(page, about);
            if (!(found is GiantView own)) return;
            if (!(own.Team is TeamView team))
            {
                page.Title = own.Name;
                page.Text("none", "No team plays here.");
                return;
            }
            page.Title = own.Name;
            page.Subtitle = team.SportName + ", " + own.Place;
            page.Text("season", SeasonOf(team) + (team.Plays && team.Week >= 0 && team.Round == 0 ? ", after week " + Words.Number(team.Week) + " of " + Words.Number(team.Weeks) : "") + ".", Tone.Normal);
            if (team.Last.Length > 0) page.Text("last", team.Last);
            page.Add("sums", new FiguresItem().Add("Strength", Words.Whole(team.Strength) + " of 100").Add("Fans", Words.Whole(team.Fans) + " of 100").Add("Seats sold", Words.Percent(team.Seats, "0")).Add("Titles", Words.Number(team.Titles)));
            if (team.Lot >= 0) page.Actions("map", _kit.Go("The stadium on the map", "Show the stadium in " + team.Town, "stadium:" + Text(team.Lot)));

            page.Heading("What the players may cost");
            page.Text("pay about", "Better players win more games, and winning brings fans. It takes some months until a team is as good as its pay.");
            for (int i = 0; i < team.Pay.Count; i++)
            {
                TeamLevelView level = team.Pay[i];
                page.Add("pay " + Text(i), new RowItem
                {
                    Title = PayNames[i], Detail = "About " + Words.Whole(level.Strength) + " of 100 in strength", Value = Words.Short(level.Money), Note = "a year", NoteTone = Tone.Quiet, Chosen = level.Chosen,
                    Tap = level.Chosen ? null : _kit.Act("Choose", PayNames[i] + " for " + Words.Money(level.Money) + " a year", new RunTeam(own.Number, i, ChosenOf(team.Prices))),
                });
            }
            page.Heading("What a ticket costs");
            page.Text("tickets about", team.Plays ? "With the fans you have now. Dear tickets bring more money and fewer fans." : "Tickets are sold once the stadium stands. Dear tickets bring more money and fewer fans.");
            for (int i = 0; i < team.Prices.Count; i++)
            {
                TeamLevelView level = team.Prices[i];
                page.Add("tickets " + Text(i), new RowItem
                {
                    Title = TicketNames[i], Detail = Words.Percent(level.Seats, "0") + " of the seats sold", Value = Words.Short(level.Money), Note = "a year", NoteTone = Tone.Quiet, Chosen = level.Chosen,
                    Tap = level.Chosen ? null : _kit.Act("Choose", TicketNames[i] + " tickets", new RunTeam(own.Number, ChosenOf(team.Pay), i)),
                });
            }
            page.Heading("Money in a year");
            page.Add("money", new FiguresItem().Add("Television", Words.Short(team.Television)).Add("Tickets", Words.Short(team.Tickets)).Add("Fan shirts and food", Words.Short(team.FanSales)).Add("Players", "-" + Words.Short(team.Payroll)).Add("Everybody else", "-" + Words.Short(team.Staff)).Add(own.YearlyProfit < Money.Zero ? "You lose" : "You earn", Words.Short(Words.Size(own.YearlyProfit)), null, Words.ToneOf(own.YearlyProfit)));

            if (team.Table.Count > 0)
            {
                page.Heading(team.Week >= 0 ? "The league now" : "The league last season");
                var table = page.Add("table", new TableItem { Columns = Columns(team, false), SpokenColumns = Columns(team, true) });
                foreach (LeagueLine line in team.Table)
                {
                    var values = new List<string> { Words.Number(line.Wins) };
                    if (team.HasTies) values.Add(Words.Number(line.Ties));
                    values.Add(Words.Number(line.Losses));
                    table.Add(Words.Number(line.Place) + ". " + line.Name, values, line.IsOwn);
                }
            }
            if (team.Seasons.Count == 0) return;
            page.Heading("Past seasons");
            foreach (SeasonResult season in team.Seasons)
                page.Add("year " + Text(season.Year), new RowItem { Icon = season.Title ? "medal" : "", Title = Text(season.Year) + (season.Title ? ", champions" : ""), Detail = Words.Count(season.Wins, "win") + ", " + Words.Number(season.Losses) + (season.Losses == 1 ? " loss" : " losses"), Value = "Number " + Words.Number(season.Place) });
        }

        private static readonly string[] PayNames = { "Young and hungry", "A usual team", "A strong team", "Only stars" }, TicketNames = { "Cheap", "Usual", "Dear", "For the rich" };

        private static int ChosenOf(List<TeamLevelView> levels) => Math.Max(0, levels.FindIndex(level => level.Chosen));

        private static List<string> Columns(TeamView team, bool spoken)
        {
            var all = new List<string> { spoken ? "Wins" : "W" };
            if (team.HasTies) all.Add(spoken ? "Ties" : "T");
            all.Add(spoken ? "Losses" : "L");
            return all;
        }

        private static string Month(int month) => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);

        // ---- Words ------------------------------------------------------------------------------------------

        private static int Years(int months) => Math.Max(1, (months + 6) / 12);

        /// <summary>Such as "3 years" or "2 years, 5 months".</summary>
        internal static string Length(int months)
        {
            if (months < 12) return Words.Count(months, "month");
            return Words.Count(months / 12, "year") + (months % 12 == 0 ? "" : ", " + Words.Count(months % 12, "month"));
        }

        private static string LowerFirst(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    }
}
