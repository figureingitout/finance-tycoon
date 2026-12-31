using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// A few times a year something happens that the player answers, and what comes of it may take years. How it turns out is
    /// drawn when the player decides, so that loading a save again changes nothing. Choices have their own random numbers. On
    /// average none of them pays better than ordinary investments: they are there for the story.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int ChoiceHour = 10;
        private const int ChoicesKept = 60;
        private const int LookAgainDays = 7;
        private const int SchoolAge = 6, LeavesHome = 18, SettledDown = 27;
        private static readonly Fix LowestFirm = Fix.Ratio(4, 10), HighestFirm = Fix.FromInt(2), LowestMorale = Fix.Ratio(3, 10), HighestMorale = Fix.Ratio(125, 100);

        private readonly List<Choice> _choices = new List<Choice>();
        private readonly List<ToldChoice> _toldChoices = new List<ToldChoice>();
        private Rng? _choiceRng;
        private int _lastChoice;
        private GameDate _nextChoice;

        public bool HasChoices => _choiceRng != null;

        /// <summary>The newest last.</summary>
        public IReadOnlyList<Choice> Choices => _choices;

        /// <summary>The one that waits for the player, or null.</summary>
        public Choice? OpenChoice => _choices.Find(choice => choice.IsOpen);

        private ChoicesSettings ChoicePack => Settings.Choices!;

        private void OpenChoices()
        {
            _choiceRng = Rng.ForStream(Seed, "choices");
            _nextChoice = Today.AddDays(Between(ChoicePack.FirstFrom, ChoicePack.FirstTo));
        }

        private int Between(int from, int to) => from + (int)_choiceRng!.NextBelow(to - from + 1);

        private void SyncChoices(StateSync s)
        {
            bool open = s.Value("open", HasChoices);
            if (!open)
            {
                // A game saved before there were choices. The first one comes up a few weeks from now.
                if (s.Loading && Settings.Choices != null) OpenChoices();
                return;
            }
            if (Settings.Choices == null) throw new ArgumentException("This save has choices, but these settings have none.");
            _choiceRng ??= Rng.ForStream(Seed, "choices");
            s.Group("random", _choiceRng.Sync);
            _lastChoice = s.Value("last_number", _lastChoice);
            _nextChoice = s.Value("next", _nextChoice);
            s.List("all", _choices, Choice.Sync);
            s.List("told", _toldChoices, ToldChoice.Sync);
            if (!s.Loading) return;
            foreach (Choice choice in _choices)
            {
                ChoiceStory? story = ChoicePack.Find(choice.Story);
                bool known = story != null && choice.Costs.Count == story.Options.Count && choice.Picked >= Choice.Passed && choice.Picked < story.Options.Count && (choice.Picked < 0 ? choice.End < 0 : choice.End < story.Options[choice.Picked].Ends.Count);
                if (!known) throw new ArgumentException("This save has a choice this version of the game does not know.");
            }
        }

        // ---- Words -----------------------------------------------------------------------------------------

        public ChoiceStory StoryOf(Choice choice) => ChoicePack.Find(choice.Story)!;
        public string TitleOf(Choice choice) => Filled(StoryOf(choice).Title, choice);

        /// <summary>What happened. The amounts in it are those of the first way that has one.</summary>
        public string TextOf(Choice choice) => Filled(StoryOf(choice).Text, choice);
        public string SaysOf(Choice choice) => Filled(StoryOf(choice).Says, choice);

        /// <summary>One of the texts of a way to answer, with its own amounts.</summary>
        public string Filled(string text, Choice choice, int option) => Filled(text.Replace("{cost}", Spoken(choice.CostOf(option))).Replace("{gain}", Spoken(choice.GainOf(option))), choice);

        /// <summary>How it turned out, or empty if it has not yet, or nothing came of it.</summary>
        public string EndOf(Choice choice)
        {
            if (!choice.IsOver || choice.Picked < 0 || choice.End == -1) return "";
            if (choice.End == Choice.Faded) return choice.Amount > Money.Zero ? "Things changed before this came to an end. You got " + Spoken(choice.Amount) + " back." : "Things changed before anything came of this.";
            string amount = Spoken(choice.Amount);
            return Filled(StoryOf(choice).Options[choice.Picked].Ends[choice.End].Text.Replace("{back}", amount).Replace("{gain}", amount).Replace("{bill}", amount), choice);
        }

        private string Filled(string text, Choice choice)
        {
            if (text.IndexOf('{') < 0) return text;
            int cost = choice.Costs.FindIndex(item => item > 0), gain = choice.Costs.FindIndex(item => item < 0);
            string you = Actors.NameOf(Player);
            int space = you.IndexOf(' ');
            return text.Replace("{cost}", cost < 0 ? "" : Spoken(choice.CostOf(cost))).Replace("{gain}", gain < 0 ? "" : Spoken(choice.GainOf(gain))).Replace("{stake}", Spoken(choice.Stake))
                .Replace("{you}", space > 0 ? you.Substring(0, space) : you).Replace("{name}", choice.FirstName).Replace("{last}", choice.LastName).Replace("{full}", choice.FirstName + " " + choice.LastName).Replace("{city}", choice.City)
                .Replace("{firm}", choice.SubjectName).Replace("{place}", choice.SubjectName).Replace("{relative}", choice.SubjectName).Replace("{rival}", choice.SubjectName);
        }

        // ---- As time passes --------------------------------------------------------------------------------

        private void StepChoices()
        {
            if (!HasChoices || _clock.Hour != ChoiceHour || PlayerPerson.IsMinor || PlayerPerson.IsGone) return;
            for (int i = 0; i < _choices.Count; i++)
            {
                Choice choice = _choices[i];
                if (choice.IsWaiting && choice.Due <= Today) Finish(choice);
                else if (choice.IsOpen && Today.DayNumber - choice.On.DayNumber >= ChoicePack.DaysToDecide)
                {
                    choice.Picked = Choice.Passed;
                    choice.PickedOn = Today;
                    choice.IsOver = true;
                    Tell(Player, NoticeKind.Quiet, "You let it pass: " + TitleOf(choice), NoticeTopic.Choice, default, choice.Number);
                }
            }
            if (Today < _nextChoice || OpenChoice != null) return;
            _nextChoice = Today.AddDays(DrawChoice() ? Between(ChoicePack.BetweenFrom, ChoicePack.BetweenTo) : LookAgainDays);
        }

        private bool DrawChoice()
        {
            Money worth = NetWorthOf(PlayerPerson);
            var fits = new List<(ChoiceStory, List<(int, string)>)>();
            foreach (ChoiceStory story in ChoicePack.Stories)
            {
                if (story.OnlyLater || (story.WorthFrom > Money.Zero && worth < story.WorthFrom * _macro.PriceLevel) || PlayerPerson.AgeOn(Today) < story.AgeFrom || (story.NeedsJob && PlayerPerson.Job.Length == 0)) continue;
                if (_toldChoices.Exists(told => told.Story == story.Id && Today.DayNumber - told.On.DayNumber < ChoicePack.AgainAfterYears * 365L)) continue;
                List<(int, string)> about = SubjectsFor(story.About);
                if (story.About == ChoiceAbout.Nobody || about.Count > 0) fits.Add((story, about));
            }
            if (fits.Count == 0) return false;
            (ChoiceStory drawn, List<(int, string)> subjects) = fits[(int)_choiceRng!.NextBelow(fits.Count)];
            var choice = new Choice { Story = drawn.Id };
            if (subjects.Count > 0) (choice.Subject, choice.SubjectName) = subjects[(int)_choiceRng.NextBelow(subjects.Count)];
            RichSettings names = Settings.Rich!;
            for (int tries = 0; tries < 100; tries++)
            {
                choice.FirstName = names.FirstNames[(int)_choiceRng.NextBelow(names.FirstNames.Count)];
                choice.LastName = names.LastNames[(int)_choiceRng.NextBelow(names.LastNames.Count)];
                if (!IsNamed(choice)) break;
            }
            Begin(choice, drawn, worth);
            return true;
        }

        /// <summary>True if somebody the player knows has that name already.</summary>
        private bool IsNamed(Choice choice)
        {
            string full = choice.FirstName + " " + choice.LastName, mine = Actors.NameOf(Player);
            return mine == full || mine.StartsWith(choice.FirstName + " ", StringComparison.Ordinal) || _rich.Exists(person => person.Name == full) || _rivals.Exists(rival => rival.FirstName == choice.FirstName || rival.LastName == choice.LastName)
                || _choices.Exists(other => !other.IsOver && other.FirstName == choice.FirstName) || (HasFamilies && FamilyOf(Player).Relatives.Exists(item => item.Name == choice.FirstName));
        }

        private void Begin(Choice choice, ChoiceStory story, Money worth)
        {
            choice.Number = ++_lastChoice;
            choice.On = Today;
            choice.City = HasEstate ? Map.Cities[PlayerPerson.City].Name : "town";
            foreach (ChoiceOption option in story.Options) choice.Costs.Add(option.Cost != null ? SumOf(option.Cost, worth).Cents : option.Gain != null ? -SumOf(option.Gain, worth).Cents : 0);
            _choices.Add(choice);
            int oldest = _choices.FindIndex(item => item.IsOver);
            if (_choices.Count > ChoicesKept && oldest >= 0) _choices.RemoveAt(oldest);
            _toldChoices.RemoveAll(told => told.Story == story.Id);
            _toldChoices.Add(new ToldChoice(story.Id, Today));
            Tell(Player, NoticeKind.Info, TitleOf(choice) + ". What do you do?", NoticeTopic.Choice, default, choice.Number);
        }

        private Money SumOf(ChoiceSum sum, Money worth)
        {
            Money exact = Money.Min(sum.Most * _macro.PriceLevel, Money.Max(sum.Least * _macro.PriceLevel, Money.Max(Money.Zero, worth) * sum.Share));

            // Two figures are enough when people talk.
            long step = 100;
            while (exact.Cents / step >= 100) step *= 10;
            return Money.FromCents(Math.Max(100, (exact.Cents + step / 2) / step * step));
        }

        // ---- Whom it is about ------------------------------------------------------------------------------

        private List<(int, string)> SubjectsFor(ChoiceAbout about)
        {
            var found = new List<(int, string)>();
            if (about == ChoiceAbout.Firm && HasFirms)
            {
                foreach (Firm firm in Firms.Firms) if (firm.Owner == Player && firm.Sites > 0) found.Add((firm.Number, firm.Name));
            }
            else if ((about == ChoiceAbout.Building || about == ChoiceAbout.LetBuilding) && HasEstate)
            {
                foreach (Holding holding in Estate.Holdings)
                    if (holding.Owner == Player && holding.Building >= 0 && !holding.Renovating && (about == ChoiceAbout.Building || (holding.Let > 0 && holding.Tenant < 0))) found.Add((holding.Lot, AddressOf(holding)));
            }
            else if (about == ChoiceAbout.Rival && RivalsRace)
            {
                foreach (Rival rival in _rivals) if (Today.DayNumber - rival.MetOn.DayNumber > 60) found.Add((rival.Number, rival.Name));
            }
            else if ((about == ChoiceAbout.Partner || about == ChoiceAbout.SchoolChild || about == ChoiceAbout.GrownChild) && HasFamilies)
            {
                foreach (Relative item in FamilyOf(Player).Relatives)
                {
                    if (item.IsGone) continue;
                    int age = item.AgeOn(Today);
                    bool fits = about == ChoiceAbout.Partner ? item.Tie == FamilyTie.Married : item.Tie == FamilyTie.Child && (about == ChoiceAbout.SchoolChild ? age >= SchoolAge && age < LeavesHome - 4 : age >= LeavesHome && age < SettledDown);
                    if (fits) found.Add((item.Number, item.Name));
                }
            }
            return found;
        }

        /// <summary>False once the player has nothing to do with it any more.</summary>
        private bool StillThere(Choice choice, ChoiceAbout about)
        {
            switch (about)
            {
                case ChoiceAbout.Nobody: return true;
                case ChoiceAbout.Firm: return Firms.Find(choice.Subject)?.Owner == Player;
                case ChoiceAbout.Building: case ChoiceAbout.LetBuilding: return Estate.Find(choice.Subject)?.Owner == Player;
                case ChoiceAbout.Rival: return RivalOf(choice.Subject) != null;
                default: return RelativeIn(choice) != null;
            }
        }

        // Somebody who carries on as their child has other relatives, and the numbers start again.
        private Relative? RelativeIn(Choice choice) => HasFamilies && FamilyOf(Player).Find(choice.Subject) is Relative item && !item.IsGone && item.Name == choice.SubjectName ? item : null;

        // ---- Deciding --------------------------------------------------------------------------------------

        private CommandCode ApplyDecide(Person person, Decide command, out string message)
        {
            Choice? choice = person.Actor == Player ? _choices.Find(item => item.Number == command.Choice) : null;
            if (choice == null || !choice.IsOpen) return Deny("There is nothing to decide any more.", out message);
            ChoiceStory story = StoryOf(choice);
            if (command.Option < 0 || command.Option >= story.Options.Count) return Deny("That is not one of the ways to answer.", out message, CommandCode.OutOfRange);
            ChoiceOption option = story.Options[command.Option];
            Money cost = choice.CostOf(command.Option), gain = choice.GainOf(command.Option);
            if (cost > Money.Zero || gain > Money.Zero)
            {
                if (IsStopped(person.Actor, true, out message)) return CommandCode.NotAllowed;
                if (person.Credit.Filing) return Deny(StillFiling, out message);
                if (_ledger.Get(person.Cash).Balance < cost) return Deny("You need " + cost + " in the bank for that. You have " + _ledger.Get(person.Cash).Balance + ".", out message, CommandCode.NotEnoughMoney);
                if (cost > Money.Zero) _ledger.Transfer(person.Cash, OutsideAccount, cost);
                else _ledger.Transfer(OutsideAccount, person.Cash, gain);
            }
            choice.Stake += cost;
            choice.Picked = command.Option;
            choice.PickedOn = Today;
            Apply(option.Effects, choice, story.About);
            message = Filled(option.Reply, choice, command.Option);
            if (option.Ends.Count == 0)
            {
                choice.IsOver = true;
                return CommandCode.Accepted;
            }
            long drawn = _choiceRng!.NextBelow(Fix.Scale);
            int end = 0;
            while (end < option.Ends.Count - 1 && drawn >= option.Ends[end].Chance.Raw) drawn -= option.Ends[end++].Chance.Raw;
            choice.End = end;
            choice.Due = Today.AddDays(Between(option.Ends[end].DaysFrom, option.Ends[end].DaysTo));
            return CommandCode.Accepted;
        }

        private void Finish(Choice choice)
        {
            ChoiceStory story = StoryOf(choice);
            ChoiceEnd end = story.Options[choice.Picked].Ends[choice.End];
            Person person = PlayerPerson;
            if (!StillThere(choice, story.About))
            {
                // What would have stayed in comes back.
                choice.Amount = end.Then.Length > 0 ? choice.Stake : choice.Stake * end.Back;
                if (choice.Amount > Money.Zero) _ledger.Transfer(OutsideAccount, person.Cash, choice.Amount);
                choice.End = Choice.Faded;
                choice.IsOver = true;
                if (choice.Amount > Money.Zero) Tell(Player, NoticeKind.Income, TitleOf(choice) + ": " + EndOf(choice), NoticeTopic.Choice, choice.Amount, choice.Number);
                return;
            }
            if (end.Then.Length > 0 && OpenChoice != null)
            {
                choice.Due = Today.AddDays(LookAgainDays);
                return;
            }
            Money worth = NetWorthOf(person);
            choice.Amount = end.Gain != null ? SumOf(end.Gain, worth) : end.Bill != null ? SumOf(end.Bill, worth) : choice.Stake * end.Back;
            choice.IsOver = true;
            Apply(end.Effects, choice, story.About);
            NoticeKind kind = end.Bill != null ? NoticeKind.Payment : choice.Amount > Money.Zero ? NoticeKind.Income : NoticeKind.Info;
            Tell(Player, kind, EndOf(choice), NoticeTopic.Choice, choice.Amount, choice.Number);
            if (end.Bill != null) _life.ChargeOnce(person, TitleOf(choice), choice.Amount, Today, _notices);
            else if (choice.Amount > Money.Zero) _ledger.Transfer(OutsideAccount, person.Cash, choice.Amount);
            if (end.Then.Length == 0) return;
            var next = new Choice { Story = end.Then, FirstName = choice.FirstName, LastName = choice.LastName, Subject = choice.Subject, SubjectName = choice.SubjectName, Stake = choice.Stake };
            Begin(next, ChoicePack.Find(end.Then)!, worth);
            choice.Next = next.Number;
        }

        private void Apply(ChoiceEffects effects, Choice choice, ChoiceAbout about)
        {
            Person me = PlayerPerson;
            me.Skills.Finance = LifeEngine.Grow(me.Skills.Finance, Fix.FromInt(effects.Finance));
            me.Skills.Negotiation = LifeEngine.Grow(me.Skills.Negotiation, Fix.FromInt(effects.Negotiation));
            me.Skills.Management = LifeEngine.Grow(me.Skills.Management, Fix.FromInt(effects.Management));
            me.Reputation = Moved(me.Reputation, effects.Reputation);
            me.Energy = Moved(me.Energy, effects.Energy);
            if (about == ChoiceAbout.Firm && Firms.Find(choice.Subject) is Firm firm)
            {
                firm.Feel(Fix.Clamp(firm.Reputation + effects.FirmReputation, LowestFirm, HighestFirm), Fix.Clamp(firm.Morale + effects.Morale, LowestMorale, HighestMorale));
            }
            else if ((about == ChoiceAbout.Building || about == ChoiceAbout.LetBuilding) && Estate.Find(choice.Subject) is Holding holding) holding.Condition = Fix.Clamp(holding.Condition + effects.Condition, Fix.Zero, Fix.One);
            else if (about == ChoiceAbout.Rival && RivalOf(choice.Subject) is Rival rival) Feel(rival, effects.Rival);
            else if (RelativeIn(choice) is Relative relative) relative.Closeness = Moved(relative.Closeness, effects.Closeness);
        }

        private static Fix Moved(Fix level, int points) => Fix.Clamp(level + Fix.FromInt(points), Fix.Zero, Fix.FromInt(100));
    }
}
