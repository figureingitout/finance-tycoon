using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Service;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>What shows when no run is open: saved runs, starting a new one, and copies.</summary>
    internal sealed class StartScreens
    {
        private readonly ScreenKit _kit;
        private readonly AppTools _tools;
        private string _name = "";
        private int _deleting;

        public StartScreens(ScreenKit kit, AppTools tools)
        {
            _kit = kit;
            _tools = tools;
        }

        public Page Build()
        {
            GameSession session = _kit.Session;
            var page = new Page { Screen = "start", Subject = "start", Title = "Finance Tycoon" };
            foreach (CloudConflict conflict in session.Conflicts) AddConflict(page, conflict);
            bool any = false;
            foreach (SlotInfo slot in session.Slots())
            {
                if (slot.State == SlotState.Empty) continue;
                if (!any) page.Heading("Your runs");
                any = true;
                AddRun(page, slot);
            }
            if (!any) page.Text("welcome", "Start with a rented room and a few hundred dollars. Work, save, buy your first share, and see how far you get.", Tone.Normal);

            page.Heading("New run");
            page.Add("name", new FieldItem { Label = "Your name", Hint = "Player", Value = _name, MostLetters = RunRules.LongestName, Typed = text => _name = text });
            foreach (StartInfo start in session.Pack.Settings.Life.Starts)
            {
                string id = start.Id;
                page.Add("start " + id, new RowItem { Title = start.Name, Detail = start.About, Tap = PageButton.Do("Start", "Start a new run: " + start.Name, () => Start(id)) });
            }

            IReadOnlyList<string> copies = session.Copies();
            page.Heading("Copies");
            foreach (string copy in copies) page.Row("copy " + copy, copy, "Tap to add it as a run", "", PageButton.Do("Add", "Add the run in " + copy, () => session.Import(copy)));
            if (copies.Count == 0) page.Text("no-copies", "To add a copied run, put its " + GameSession.FileEnding + " file in this game's folder in the Files app, under On My iPhone.");
            if (session.HasCloud)
                page.Text("cloud", "iCloud sync: " + (session.CloudProblem.Length > 0 ? "problem. " + session.CloudProblem : session.CloudReady ? "on. Runs stay the same on all your devices."
                    : "waiting. It needs iCloud Drive to be on in Settings, and can take a minute to connect. Runs are always saved on this device."));
            page.Text("note", Words.Disclaimer);
            return page;
        }

        private string Start(string start)
        {
            string name = _name.Trim();
            _kit.Settings.Count("action start " + start);
            return _kit.Session.Start(_tools.NewSeed(), new RunRules { Start = start, PlayerName = name.Length == 0 ? "Player" : name });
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
                Kind = CardKind.Step, Title = header.PlayerName + ", " + Words.Money(header.NetWorth), Detail = header.GameDate.Words + ", " + ModeName(header.Mode) + ", " + header.EraName + "\n" + Words.PlayTime(header.PlayMilliseconds)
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

        private static string ModeName(GameMode mode) => mode == GameMode.TimeBased ? "time-based" : mode == GameMode.WealthTarget ? "wealth target" : "sandbox";
    }
}
