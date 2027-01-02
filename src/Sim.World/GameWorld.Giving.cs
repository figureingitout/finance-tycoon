using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Giving money to hospitals, schools and other places, and the names that go up on their walls.</summary>
    public sealed partial class GameWorld
    {
        private const int GivingHour = 10, LetterDay = 12, DaysUntilLetters = 60;
        private static readonly Fix LetterChance = Fix.Ratio(1, 14);

        private Rng? _givingRng;
        private int _lastGift;
        private readonly List<NamedGift> _gifts = new List<NamedGift>();
        private readonly List<GoodName> _goodNames = new List<GoodName>();

        public bool HasGiving => _givingRng != null;

        /// <summary>Every gift with a name on it, the oldest first. They stay for good, also after the giver died.</summary>
        public IReadOnlyList<NamedGift> NamedGifts => _gifts;
        public GivingSettings Giving => Settings.Giving!;

        private void OpenGiving() => _givingRng = Rng.ForStream(Seed, "giving");

        private void SyncGiving(StateSync s)
        {
            bool open = s.Value("open", HasGiving);
            if (!open)
            {
                if (s.Loading && Settings.Giving != null && HasEstate && !HasGiving) OpenGiving();
                return;
            }
            if (!HasGiving) throw new ArgumentException("This save has gifts with names on them, but these settings have none.");
            s.Group("random", _givingRng!.Sync);
            _lastGift = s.Value("last_number", _lastGift);
            s.List("gifts", _gifts, NamedGift.Sync);
            s.List("names", _goodNames, GoodName.Sync);
            if (!s.Loading) return;
            foreach (NamedGift gift in _gifts)
            {
                if (Giving.Find(gift.Cause)?.Find(gift.Gift) == null) throw new ArgumentException("This save uses \"" + gift.Cause + " " + gift.Gift + "\", which this version of the game does not have.");
                if (!_life.IsPerson(gift.Giver)) throw new ArgumentException("This save has a gift without its giver.");
            }
        }

        // ---- What things are called and cost ---------------------------------------------------------------

        public CauseKind CauseOf(NamedGift gift) => Giving.Find(gift.Cause)!;
        public GiftKind KindOf(NamedGift gift) => CauseOf(gift).Find(gift.Gift)!;
        public Money PriceOf(GiftKind gift) => Estate.Rounded(AtToday(gift.Price));
        public static string SignOf(GiftKind gift, string name) => name + " " + gift.Sign;
        public string SignOf(NamedGift gift) => SignOf(KindOf(gift), gift.Name);

        /// <summary>Such as "the public library in Chicago".</summary>
        public string PlaceOf(CauseKind cause, int city) => city < 0 ? "every " + cause.Place + " in the country" : "the " + cause.Place + " in " + Map.Cities[city].Name;

        /// <summary>A building of its own is in a city. Everything else is at a place there.</summary>
        private string WhereIs(GiftKind kind, NamedGift gift) => kind.IsBuilding ? "in " + Map.Cities[gift.City].Name : "at " + PlaceOf(CauseOf(gift), gift.City);

        /// <summary>True if a gift is large enough to be promised and paid over years.</summary>
        public bool CanPledge(GiftKind gift) => PriceOf(gift) >= AtToday(Giving.PledgeFrom);

        /// <summary>What is due each time. The last part also holds what rounding left over.</summary>
        public Money PartOf(Money price) => Money.FromCents(price.Cents / Giving.PledgeYears);

        public List<NamedGift> GiftsOf(Person person) => _gifts.FindAll(gift => gift.Giver == person.Actor);

        /// <summary>What a person still has to pay of everything they promised.</summary>
        public Money PledgedBy(Person person)
        {
            Money total = Money.Zero;
            foreach (NamedGift gift in _gifts) if (gift.Giver == person.Actor) total += gift.Owed;
            return total;
        }

        public NamedGift? GiftAt(Person person, string cause, string gift, int city) =>
            _gifts.Find(item => item.Giver == person.Actor && item.Cause == cause && item.Gift == gift && item.City == city);

        /// <summary>Whose name somebody can put on a wall: their own, the family's, and everybody in the family, also those who are gone.</summary>
        public List<string> NamesFor(Person person)
        {
            var names = new List<string> { _actors.NameOf(person.Actor) };
            if (!HasFamilies) return names;
            Family family = FamilyOf(person.Actor);
            void Add(string name)
            {
                if (name.Length > 0 && !names.Contains(name)) names.Add(name);
            }
            if (family.LastName.Length > 0) Add(family.LastName + " Family");
            foreach (Relative item in family.Relatives) if (item.Tie != FamilyTie.Dating) Add(FullName(family, item.Name));
            foreach (Ancestor item in family.Ancestors) Add(item.Name);
            return names;
        }

        // ---- Giving ----------------------------------------------------------------------------------------

        private const string OnlyAtHome = "You can give to places in the United States. Choose a city there.";

        private CommandCode ApplyToGiving(Person person, GivingCommand command, out string message)
        {
            if (!HasGiving) return Deny("There is nobody to give to in this world.", out message);
            if (person.IsMinor) return Deny("You can do that when you are 18.", out message);
            CommandCode code = command is GiveNamed named ? Give(person, named, out message)
                : command is GiveToCause money ? Give(person, money, out message)
                : command is PayPledge pledge ? PayOff(person, pledge.Number, out message)
                : Deny("This version of the game does not know that action.", out message);
            AnnounceNotices();
            return code;
        }

        private CommandCode Give(Person person, GiveNamed command, out string message)
        {
            CauseKind? cause = Giving.Find(command.Cause);
            GiftKind? kind = cause?.Find(command.Gift);
            if (kind == null) return Deny("Nobody asked for that.", out message);
            int city = kind.IsCountry ? -1 : Map.FindCity(command.City);
            if (city < 0 && !kind.IsCountry) return Deny("Choose a city.", out message);
            if (city >= 0 && Map.IsAbroad(city)) return Deny(OnlyAtHome, out message);
            if (!NamesFor(person).Contains(command.Name)) return Deny("Choose a name from your family.", out message);
            string place = PlaceOf(cause!, city);
            if (GiftAt(person, cause!.Id, kind.Id, city) is NamedGift before) return Deny("The " + SignOf(before) + " is already yours there.", out message);
            if (command.Pledges && !CanPledge(kind)) return Deny("Only gifts from " + AtToday(Giving.PledgeFrom) + " can be paid over " + Giving.PledgeYears + " years.", out message);
            Money price = PriceOf(kind), now = command.Pledges ? PartOf(price) : price;
            Fix worth = ShareOfWorth(person, price);
            if (!Pay(person, now, out message)) return CommandCode.NotEnoughMoney;
            var gift = new NamedGift
            {
                Number = ++_lastGift, Giver = person.Actor, Cause = cause.Id, Gift = kind.Id, City = city, Name = command.Name, Given = Today, Opens = Today.AddDays(kind.Days), Price = price, Paid = now, NextDue = YearLater(Today),
            };
            if (kind.IsBuilding && FreeIn(city, HasCasinos ? Houses() : new List<(int, int)>(), true, out int town, out int block, cause.Near))
            {
                gift.Neighborhood = town;
                gift.Block = block;
            }
            _gifts.Add(gift);
            CountGift(person, price, worth, "You gave " + Spoken(price) + " for the " + SignOf(gift) + " " + WhereIs(kind, gift) + ".");
            if (price >= AtToday(Giving.NewsFrom))
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.WorldNews, default, -1, _actors.NameOf(person.Actor) + " gives " + Spoken(price) + " to " + place + ". " + kind.Name + " will carry the name " + command.Name + "."));
            message = "Thank you. The " + SignOf(gift) + (kind.Days == 0 ? " is ready." : " opens on " + gift.Opens.Words + ".")
                + (gift.Owed > Money.Zero ? " You paid " + now + ". The next part is due on " + gift.NextDue.Words + "." : "");
            return CommandCode.Accepted;
        }

        private CommandCode Give(Person person, GiveToCause command, out string message)
        {
            CauseKind? cause = Giving.Find(command.Cause);
            int city = Map.FindCity(command.City);
            if (cause == null || city < 0) return Deny("Choose whom you want to give to.", out message);
            if (Map.IsAbroad(city)) return Deny(OnlyAtHome, out message);
            if (command.Amount < Giving.Least) return Deny("Give at least " + Giving.Least + ".", out message, CommandCode.OutOfRange);
            Fix worth = ShareOfWorth(person, command.Amount);
            if (!Pay(person, command.Amount, out message)) return CommandCode.NotEnoughMoney;
            CountGift(person, command.Amount, worth, "You gave " + command.Amount + " to " + PlaceOf(cause, city) + ".");
            message = "Thank you. Your " + command.Amount + " helps " + PlaceOf(cause, city) + " right away.";
            return CommandCode.Accepted;
        }

        /// <summary>Takes the money from the bank account and counts it for this year's tax.</summary>
        private bool Pay(Person person, Money amount, out string message)
        {
            if (_life.BuyForFamily(person, amount, out message) != LifeOutcome.Done) return false;
            _taxes.FileOf(person.Actor).Year.Gifts += amount;
            GoodName name = NameOf(person);
            name.Given += amount;
            name.Times++;
            return true;
        }

        private static GameDate YearLater(GameDate day) => GameDate.Of(day.Year + 1, day.Month, Math.Min(day.Day, GameDate.DaysInMonth(day.Year + 1, day.Month)));

        // ---- Promises --------------------------------------------------------------------------------------

        private CommandCode PayOff(Person person, int number, out string message)
        {
            NamedGift? gift = _gifts.Find(item => item.Number == number && item.Giver == person.Actor);
            if (gift == null || gift.Owed <= Money.Zero) return Deny("You do not owe anything on that.", out message);
            Money left = gift.Owed;
            if (!Pay(person, left, out message)) return CommandCode.NotEnoughMoney;
            gift.Paid += left;
            message = "You paid the last " + left + ". The " + SignOf(gift) + " is paid for.";
            return CommandCode.Accepted;
        }

        private void StepPledge(Person person, NamedGift gift)
        {
            if (Today < gift.NextDue.AddDays(-14) || person.IsGone) return;
            Money part = gift.Owed < PartOf(gift.Price) + PartOf(gift.Price) ? gift.Owed : PartOf(gift.Price), cash = _ledger.Get(person.Cash).Balance;
            if (Today == gift.NextDue.AddDays(-14) && cash < part)
                Tell(person.Actor, NoticeKind.Urgent, "You promised " + part + " for the " + SignOf(gift) + ". It is due on " + gift.NextDue.Words + ", and you have " + cash + " in the bank.", NoticeTopic.Giving, default, gift.Number);
            if (Today < gift.NextDue) return;
            if (cash >= part && !person.Credit.Filing && Pay(person, part, out _))
            {
                gift.Paid += part;
                gift.NextDue = YearLater(gift.NextDue);
                Tell(person.Actor, NoticeKind.Payment, "You paid " + part + " for the " + SignOf(gift) + ". " + (gift.Owed > Money.Zero ? gift.Owed + " of your promise is left." : "Everything you promised is paid."), NoticeTopic.Giving, part, gift.Number);
                return;
            }
            GameDate last = gift.NextDue.AddDays(Giving.PledgeWaits);
            if (Today == gift.NextDue) Tell(person.Actor, NoticeKind.Urgent, "You cannot pay the " + part + " you promised for the " + SignOf(gift) + ". If it is not there by " + last.Words + ", your name comes down.", NoticeTopic.Giving, default, gift.Number);
            else if (Today >= last) Break(person, gift);
        }

        /// <summary>What was paid stays with the place. The name does not stay.</summary>
        private void Break(Person person, NamedGift gift)
        {
            _gifts.Remove(gift);
            Remember(person, DeedKind.BrokeAPromise, "You did not pay what you promised for the " + SignOf(gift) + ".");
            Tell(person.Actor, NoticeKind.Urgent, "The " + SignOf(gift) + " has lost its name, because you did not pay the last " + gift.Owed + " you promised. People talk about it.", NoticeTopic.Giving);
        }

        /// <summary>A court ends every promise of somebody who is bankrupt.</summary>
        private void GiveUpPledges(Person person)
        {
            for (int i = _gifts.Count - 1; i >= 0; i--) if (_gifts[i].Giver == person.Actor && _gifts[i].Owed > Money.Zero) Break(person, _gifts[i]);
        }

        // ---- As time passes --------------------------------------------------------------------------------

        private void StepGiving()
        {
            if (!HasGiving || Hour != GivingHour) return;
            for (int i = _gifts.Count - 1; i >= 0; i--)
            {
                NamedGift gift = _gifts[i];
                if (!gift.IsOpen && Today >= gift.Opens) Open(gift);
                if (gift.Owed > Money.Zero) StepPledge(_life.PersonOf(gift.Giver), gift);
            }
            if (Today.Day == LetterDay) foreach (Person person in _life.People) Write(person);
            if (Today.Day == 1) foreach (Person person in _life.People) StepTrust(person);
        }

        private void Open(NamedGift gift)
        {
            GiftKind kind = KindOf(gift);
            Person person = _life.PersonOf(gift.Giver);
            gift.IsOpen = true;
            Remember(person, DeedKind.NameOpened, "The " + SignOf(gift) + " opened " + WhereIs(kind, gift) + ".");
            if (!person.IsGone) Tell(gift.Giver, NoticeKind.Info, Filled(kind.Opening, gift), NoticeTopic.Giving, default, gift.Number);
            if (kind.IsBuilding || kind.IsCountry) _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.WorldNews, default, -1, "The " + SignOf(gift) + (gift.City < 0 ? " began today." : " opened its doors in " + Map.Cities[gift.City].Name + " today.")));
        }

        private string Filled(string text, NamedGift gift)
        {
            string full = text.Replace("{sign}", SignOf(gift)).Replace("{place}", PlaceOf(CauseOf(gift), gift.City)).Replace("{name}", gift.Name);
            return char.ToUpperInvariant(full[0]) + full.Substring(1);
        }

        /// <summary>Now and then somebody writes who was there.</summary>
        private void Write(Person person)
        {
            if (person.IsGone) return;
            List<NamedGift> open = _gifts.FindAll(gift => gift.Giver == person.Actor && gift.IsOpen && Today >= gift.Opens.AddDays(DaysUntilLetters));
            if (open.Count == 0 || !_givingRng!.Chance(LetterChance)) return;
            NamedGift about = open[(int)_givingRng.NextBelow(open.Count)];
            List<string> letters = CauseOf(about).Letters;
            Tell(person.Actor, NoticeKind.Info, Filled(letters[(int)_givingRng.NextBelow(letters.Count)], about), NoticeTopic.Giving, default, about.Number);
        }
    }
}
