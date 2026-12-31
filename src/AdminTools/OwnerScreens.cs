using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.AdminTools
{
    /// <summary>
    /// The owner's menu. It only exists in test builds. Every button leads to the same page, which says what will happen
    /// and asks for a reason, and every action goes into the world's log.
    /// </summary>
    public sealed class OwnerScreens : ExtraScreens
    {
        private const int CompaniesShown = 25, LinesShown = 60;

        private static readonly OwnerReason[] Reasons = { OwnerReason.Stability, OwnerReason.Protection, OwnerReason.RulesBroken, OwnerReason.Exploit, OwnerReason.Correction, OwnerReason.Test };

        private readonly WorldSnapshots _snapshots;
        private readonly SortedDictionary<string, string> _typed = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private string _about = "", _search = "", _region = "";

        // What the open question is about: either an action, or a copy of the world to go back to.
        private Command? _action;
        private string _copy = "", _question = "";
        private OwnerReason _reason;

        private ScreenKit _kit = null!;
        private Page _page = null!;

        /// <param name="folder">Where copies of the world are kept.</param>
        public OwnerScreens(string folder) { _snapshots = new WorldSnapshots(folder); }

        internal override string Name => "owner";
        internal override string Title => "Owner's menu";
        internal override string Detail => "Only in test builds";

        private GameWorld World => _kit.Game.World;
        private CultureInfo Plain => CultureInfo.InvariantCulture;

        internal override void Reset()
        {
            _typed.Clear();
            _about = _search = _region = _copy = _question = "";
            _action = null;
            _reason = default;
        }

        internal override Task<bool> AddAsync(ScreenKit kit, Page page, string name, string about)
        {
            _kit = kit;
            _page = page;
            if (name != "ownerdo" && _about != name + ":" + about)
            {
                _about = name + ":" + about;
                _typed.Clear();
            }
            switch (name)
            {
                case "owner": AddMenu(); break;
                case "ownerbank": AddBank(); break;
                case "ownerevents": AddEvents(); break;
                case "ownergood": AddGood(about); break;
                case "ownerevent": AddEvent(about); break;
                case "ownertaxes": AddTaxes(); break;
                case "ownertax": AddTax(about); break;
                case "ownercompanies": AddCompanies(); break;
                case "ownercompany": AddCompany(about); break;
                case "ownerlaunch": AddLaunch(about); break;
                case "ownerbanks": AddBanks(); break;
                case "owneronebank": AddOneBank(about); break;
                case "ownercharter": AddCharter(about); break;
                case "ownerpeople": AddPeople(); break;
                case "ownerperson": AddPerson(about); break;
                case "ownerlend": AddLend(about); break;
                case "ownerback": AddCopies(); break;
                case "ownerlog": AddLog(); break;
                case "ownerdo": AddQuestion(); break;
                default: return Task.FromResult(false);
            }
            return Task.FromResult(true);
        }

        // ---- Pieces -----------------------------------------------------------------------------------------

        private void Open(string key, string title, string detail, string place, string value = "") => _page.Row(key, title, detail, value, _kit.Go("Open", "Open " + title, place));

        private void Field(string key, string label, string start, bool numeric = true, int letters = 16)
        {
            if (!_typed.ContainsKey(key)) _typed[key] = start;
            _page.Add(key, new FieldItem { Label = label, Value = _typed[key], Hint = numeric ? "0" : "", Numeric = numeric, MostLetters = letters, Typed = text => _typed[key] = text });
        }

        private bool TryPercent(string key, out Fix share)
        {
            share = default;
            return decimal.TryParse(_typed[key].Replace("%", "").Trim(), NumberStyles.Number, Plain, out decimal typed) && Math.Abs(typed) <= 1_000 && Fix.TryFromDecimal(typed / 100, out share);
        }

        private const string NoNumber = "Type a number first.";

        private PageButton Ask(string label, string spoken, Command action, ButtonStyle style = ButtonStyle.Second) => Ask(label, spoken, () => (action, ""), style);

        /// <summary>Leads to the question. Nothing happens before that is answered.</summary>
        private PageButton Ask(string label, string spoken, Func<(Command? Action, string Problem)> make, ButtonStyle style = ButtonStyle.Second) => PageButton.Do(label, spoken, () =>
        {
            (Command? action, string problem) = make();
            if (action == null) return problem;
            _action = action;
            _copy = "";
            _question = OwnerLog.Describe(World, action);
            _reason = default;
            _kit.Nav.Open("ownerdo");
            return "";
        }, style);

        private void Switch(string key, string title, string detail, bool on, Command action) =>
            _page.Add(key, new ToggleItem { Title = title, Detail = detail, On = on, Tap = Ask(title, title + (on ? ", on" : ", off"), action) });

        private Func<(Command?, string)> FromPercent(string key, Func<Fix, Command> make) => () => TryPercent(key, out Fix share) ? (make(share), "") : ((Command?)null, NoNumber);

        // ---- The question -----------------------------------------------------------------------------------

        private void AddQuestion()
        {
            _page.Title = "Do this?";
            if (_action == null && _copy.Length == 0)
            {
                _page.Text("nothing", "There is nothing to decide.");
                return;
            }
            bool heavy = _action == null || GameWorld.IsHeavy(_action);
            _page.Text("what", _question, Tone.Normal);
            if (heavy) _page.Text("heavy", _action == null ? "The world as it is now is kept too, so you can come back to it." : "This changes a lot. It can be used once in a game day. A copy of the world is kept first, so you can go back.", Tone.Warning);
            _page.Heading("Why?");
            foreach (OwnerReason reason in Reasons)
            {
                OwnerReason target = reason;
                string name = OwnerLog.ReasonName(reason);
                _page.Add("reason " + (int)reason, new RowItem { Title = name, Chosen = _reason == reason, Tap = PageButton.Do("Choose", "Reason: " + name, () => { _reason = target; return ""; }) });
            }
            _page.Text("logged", "Your reason goes into the log. The log cannot be changed.");
            _page.Footer.Add(PageButton.Do("Cancel", "Do nothing", () => { _action = null; _copy = ""; _kit.Nav.CloseSheet(); return ""; }));
            _page.Footer.Add(PageButton.Do("Do it", "Do it: " + _question, Do, ButtonStyle.Main));
        }

        private string Do()
        {
            if (_reason == default) return "Choose a reason first.";
            GameSession session = _kit.Session;
            if (_action == null)
            {
                string back = _snapshots.GoBack(session, _copy, _reason);
                _copy = "";
                _kit.Nav.CloseAllSheets();
                return back;
            }
            if (GameWorld.IsHeavy(_action))
            {
                string problem = _snapshots.Take(session, _action.Kind.Replace('_', ' '));
                if (problem.Length > 0) return problem;
            }
            CommandResult result = new AdminConsole(_kit.Game).Do(_reason, _action);
            session.Save();
            if (!result.Accepted) return result.Message;
            _action = null;
            _typed.Clear();
            _kit.Nav.CloseAllSheets();
            return result.Message;
        }

        // ---- Menu and log -----------------------------------------------------------------------------------

        private void AddMenu()
        {
            _page.Title = Title;
            _page.Subtitle = Detail;
            _page.Text("about", "Here you run the world by hand. Every step goes through the rules of the game, so money is never made up or lost, and every step is written down.", Tone.Normal);
            Open("bank", "Central Bank", World.Macro.AutomaticPolicy ? "The game sets the base rate" : "You set the base rate", "ownerbank", Words.Percent(World.Macro.BaseRate, "0.00"));
            Open("money", "Give or lend money", "To yourself, from the Central Bank", "ownerperson:" + World.Player.Value.ToString(Plain));
            Open("events", "Events", "Booms, slumps, cost shocks and trouble at makers", "ownerevents");
            Open("taxes", "Taxes", "Every tax rate", "ownertaxes");
            if (World.HasMarket) Open("companies", "Companies", "Rescue, court, close, delist, rename, launches", "ownercompanies");
            if (World.HasBanks) Open("banks", "Banks", "Rules, charters, exams, rescues", "ownerbanks");
            Open("people", "People and accounts", "Freeze, suspend, credit scores, loans, rights", "ownerpeople");
            Open("back", "Go back in time", "Copies of the world", "ownerback");
            Open("log", "Log", "Everything done in this menu", "ownerlog", Words.Number(OwnerLog.Read(World).Count));
        }

        private void AddLog()
        {
            _page.Title = "Log";
            List<OwnerEntry> all = OwnerLog.Read(World);
            if (all.Count == 0) _page.Text("none", "Nothing has been done here yet.");
            for (int i = 0; i < Math.Min(LinesShown, all.Count); i++)
            {
                OwnerEntry e = all[i];
                _page.Add("line " + (all.Count - i), new RowItem { Title = e.Text, Detail = e.Date.Words + ", " + e.Hour.ToString("00", Plain) + ":00\n" + e.Reason, Note = e.Done ? "" : "Refused by the rules", NoteTone = Tone.Warning });
            }
            if (all.Count > LinesShown) _page.Text("more", "Save the log to see the " + (all.Count - LinesShown) + " older lines too.");
            if (all.Count > 0) _page.Actions("save", PageButton.Do("Save to Files", "Save the whole log to the Files app", () => _kit.Session.SaveText("Owner log.txt", OwnerLog.Export(World))));
        }

        private void AddCopies()
        {
            _page.Title = "Go back in time";
            _page.Text("about", "The whole world is kept before every heavy step, up to " + WorldSnapshots.Kept + " times for each run. Going back undoes everything that happened since, for you too. The log says so.", Tone.Normal);
            _page.Actions("keep", PageButton.Do("Keep a copy now", "Keep a copy of the world as it is now", () =>
            {
                string problem = _snapshots.Take(_kit.Session, "by hand");
                return problem.Length > 0 ? problem : "The world of " + World.Today.Words + " is kept.";
            }));
            List<SnapshotInfo> copies = _snapshots.List(_kit.Session.RunId);
            foreach (SnapshotInfo copy in copies)
            {
                SnapshotInfo target = copy;
                _page.Row("copy " + copy.File, copy.Date.Words, copy.Why == "by hand" ? "Kept by hand" : copy.Why == "before going back" ? "Before you went back" : "Before: " + copy.Why, Words.Short(copy.NetWorth), PageButton.Do("Open", "Go to " + copy.Date.Words, () =>
                {
                    _action = null;
                    _copy = target.File;
                    _question = "Go from " + World.Today.Words + " to " + target.Date.Words + ". You had " + Words.Short(target.NetWorth) + " then.";
                    _reason = default;
                    _kit.Nav.Open("ownerdo");
                    return "";
                }));
            }
            if (copies.Count == 0) _page.Text("none", "No copies yet.");
        }

        // ---- Central Bank -----------------------------------------------------------------------------------

        private void AddBank()
        {
            _page.Title = "Central Bank";
            Reserve bank = World.Reserve;
            bool auto = World.Macro.AutomaticPolicy;
            _page.Add("rate-now", new HeroItem { Label = "Base rate", Value = Words.Percent(World.Macro.BaseRate, "0.00"), Note = "The game's rule would aim for " + Words.Percent(Fix.Max(Fix.Zero, World.Macro.WantedRate), "0.00") });
            Switch("auto-rate", "The game sets the rate", auto ? "It decides every few weeks. A rate you set can move again then." : "The rate stays until you change it.", auto, new SetRatePolicy(!auto));
            Field("rate", "New base rate in percent", Number(World.Macro.BaseRate));
            _page.Actions("rate-do", Ask("Set the rate", "Set the base rate", FromPercent("rate", rate => new SetBaseRate(rate)), ButtonStyle.Main));

            _page.Heading("Bonds and new money");
            _page.Add("bonds", new FiguresItem().Add("Bonds it holds", Words.Short(bank.Bonds)).Add("Goal beyond the usual", Words.Percent(bank.Goal, "0")).Add("Money it has made", Words.Short(World.MoneySupply)).Add("Losses", Words.Short(bank.Losses)));
            Switch("auto-bonds", "The game decides about bonds", "It also lends to large companies by itself in hard times.", bank.Automatic, new SetBondGoal(bank.Goal, !bank.Automatic));
            Field("goal", "Bonds beyond the usual, in percent of a year's output", Number(bank.Goal));
            _page.Actions("goal-do", Ask("Set the goal", "Set the goal for bonds", FromPercent("goal", goal => new SetBondGoal(goal, false))));

            _page.Heading("Loans");
            foreach (ReserveLoan loan in bank.Loans) _page.Row("loan " + loan.Number, loan.Name, Words.Short(loan.Left) + " at " + Words.Percent(loan.Rate) + ", since " + loan.Began.Words, "", Ask("Call back", "Call back the loan of " + loan.Name, new CallLoan(loan.Number)));
            if (bank.Loans.Count == 0) _page.Text("no-loans", "Nobody owes it money.");
            _page.Text("lend", "To lend by hand, open a company or a person in this menu.");
        }

        private static string Number(Fix share) => (share.ToDecimal() * 100).ToString("0.##", CultureInfo.InvariantCulture);

        // ---- Events -----------------------------------------------------------------------------------------

        private void AddEvents()
        {
            _page.Title = "Events";
            _page.Text("about", "The effect arrives over the next months. Use a minus sign for a fall. The largest is 20 percent.");
            Field("size", "Size in percent", "3");
            _page.Actions("do", Ask("Spending", "Change how much people and companies spend", FromPercent("size", size => new TriggerMacroShock(MacroShockKind.Demand, size))), Ask("Costs", "Change what things cost to make", FromPercent("size", size => new TriggerMacroShock(MacroShockKind.Supply, size))));
            if (World.HasWorldEvents)
            {
                _page.Heading("Start an event");
                foreach (EventSettings kind in World.EventKinds) Open("event " + kind.Id, kind.Title, kind.Effects[0], "ownerevent:" + kind.Id);
            }
            if (!World.HasGoods) return;
            _page.Heading("Stop the makers of a good");
            foreach (GoodSettings good in World.Goods.Settings.Goods) Open("good " + good.Id, good.Name, "", "ownergood:" + good.Id);
        }

        private void AddEvent(string id)
        {
            EventSettings? kind = World.EventKind(id);
            _page.Title = kind == null ? "Event" : kind.Title;
            if (kind == null)
            {
                _page.Text("gone", "There is no such event.");
                return;
            }
            for (int i = 0; i < kind.Effects.Count; i++) _page.Text("effect " + i, kind.Effects[i]);
            if (!_typed.ContainsKey("place")) _typed["place"] = "";
            var places = new List<(string Id, string Name)>();
            foreach (Sector sector in kind.Sectors) places.Add((((int)sector).ToString(Plain), Words.SectorName(sector)));
            if (kind.InCity && World.HasEstate) foreach (City city in World.Settings.Map!.Cities.GetRange(0, World.Settings.Map.HomeCities)) places.Add((city.Id, city.Name));
            if (places.Count > 0)
            {
                _page.Heading("Where");
                var chips = _page.Add("places", new ChipsItem());
                places.Insert(0, ("", "Anywhere"));
                foreach ((string place, string name) in places)
                {
                    PageButton chip = PageButton.Do(name, "Where: " + name, () => { _typed["place"] = place; return ""; });
                    chip.Selected = _typed["place"] == place;
                    chips.Choices.Add(chip);
                }
            }
            if (kind.Signs != null) _page.Text("signs-about", "Warning signs last some weeks, and it may still come to nothing.");
            if (kind.Signs != null) _page.Actions("do", Ask("Happens today", "Make it happen today", () => (new StartEvent(id, _typed["place"], true), ""), ButtonStyle.Main), Ask("Warning signs", "Start with warning signs", () => (new StartEvent(id, _typed["place"], false), "")));
            else _page.Actions("do", Ask("Happens today", "Make it happen today", () => (new StartEvent(id, _typed["place"], true), ""), ButtonStyle.Main));
        }

        private void AddGood(string id)
        {
            int good = World.Goods.Settings.Find(id);
            _page.Title = good < 0 ? "Good" : World.Goods.Settings.Goods[good].Name;
            if (good < 0)
            {
                _page.Text("gone", "There is no such good.");
                return;
            }
            if (_region.Length == 0) _region = World.Goods.Settings.Regions[0].Id;
            _page.Heading("Where");
            var regions = _page.Add("regions", new ChipsItem());
            foreach (RegionSettings region in World.Goods.Settings.Regions)
            {
                string target = region.Id;
                PageButton chip = PageButton.Do(region.Name, "In " + region.Name, () => { _region = target; return ""; });
                chip.Selected = _region == target;
                regions.Choices.Add(chip);
            }
            Field("share", "Part of the makers that stops, in percent (0 to 90)", "50");
            Field("days", "For how many days (1 to 180)", "60");
            _page.Actions("do", Ask("Stop them", "Stop these makers", () => TryPercent("share", out Fix share) && int.TryParse(_typed["days"].Trim(), NumberStyles.None, Plain, out int days) ? (new StopMakers(id, _region, share, days), "") : ((Command?)null, NoNumber), ButtonStyle.Main),
                Ask("Let them work", "Let these makers work again", new StopMakers(id, _region, Fix.Zero, 1)));
        }

        // ---- Taxes ------------------------------------------------------------------------------------------

        private void AddTaxes()
        {
            _page.Title = "Taxes";
            _page.Text("about", "A new rate covers the whole year in which you set it.");
            TaxRules rules = World.Taxes.Rules;
            foreach (TaxRateKind kind in (TaxRateKind[])Enum.GetValues(typeof(TaxRateKind)))
            {
                for (int i = 0; rules.HasRate(kind, i); i++) _page.Row("tax " + (int)kind + " " + i, TaxName(kind, i), "", Words.Percent(rules.GetRate(kind, i), "0.0#"), _kit.Sheet("Change", "Change the " + TaxName(kind, i), "ownertax:" + (int)kind + ":" + i));
            }
        }

        private static string TaxName(TaxRateKind kind, int bracket)
        {
            string name = GameWorld.TaxName(kind, bracket).TrimEnd(',');
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        private void AddTax(string about)
        {
            string[] parts = about.Split(':');
            var kind = (TaxRateKind)int.Parse(parts[0], Plain);
            int bracket = int.Parse(parts[1], Plain);
            _page.Title = TaxName(kind, bracket);
            Field("rate", "New rate in percent", Number(World.Taxes.Rules.GetRate(kind, bracket)));
            _page.Footer.Add(Ask("Set the rate", "Set the " + TaxName(kind, bracket), FromPercent("rate", rate => new SetTaxRate(kind, bracket, rate)), ButtonStyle.Main));
        }

        // ---- Companies --------------------------------------------------------------------------------------

        private void AddCompanies()
        {
            _page.Title = "Companies";
            Reserve bank = World.Reserve;
            Switch("approval", "New companies need your yes", bank.ApprovesLaunches ? "They keep taking bids until you decide." : "They join the stock market by themselves.", bank.ApprovesLaunches, new SetLaunchApproval(!bank.ApprovesLaunches));
            foreach (Launch launch in World.Launches) _page.Row("launch " + launch.Number, launch.Settings.Name, "Takes bids until " + launch.Closes.Words, bank.ApprovesLaunches ? bank.HasApproved(launch.Number) ? "Allowed" : "Waits for you" : "", _kit.Sheet("Decide", "Decide about " + launch.Settings.Name, "ownerlaunch:" + launch.Number));
            _page.Heading("On the exchange, the weakest first");
            _page.Add("search", new FieldItem { Hint = "Find a company", Value = _search, Typed = text => _search = text, Refreshes = true });
            var found = new List<Company>();
            foreach (Company company in World.Companies.Companies)
            {
                if (company.Settings.Name.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) found.Add(company);
            }
            found.Sort((a, b) => a.Rating != b.Rating ? b.Rating.CompareTo(a.Rating) : string.CompareOrdinal(a.Settings.Name, b.Settings.Name));
            for (int i = 0; i < Math.Min(CompaniesShown, found.Count); i++) Open("company " + found[i].Settings.Id, found[i].Settings.Name, "Rating " + Words.RatingName(found[i].Rating) + ", owes " + Words.Short(found[i].AllDebt), "ownercompany:" + found[i].Settings.Id);
            if (found.Count > CompaniesShown) _page.Text("more", "And " + (found.Count - CompaniesShown) + " more. Type a name to find them.");
        }

        private void AddLaunch(string about)
        {
            Launch? launch = null;
            foreach (Launch item in World.Launches) if (item.Number.ToString(Plain) == about) launch = item;
            _page.Title = launch == null ? "Launch" : launch.Settings.Name;
            if (launch == null)
            {
                _page.Text("gone", "This company takes no more bids.");
                return;
            }
            _page.Text("about", launch.Settings.Business, Tone.Normal);
            _page.Footer.Add(Ask("Refuse", "Refuse the launch of " + launch.Settings.Name, new DecideLaunch(launch.Number, false)));
            _page.Footer.Add(Ask("Allow", "Allow the launch of " + launch.Settings.Name, new DecideLaunch(launch.Number, true), ButtonStyle.Main));
        }

        private void AddCompany(string id)
        {
            Company? company = World.Companies.Find(id);
            _page.Title = company == null ? "Company" : company.Settings.Name;
            if (company == null)
            {
                _page.Text("gone", "It is not on the exchange any more.");
                return;
            }
            _page.Add("figures", new FiguresItem().Add("Rating", Words.RatingName(company.Rating)).Add("Debt", Words.Short(company.Debt)).Add("Owed to the Central Bank", Words.Short(company.Emergency)).Add("Worth", Words.Short(Sim.Markets.Exchange.Cost(World.Exchange.Listings[company.Listing].Last, company.Shares))));
            _page.Actions("see", _kit.Go("See its page", "Open " + company.Settings.Name, "company:" + id, ButtonStyle.Quiet));
            _page.Heading("What happens to it");
            foreach ((CompanyStep step, string title, string means) in new[]
            {
                (CompanyStep.Rescue, "Rescue it", "The Central Bank lends and buys new shares. Old shareholders keep little."), (CompanyStep.Reorganize, "Send it to court", "Its debt is cut and lenders get most of it."),
                (CompanyStep.Close, "Close it", "Everything is sold, workers leave, lenders are paid in order."), (CompanyStep.Delist, "Take it off the exchange", "Shareholders get the last price."),
            })
                _page.Row("step " + (int)step, title, means, "", Ask("Choose", title + ": " + company.Settings.Name, new DecideCompany(id, step)));

            _page.Heading("Loan from the Central Bank");
            AddLoanFields(BorrowerKind.Company, company.Listing, -1, company.Debt * Fix.Ratio(20, 100), World.CompanyLoanRate);
            AddCreditStop(BorrowerKind.Company, company.Listing);

            _page.Heading("Name");
            Field("name", "Name", company.Settings.Name, false, RenameCompany.LongestName);
            Field("ticker", "Ticker", company.Settings.Ticker, false, 5);
            _page.Actions("rename", Ask("Rename", "Rename " + company.Settings.Name, () => (new RenameCompany(id, _typed["name"], _typed["ticker"]), "")));
        }

        // ---- Banks ------------------------------------------------------------------------------------------

        private void AddBanks()
        {
            _page.Title = "Banks";
            BankRules rules = World.Banks.Rules;
            foreach (BankApplication item in World.Banks.Applications)
                _page.Row("charter " + item.Number, item.Name, World.Actors.NameOf(item.Person) + (item.Ask == BankAsk.Open ? " wants to open it" : item.Ask == BankAsk.Buy ? " wants to buy it" : " wants it to be larger"), item.WaitsForMoney ? "Waits for money" : "Until " + item.Answer.Words, _kit.Sheet("Decide", "Decide about " + item.Name, "ownercharter:" + item.Number));
            _page.Heading("Rules");
            Field("lowest", "Lowest capital, in percent", Number(rules.Lowest));
            Field("buffer", "Buffer on top, in percent", Number(rules.Buffer));
            Field("reserves", "Cash for savings, in percent", Number(rules.Reserves));
            Field("insured", "Savings insured up to, in dollars", (rules.InsuredLimit.Cents / 100).ToString(Plain));
            (Command?, string) Rules(bool automatic) => TryPercent("lowest", out Fix lowest) && TryPercent("buffer", out Fix buffer) && TryPercent("reserves", out Fix reserves) && Words.TryMoney(_typed["insured"], out Money insured) ? (new SetBankRules(lowest, buffer, reserves, insured, automatic), "") : ((Command?)null, NoNumber);
            _page.Actions("rules-do", Ask("Set the rules", "Set the rules for banks", () => Rules(false), ButtonStyle.Main), Ask("Set, buffer moves", "Set the rules, and let the game move the buffer", () => Rules(true)));
            _page.Text("rules-mean", rules.Automatic ? "The game moves the buffer: higher in good years, lower in a recession." : "The buffer stays where you set it.");
            _page.Heading("All banks, the weakest first");
            var banks = new List<Bank>(World.Banks.Banks);
            banks.Sort((a, b) => World.Banks.RatioOf(a) != World.Banks.RatioOf(b) ? World.Banks.RatioOf(a).CompareTo(World.Banks.RatioOf(b)) : a.Number.CompareTo(b.Number));
            foreach (Bank bank in banks) Open("bank " + bank.Number, bank.Name, BankScreens.StageName(bank.Stage) + ", trust " + Words.Percent(bank.Trust, "0") + ", " + Words.Short(bank.Deposits) + " in savings", "owneronebank:" + bank.Number, Words.Percent(World.Banks.RatioOf(bank)));
        }

        private void AddCharter(string about)
        {
            BankApplication? item = World.Banks.Applications.Find(other => other.Number.ToString(Plain) == about);
            _page.Title = item == null ? "Application" : item.Name;
            if (item == null)
            {
                _page.Text("gone", "This application has ended.");
                return;
            }
            Person person = World.Life.PersonOf(item.Person);
            _page.Add("figures", new FiguresItem().Add("Who", World.Actors.NameOf(item.Person)).Add("Money offered", Words.Short(item.Money)).Add("In the bank", Words.Short(World.GetAccount(person.Cash).Balance)).Add("Credit score", Words.Number(World.Life.ScoreOf(person, World.Today).Value)).Add("Points against", Words.Number(World.BankPointsOf(person))));
            _page.Footer.Add(Ask("Refuse", "Refuse the application for " + item.Name, new DecideBankApplication(item.Number, false)));
            _page.Footer.Add(Ask("Say yes", "Say yes to the application for " + item.Name, new DecideBankApplication(item.Number, true), ButtonStyle.Main));
        }

        private void AddOneBank(string about)
        {
            Bank? bank = int.TryParse(about, NumberStyles.None, Plain, out int number) ? World.Banks.Find(number) : null;
            _page.Title = bank == null ? "Bank" : bank.Name;
            if (bank == null)
            {
                _page.Text("gone", "This bank does not exist any more.");
                return;
            }
            _page.Add("figures", new FiguresItem().Add("Capital", Words.Percent(World.Banks.RatioOf(bank)) + " of " + Words.Percent(World.Banks.NeededBy(bank))).Add("State", BankScreens.StageName(bank.Stage)).Add("Trust", Words.Percent(bank.Trust, "0")).Add("Savings", Words.Short(bank.Deposits)).Add("Controls", Words.Percent(bank.ControlScore * Fix.Ratio(1, 100), "0")).Add("Owed to the Central Bank", Words.Short(bank.Emergency)));
            _page.Actions("see", _kit.Go("See its page", "Open " + bank.Name, "bank:" + number, ButtonStyle.Quiet));
            _page.Heading("What happens to it");
            var steps = new List<(BankStep Step, string Title, string Means)> { (BankStep.Examine, "Examine it today", "A stress test, a look at its controls, and a fine if they are weak.") };
            if (bank.IsListed) _page.Text("listed", "It belongs to a listed company. To rescue or close it, use the tools for companies.");
            else
            {
                steps.Add(bank.HeldByHand ? (BankStep.GiveBack, "Give it back", "Its managers run it again once capital is high enough.") : (BankStep.TakeOver, "Take it over", "The Central Bank's people run it until you give it back."));
                steps.Add((BankStep.Rescue, "Rescue it", "New money from the Central Bank, which then owns most of it."));
                steps.Add((BankStep.Close, "Take away its charter", "Another bank takes it over, or it is sold off."));
            }
            foreach ((BankStep step, string title, string means) in steps) _page.Row("step " + (int)step, title, means, "", Ask("Choose", title + ": " + bank.Name, new DecideBank(number, step)));
            _page.Heading("Lending");
            if (bank.StoppedUntil > World.Today) _page.Text("stopped", "It may not lend more until " + bank.StoppedUntil.Words + ".", Tone.Normal);
            Field("days", "Stop it from lending more, for how many days (0 to allow it)", "90");
            _page.Actions("stop-do", Ask("Stop lending", "Stop this bank from lending more", () => int.TryParse(_typed["days"].Trim(), NumberStyles.None, Plain, out int days) ? (new DecideBank(number, BankStep.StopLending, days), "") : ((Command?)null, NoNumber)));
            _page.Heading("Loan from the Central Bank");
            AddLoanFields(BorrowerKind.Bank, number, -1, World.Banks.WindowRoom(bank), World.Macro.BaseRate + World.Banks.Settings.WindowSpread);
            AddCreditStop(BorrowerKind.Bank, number);
        }

        private void AddLoanFields(BorrowerKind kind, long borrower, int lot, Money most, Fix rate)
        {
            Field("amount", "Amount in dollars", (most.Cents / 100).ToString(Plain));
            Field("interest", "Interest in percent a year", Number(rate));
            _page.Actions("lend", Ask("Lend", "Lend this amount", () => Words.TryMoney(_typed["amount"], out Money amount) && TryPercent("interest", out Fix share) ? (new LendByHand(kind, borrower, amount, share, lot), "") : ((Command?)null, NoNumber)));
        }

        private void AddCreditStop(BorrowerKind kind, long borrower)
        {
            bool stopped = World.Reserve.Refuses(kind, borrower);
            Switch("stop", "The Central Bank may lend here", stopped ? "It refuses every request." : "It decides by its rules.", !stopped, new SetCreditStop(kind, borrower, !stopped));
        }

        // ---- People -----------------------------------------------------------------------------------------

        private void AddPeople()
        {
            _page.Title = "People and accounts";
            _page.Text("about", "In this offline version you are the only person. The same tools will work for everyone online. Bans and mutes come with the online version.");
            foreach (Person person in World.Life.People) Open("person " + person.Actor.Value, World.Actors.NameOf(person.Actor), StateName(World.StateOf(person.Actor)), "ownerperson:" + person.Actor.Value, Words.Short(World.NetWorthOf(person)));
        }

        private static string StateName(AccountState state) => state == AccountState.Open ? "Open" : state.ToString();

        private void AddPerson(string about)
        {
            var id = new ActorId(long.Parse(about, Plain));
            Person person = World.Life.PersonOf(id);
            _page.Title = World.Actors.NameOf(id);
            _page.Heading("Account");
            foreach ((AccountState state, string means) in new[] { (AccountState.Open, "Everything works."), (AccountState.Frozen, "No money can be moved. Everything else works."), (AccountState.Suspended, "Nothing can be done at all.") })
                _page.Add("state " + (int)state, new RowItem { Title = StateName(state), Detail = means, Chosen = World.StateOf(id) == state, Tap = Ask("Choose", StateName(state), new SetAccountState(id, state)) });

            _page.Heading("Give money");
            _page.Text("give-means", "New money from the Central Bank. It never has to be paid back and is not taxed.");
            Field("give", "Amount in dollars", "1000000");
            _page.Actions("give-do", Ask("Give it", "Give this amount", () => Words.TryMoney(_typed["give"], out Money amount) ? (new GiveMoney(id, amount), "") : ((Command?)null, NoNumber)));

            _page.Heading("Lend money");
            _page.Text("lend-means", "Nothing stands behind this loan. It is paid back each month over ten years.");
            AddLoanFields(BorrowerKind.Person, id.Value, -1, Money.FromUnits(1_000_000), World.CompanyLoanRate);

            _page.Heading("Credit score");
            _page.Row("score", "Score now", person.Credit.Correction == 0 ? "Not corrected" : "Corrected by " + person.Credit.Correction + " points", Words.Number(World.Life.ScoreOf(person, World.Today).Value));
            Field("points", "Points to add, or to take off with a minus sign", person.Credit.Correction.ToString(Plain));
            _page.Actions("correct", Ask("Correct it", "Correct the credit score", () => int.TryParse(_typed["points"].Trim(), NumberStyles.AllowLeadingSign, Plain, out int points) ? (new CorrectScore(id, points), "") : ((Command?)null, NoNumber)));

            if (World.HasFamilies && !person.IsGone)
            {
                _page.Heading("Let years pass");
                _page.Text("age-means", "Makes this person and their whole family older at once. The rest of the world stays where it is. " + World.Actors.NameOf(id) + " is " + person.AgeOn(World.Today) + " now.");
                Field("age", "Years, from 1 to 20", "10");
                _page.Actions("age-do", Ask("Let them pass", "Let these years pass", () => int.TryParse(_typed["age"].Trim(), NumberStyles.None, Plain, out int years) ? (new AgeFamily(id, years), "") : ((Command?)null, NoNumber)));
            }

            _page.Heading("Money that should not be there");
            _page.Row("cash", "In the bank account", "", Words.Money(World.GetAccount(person.Cash).Balance));
            Field("take", "Amount in dollars", "");
            _page.Actions("take-do", Ask("Take it", "Take this amount and give it to the government", () => Words.TryMoney(_typed["take"], out Money amount) ? (new TakeBack(id, amount), "") : ((Command?)null, NoNumber)));

            _page.Heading("Loans from the Central Bank");
            AddCreditStop(BorrowerKind.Person, id.Value);
            foreach (Firm firm in World.HasFirms ? World.Firms.Firms : Array.Empty<Firm>()) if (firm.Owner == id) Open("firm " + firm.Number, firm.Name, "Lend to this business", "ownerlend:firm:" + firm.Number);
            foreach (Holding lot in World.HasEstate ? World.Estate.Holdings : Array.Empty<Holding>()) if (lot.Owner == id) Open("lot " + lot.Lot, World.AddressOf(lot), "Lend on this lot", "ownerlend:lot:" + lot.Lot);

            _page.Heading("Rights");
            foreach (Role role in new[] { Role.Player, Role.Moderator, Role.Admin })
                _page.Add("role " + (int)role, new RowItem { Title = role.ToString(), Detail = role == Role.Player ? "Plays the game." : role == Role.Moderator ? "Can also freeze and suspend accounts." : "Can use everything in this menu but this.", Chosen = World.Actors.RoleOf(id) == role, Tap = Ask("Choose", role.ToString(), new GrantRole(id, role)) });
        }

        private void AddLend(string about)
        {
            string[] parts = about.Split(':');
            int number = int.Parse(parts[1], Plain);
            Firm? firm = parts[0] == "firm" ? World.Firms.Find(number) : null;
            Holding? lot = parts[0] == "lot" ? World.Estate.Find(number) : null;
            _page.Title = firm?.Name ?? (lot == null ? "Loan" : World.AddressOf(lot));
            if (firm?.Owner == null && lot?.Owner == null)
            {
                _page.Text("gone", "It has no owner to lend to.");
                return;
            }
            if (firm != null)
            {
                FirmLoanOffer most = World.Firms.EmergencyOffer(firm);
                AddLoanFields(BorrowerKind.Firm, number, -1, most.Most, most.Rate);
                AddCreditStop(BorrowerKind.Firm, number);
            }
            else AddLoanFields(BorrowerKind.Person, lot!.Owner!.Value.Value, number, World.MostOnLot(lot), World.CompanyLoanRate);
        }
    }
}
