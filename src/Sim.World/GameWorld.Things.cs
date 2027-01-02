using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Boats, cars, aircraft, watches, jewelry and art: what they cost, what they are worth and what they are good for.</summary>
    public sealed partial class GameWorld
    {
        public const int DaysBetweenWeeksOff = 28, DaysBetweenParties = 28;
        private const int WorkdaysOff = 5, CloserInAWeek = 8, CloserAtAParty = 2;
        private static readonly Fix LeastLeft = Fix.Ratio(10, 100), LowestLevel = Fix.Ratio(15, 100), UsualGrowth = Fix.Ratio(2, 100), MonthRoot = Fix.Ratio(288675, 1_000_000);
        private static readonly Fix LowestForDealers = Fix.Ratio(90, 100), StillLost = Fix.Ratio(2, 100);
        private static readonly Fix Together = Fix.Ratio(6, 10), Alone = Fix.Ratio(8, 10), MissedAsPresent = Fix.Ratio(3, 2);

        private readonly List<Thing> _things = new List<Thing>();

        /// <summary>For each kind, in the order of the era pack: today's price compared with the one at the start.</summary>
        private readonly List<Fix> _thingLevels = new List<Fix>();
        private Rng? _thingRng;
        private int _lastThing;
        private GameDate _lastWeekOff, _lastParty;

        public bool HasThings => _thingRng != null;
        public IReadOnlyList<Thing> Things => _things;

        private void OpenThings()
        {
            _thingRng = Rng.ForStream(Seed, "things");
            FillLevels();
        }

        private void FillLevels()
        {
            while (_thingLevels.Count < Settings.Things!.Kinds.Count) _thingLevels.Add(_macro.PriceLevel);
        }

        private void SyncThings(StateSync s)
        {
            bool open = s.Value("open", HasThings);
            if (!open)
            {
                if (s.Loading && Settings.Things != null && !HasThings) OpenThings();
                return;
            }
            if (!HasThings) throw new ArgumentException("This save has boats and other things, but these settings have none.");
            s.Group("random", _thingRng!.Sync);
            _lastThing = s.Value("last_number", _lastThing);
            _lastWeekOff = s.Value("last_week_off", _lastWeekOff);
            _lastParty = s.Value("last_party", _lastParty);

            // Prices are kept with their names, so that a later version can bring more things.
            List<ThingKind> kinds = Settings.Things!.Kinds;
            var prices = new List<ThingLevel>();
            if (!s.Loading) for (int i = 0; i < kinds.Count; i++) prices.Add(new ThingLevel { Kind = kinds[i].Id, Level = _thingLevels[i] });
            s.List("prices", prices, (x, price) =>
            {
                price ??= new ThingLevel();
                price.Kind = x.Value("kind", price.Kind);
                price.Level = x.Value("level", price.Level);
                return price;
            });
            s.List("things", _things, (x, thing) =>
            {
                thing ??= new Thing();
                thing.Number = x.Value("number", thing.Number);
                thing.Kind = x.Value("kind", thing.Kind);
                thing.Owner = new ActorId(x.Value("owner", thing.Owner.Value));
                thing.Bought = x.Value("bought", thing.Bought);
                thing.Paid = x.Value("paid", thing.Paid);
                thing.Left = x.Value("left", thing.Left);
                thing.GivenTo = x.Value("given_to", thing.GivenTo);
                return thing;
            });
            if (!s.Loading) return;
            _thingLevels.Clear();
            foreach (ThingKind kind in kinds) _thingLevels.Add(prices.Find(price => price.Kind == kind.Id)?.Level ?? _macro.PriceLevel);
            foreach (Thing thing in _things)
            {
                if (Settings.Things.Find(thing.Kind) == null) throw new ArgumentException("This save uses \"" + thing.Kind + "\", which this version of the game does not have.");
                if (!_life.IsPerson(thing.Owner)) throw new ArgumentException("This save has a thing without its owner.");
            }
        }

        private sealed class ThingLevel
        {
            public string Kind = "";
            public Fix Level;
        }

        // ---- What things are worth -------------------------------------------------------------------------

        public ThingKind KindOf(Thing thing) => Settings.Things!.Find(thing.Kind)!;

        /// <summary>What a new one costs today, or the only one.</summary>
        public Money PriceOf(ThingKind kind) => kind.Price * (kind.IsCollected ? _thingLevels[Settings.Things!.Kinds.IndexOf(kind)] : _macro.PriceLevel);

        /// <summary>
        /// What this person pays for it today. Whoever owns a dealer that sells it pays what the maker asks of dealers, about a
        /// tenth less. That always stays above what selling it at once would bring, so nobody can earn by buying and selling.
        /// </summary>
        public Money PriceFor(Person person, ThingKind kind) => PriceOf(kind) * (OwnDealerFor(person, kind) == null ? Fix.One : DealersShare(kind));

        /// <summary>The part of the price that a dealer pays. There is no maker to ask for what only exists once.</summary>
        private static Fix DealersShare(ThingKind kind) =>
            kind.OnlyOne ? Fix.One : Fix.Clamp((Fix.One - kind.LosesAtOnce) * (Fix.One - kind.SellingFee) + StillLost, LowestForDealers, Fix.One);

        /// <summary>The person's own open business that sells this, or null. One in a trust, below another business or in another country does not count.</summary>
        public Firm? OwnDealerFor(Person person, ThingKind kind)
        {
            string business = Settings.Things!.DealerOf(kind)?.Business ?? "";
            return business.Length == 0 ? null : OwnDealer(person, business);
        }

        public Firm? OwnDealer(Person person, string business)
        {
            if (_firms == null || business.Length == 0) return null;
            foreach (Firm firm in _firms.Firms) if (firm.Owner == person.Actor && firm.IsHeldDirectly && !firm.IsAbroad && firm.Sites > 0 && firm.Kind.Id == business) return firm;
            return null;
        }

        public Money ValueOf(Thing thing) => PriceOf(KindOf(thing)) * thing.Left;

        /// <summary>What the owner would get today, after the dealer's part.</summary>
        public Money SalePriceOf(Thing thing) => ValueOf(thing) * (Fix.One - KindOf(thing).SellingFee);

        /// <summary>What keeping one for a month costs today.</summary>
        public Money KeepingCosts(ThingKind kind) => kind.Price * _macro.PriceLevel * kind.Keep * Fix.Ratio(1, 12);

        public Money PartyCost(ThingKind kind) => AtToday(kind.Party);

        public Money ThingsWorth(Person person)
        {
            Money total = Money.Zero;
            foreach (Thing thing in _things) if (thing.Owner == person.Actor) total += ValueOf(thing);
            return total;
        }

        private Money QuickThingsWorth(Person person)
        {
            Money total = Money.Zero;
            foreach (Thing thing in _things) if (thing.Owner == person.Actor) total += SalePriceOf(thing);
            return total;
        }

        /// <summary>What driving a better car and living with art adds to everyday life. The best one of each group counts.</summary>
        public Fix ThingComfort(Person person)
        {
            int all = 0;
            for (ThingGroup group = ThingGroup.Boat; group <= ThingGroup.Find; group++)
            {
                int best = 0;
                foreach (Thing thing in _things)
                {
                    ThingKind kind = KindOf(thing);
                    if (thing.Owner == person.Actor && kind.Group == group) best = Math.Max(best, kind.Comfort);
                }
                all += best;
            }
            return Fix.FromInt(all);
        }

        /// <summary>The aircraft that brings its owner somewhere for the least money, or null.</summary>
        public ThingKind? AircraftFor(Person person, long miles)
        {
            ThingKind? best = null;
            foreach (Thing thing in _things)
            {
                ThingKind kind = KindOf(thing);
                if (thing.Owner == person.Actor && kind.Miles >= miles && kind.Miles > 0 && (best == null || kind.PerMile < best.PerMile)) best = kind;
            }
            return best;
        }

        public bool HasAircraft(Person person) => AircraftFor(person, 1) != null;

        // ---- Every month -----------------------------------------------------------------------------------

        private void StepThings()
        {
            if (_thingRng == null || Hour != 0 || Today.Day != 1) return;
            Fix common = _thingRng.NextNormal();
            List<ThingKind> kinds = Settings.Things!.Kinds;
            for (int i = 0; i < kinds.Count; i++)
            {
                ThingKind kind = kinds[i];
                if (!kind.IsCollected) continue;
                Fix year = kind.Growth + _macro.Inflation + kind.Follows * (_macro.RealGrowth - UsualGrowth);
                Fix month = year * Fix.Ratio(1, 12) + kind.Swing * MonthRoot * (common * Together + _thingRng.NextNormal() * Alone);
                _thingLevels[i] = Fix.Max(LowestLevel, _thingLevels[i] * Fix.Max(Fix.Ratio(1, 2), Fix.One + month));
            }
            foreach (Thing thing in _things)
            {
                ThingKind kind = KindOf(thing);
                if (!kind.IsCollected) thing.Left = Fix.Max(LeastLeft, thing.Left * (Fix.One - kind.LosesAYear * Fix.Ratio(1, 12)));
            }
            foreach (Person person in _life.People)
            {
                Money costs = Money.Zero;
                foreach (Thing thing in _things) if (thing.Owner == person.Actor) costs += KeepingCosts(KindOf(thing));
                if (costs <= Money.Zero || person.IsGone) continue;
                _life.PayBill(person, "Boats, cars and other things", costs, Today, _notices);
                Tell(person.Actor, NoticeKind.Quiet, "Crews, insurance and repairs for your fancy things cost " + costs + " last month.", NoticeTopic.Things, -costs);
            }
        }

        // ---- What people can do ----------------------------------------------------------------------------

        private CommandCode ApplyToThings(Person person, ThingCommand command, out string message)
        {
            if (!HasThings) return Deny("There are no fancy things in this world.", out message);
            CommandCode code;
            if (command is BuyThing buy) code = Buy(person, Settings.Things!.Find(buy.Thing), out message);
            else
            {
                Thing? thing = _things.Find(item => item.Number == command.Number && item.Owner == person.Actor);
                if (thing == null) return Deny("You do not own that.", out message);
                ThingKind kind = KindOf(thing);
                code = command is SellThing ? Sell(person, thing, kind, out message)
                    : command is RestOnBoard ? Rest(person, kind, out message)
                    : command is ThrowParty ? Invite(person, kind, out message)
                    : command is GiveThing ? Give(person, thing, kind, out message)
                    : Deny("This version of the game does not know that action.", out message);
            }
            if (HasFamilies) Refresh(FamilyOf(person.Actor), person);
            AnnounceNotices();
            return code;
        }

        /// <summary>Why nobody can buy it now, or empty.</summary>
        public string WhyNotBuy(ThingKind kind) => kind.OnlyOne && _things.Exists(thing => thing.Kind == kind.Id) ? "There is only one, and it is yours." : "";

        private CommandCode Buy(Person person, ThingKind? kind, out string message)
        {
            if (kind == null) return Deny("That is not for sale.", out message);
            message = WhyNotBuy(kind);
            if (message.Length > 0) return CommandCode.NotAvailable;
            if (person.IsMinor) return Deny("You can do that when you are 18.", out message);
            Money price = PriceFor(person, kind);
            CommandCode code = CodeOf(_life.BuyForFamily(person, price, out message));
            if (code != CommandCode.Accepted) return code;
            _things.Add(new Thing { Number = ++_lastThing, Kind = kind.Id, Owner = person.Actor, Bought = Today, Paid = price, Left = Fix.One - kind.LosesAtOnce });
            message = kind.Name + " is yours for " + price + ".";
            return CommandCode.Accepted;
        }

        private CommandCode Sell(Person person, Thing thing, ThingKind kind, out string message)
        {
            Money gets = SalePriceOf(thing);
            Relative? partner = HasFamilies ? FamilyOf(person.Actor).Partner : null;
            bool hurts = thing.GivenTo.Length > 0 && partner != null && partner.Name == thing.GivenTo;
            if (hurts) partner!.Closeness = Fix.Max(Fix.Zero, partner.Closeness - Fix.FromInt(kind.Present) * MissedAsPresent);
            LetGo(person, thing, gets);
            message = "You sold " + kind.Name + " for " + gets + "." + (hurts ? " " + partner!.Name + " is hurt. It was a present." : "");
            return CommandCode.Accepted;
        }

        /// <summary>Only a gain counts for tax. Nobody may take off what a car or a boat lost.</summary>
        private void LetGo(Person person, Thing thing, Money gets)
        {
            _ledger.Transfer(OutsideAccount, person.Cash, gets);
            Money gain = gets - thing.Paid;
            if (gain > Money.Zero)
            {
                Tax.TaxYear year = _taxes.FileOf(person.Actor).Year;
                if (Today.DayNumber - thing.Bought.DayNumber > DaysForLongGain) year.LongGains += gain;
                else year.ShortGains += gain;
            }
            _things.Remove(thing);
        }

        private void GiveUpThings(Person person)
        {
            for (int i = _things.Count - 1; i >= 0; i--) if (_things[i].Owner == person.Actor) LetGo(person, _things[i], SalePriceOf(_things[i]));
        }

        public GameDate NextWeekOff => _lastWeekOff.AddDays(DaysBetweenWeeksOff);
        public GameDate NextParty => _lastParty.AddDays(DaysBetweenParties);

        private CommandCode Rest(Person person, ThingKind kind, out string message) => kind.Rest <= 0 ? Deny("Nobody can spend a week on that.", out message) : Rest(person, kind.Rest, On(kind), out message);

        /// <param name="where">Such as "on your island".</param>
        private CommandCode Rest(Person person, int rest, string where, out string message)
        {
            if (person.Trip.IsOn) return Deny("You are away from home. Wait until you are back.", out message);
            if (Today < NextWeekOff) return Deny("You just had a week off. The next one can be from " + NextWeekOff.Words + ".", out message);
            _lastWeekOff = Today;
            person.Energy = LifeEngine.Grow(person.Energy, Fix.FromInt(rest));
            bool works = person.Job.Length > 0;
            if (works) person.MissedDays += WorkdaysOff;
            bool together = Closer(person, CloserInAWeek);
            message = "A week " + where + (together ? " with your family" : "") + ". You feel rested." + (works ? " Your employer does not pay for the week." : "");
            return CommandCode.Accepted;
        }

        /// <summary>People are on a yacht, but at a house or a rocket.</summary>
        private static string On(ThingKind kind) => (kind.Group == ThingGroup.Place ? "at " : "on ") + kind.Name;

        private CommandCode Invite(Person person, ThingKind kind, out string message) => kind.Party <= Money.Zero ? Deny("That is not a place for a party.", out message) : Invite(person, kind.Party, kind.PartyFame, On(kind), out message);

        private CommandCode Invite(Person person, Money party, int fame, string where, out string message)
        {
            if (person.IsMinor) return Deny("You can do that when you are 18.", out message);
            if (person.Trip.IsOn) return Deny("You are away from home. Wait until you are back.", out message);
            if (Today < NextParty) return Deny("People still talk about your last party. The next one can be from " + NextParty.Words + ".", out message);
            Money cost = AtToday(party);
            CommandCode code = CodeOf(_life.BuyForFamily(person, cost, out message));
            if (code != CommandCode.Accepted) return code;
            _lastParty = Today;
            person.Reputation = LifeEngine.Grow(person.Reputation, Fix.FromInt(fame));
            Closer(person, CloserAtAParty);
            message = "Your party " + where + " cost " + cost + ", and everybody who matters was there. Your reputation grew.";
            return CommandCode.Accepted;
        }

        private bool Closer(Person person, int points)
        {
            bool any = false;
            if (!HasFamilies) return false;
            foreach (Relative item in FamilyOf(person.Actor).Relatives)
            {
                if (!IsNear(item)) continue;
                item.Closeness = LifeEngine.Grow(item.Closeness, Fix.FromInt(points));
                any = true;
            }
            return any;
        }

        private CommandCode Give(Person person, Thing thing, ThingKind kind, out string message)
        {
            if (kind.Present <= 0) return Deny("That does not make a good present.", out message);
            if (thing.GivenTo.Length > 0) return Deny("You already gave it to " + thing.GivenTo + ".", out message);
            Relative? partner = HasFamilies ? FamilyOf(person.Actor).Partner : null;
            if (partner == null || partner.Tie != FamilyTie.Married) return Deny("Presents like this are for the person you are married to.", out message);
            thing.GivenTo = partner.Name;
            partner.Closeness = LifeEngine.Grow(partner.Closeness, Fix.FromInt(kind.Present));
            message = partner.Name + " loves it. It stays in the family.";
            return CommandCode.Accepted;
        }
    }
}
