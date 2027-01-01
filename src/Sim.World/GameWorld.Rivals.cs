using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Up to three people who race the player: one close by, one well ahead, and one of the richest people in the world.
    /// They bid by the rules everyone bids by, put their names on buildings, and have an opinion about everything. Nothing
    /// they do takes anything from the player, and they never get richer because the player does. They have their own random
    /// numbers, so the rest of the world is the same with and without them.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int MostRivals = 3;

        /// <summary>How long something a rival said can be answered.</summary>
        public const int DaysToAnswer = 21;

        /// <summary>From here on a rival leaves auctions to the player, and from the second on they always try.</summary>
        public const int Friendly = 40;
        public const int Cold = -40;

        private const int FirstMeeting = 45;
        private const int YearsUntilSecond = 2, YearsUntilThird = 6;
        private const int QuietBetween = 14;
        private const int QuietBeforeChat = 18, DaysOfChat = 14;
        private const int SulkDays = 60;

        /// <summary>After buying a building a rival has other things to do for a while, and nobody collects them without end.</summary>
        private const int BusyDays = 120, BeyondMost = 4;
        private const int DaysToHaggle = 8;
        private const int PassAgainDays = 60;
        private const int MonthsUntilOver = 6;
        private const int PastKept = 12;
        private const int TowerFloors = 20;
        private const int NearListPlace = 40;
        private static readonly Fix ClearlyMore = Fix.Ratio(103, 100);
        private static readonly Fix LargeMarketMonth = Fix.Ratio(6, 100);
        private static readonly Money LeastToTell = Money.FromUnits(4_000), LeastRace = Money.FromUnits(15_000), SecondFrom = Money.FromUnits(100_000), ThirdFrom = Money.FromUnits(5_000_000), LeastSecond = Money.FromUnits(750_000);
        private static readonly long[] Milestones = { 1_000_000, 10_000_000, 100_000_000, 1_000_000_000, 10_000_000_000, 100_000_000_000, 1_000_000_000_000 };

        private readonly List<Rival> _rivals = new List<Rival>();
        private readonly List<PastRival> _pastRivals = new List<PastRival>();
        private Rng? _rivalRng;
        private bool _rivalsOff;
        private int _lastRival;
        private long _rivalIndex;
        private GameDate _lastWord;
        private int _milestone;
        private int _rivalGeneration;
        private Money _mineAtNewYear;

        /// <summary>The last lot whose owner named the player a price, or -1.</summary>
        private int _wantedLot = -1;
        private GameDate _wantedOn;

        public bool HasRivals => _rivalRng != null;
        public bool RivalsRace => HasRivals && !_rivalsOff;

        /// <summary>The closest first.</summary>
        public IReadOnlyList<Rival> Rivals => _rivals;

        /// <summary>The latest last.</summary>
        public IReadOnlyList<PastRival> PastRivals => _pastRivals;

        private RivalsSettings RivalPack => Settings.Rivals!;

        private void OpenRivals()
        {
            _rivalRng = Rng.ForStream(Seed, "rivals");
            _rivalIndex = HasMarket ? _index.Value : 0;
            _rivalGeneration = GenerationNow;
            _mineAtNewYear = NetWorthOf(PlayerPerson);
            _milestone = MilestoneAt(_mineAtNewYear);
        }

        private int GenerationNow => HasFamilies ? FamilyOf(Player).Generation : 1;

        private void SyncRivals(StateSync s)
        {
            bool open = s.Value("open", HasRivals);
            if (!open)
            {
                // A game saved before there were rivals. The first one shows up on the first of next month.
                if (s.Loading && Settings.Rivals != null) OpenRivals();
                return;
            }
            if (Settings.Rivals == null) throw new ArgumentException("This save has rivals, but these settings have none.");
            _rivalRng ??= Rng.ForStream(Seed, "rivals");
            s.Group("random", _rivalRng.Sync);
            _rivalsOff = s.Value("off", _rivalsOff);
            _lastRival = s.Value("last_number", _lastRival);
            _rivalIndex = s.Value("index", _rivalIndex);
            _lastWord = s.Value("last_word", _lastWord);
            _milestone = s.Value("milestone", _milestone);
            _rivalGeneration = s.Value("generation", _rivalGeneration);
            _mineAtNewYear = s.Value("mine_at_new_year", _mineAtNewYear);
            _wantedLot = s.Value("wanted_lot", _wantedLot);
            _wantedOn = s.Value("wanted_on", _wantedOn);
            s.List("people", _rivals, Rival.Sync);
            s.List("past", _pastRivals, PastRival.Sync);
            if (!s.Loading) return;
            foreach (Rival rival in _rivals)
            {
                bool known = Knows(rival.Style, rival.Field) && rival.Place >= 0 && rival.Place < MostRivals;
                foreach (RivalLot lot in rival.Lots) known &= HasEstate && Estate.Find(lot.Lot) != null;
                foreach (RivalRemark item in rival.Remarks) known &= (int)item.Cause >= 0 && item.Cause < RivalCause.Thanks && item.Line >= 0 && item.Reply >= 0;
                if (!known) throw new ArgumentException("This save has a rival this version of the game does not know.");
            }
            foreach (PastRival past in _pastRivals) if (!Knows(past.Style, past.Field)) throw new ArgumentException("This save has a rival this version of the game does not know.");
        }

        private bool Knows(int style, int field) => style >= 0 && style < RivalPack.Styles.Count && field >= 0 && field < RivalPack.Fields.Count;

        // ---- Looking ---------------------------------------------------------------------------------------

        private RichPerson? RichOf(Rival rival) => rival.Rich == 0 ? null : _rich.Find(person => person.Number == rival.Rich);

        public bool IsOnRichList(Rival rival) => RichOf(rival) != null;

        public Money WorthOf(Rival rival) => RichOf(rival) is RichPerson person ? WorthOf(person) : rival.Worth;

        /// <summary>The rival whose name is on a building, or null.</summary>
        public Rival? RivalAt(int lot)
        {
            foreach (Rival rival in _rivals)
                foreach (RivalLot item in rival.Lots)
                    if (item.Lot == lot) return rival;
            return null;
        }

        /// <summary>The rivals who will bid at an auction because the player does.</summary>
        public List<Rival> RivalsAt(Auction auction)
        {
            var found = new List<Rival>();
            if (!RivalsRace || !auction.Bids.Exists(bid => bid.Person == Player) || Estate.Find(auction.Lot) is not Holding holding || Map.IsAbroad(Estate.CityOf(auction.Lot))) return found;
            Money value = Estate.ValueOf(holding);
            foreach (Rival rival in _rivals)
            {
                if (rival.Mood >= Friendly || Today < rival.SulksUntil || IsBusy(rival) || WorthOf(rival) * Fix.Ratio(1, 2) < value) continue;
                RivalStyle style = RivalPack.Styles[rival.Style];
                Fix tries = Fix.Clamp(style.Tries - Fix.Ratio(rival.Mood, 200), Fix.Ratio(5, 100), Fix.Ratio(95, 100));

                // Drawn from the auction itself, so that taking a bid back and bidding again changes nothing.
                if (Rng.ForStream(Seed, "joins:" + rival.Number + ":" + auction.Lot + ":" + auction.Day.DayNumber).Chance(tries)) found.Add(rival);
            }
            return found;
        }

        private bool IsBusy(Rival rival) => rival.Lots.Count >= RivalPack.Fields[rival.Field].MostBuildings + BeyondMost || rival.Lots.Exists(lot => Today.DayNumber - lot.Since.DayNumber < BusyDays);

        public string LineOf(Rival rival, RivalRemark remark) => Filled(TextOf(rival.Style, remark.Cause, remark.Line), rival, remark);

        /// <summary>What they said to the player's answer, or empty.</summary>
        public string ReplyOf(Rival rival, RivalRemark remark) =>
            remark.Answer == RivalAnswer.Kind ? Filled(TextOf(rival.Style, RivalCause.Thanks, remark.Reply), rival, remark) : remark.Answer == RivalAnswer.Tease ? Filled(TextOf(rival.Style, RivalCause.Stung, remark.Reply), rival, remark) : "";

        private string TextOf(int style, RivalCause cause, int line)
        {
            List<string> lines = RivalPack.Styles[style].Lines[(int)cause];
            return lines[line % lines.Count];
        }

        private string Filled(string text, Rival rival, RivalRemark remark)
        {
            string name = Actors.NameOf(Player);
            int space = name.IndexOf(' ');
            text = text.Replace("{you}", space > 0 ? name.Substring(0, space) : name).Replace("{amount}", Spoken(remark.Amount));
            if (HasEstate && remark.Lot >= 0 && Estate.Find(remark.Lot) is Holding holding) text = text.Replace("{place}", AddressOf(holding)).Replace("{city}", CityOf(holding));
            return text.Replace("{city}", HasEstate ? Map.Cities[PlayerPerson.City].Name : "town").Replace("{place}", "that building");
        }

        /// <summary>Nobody counts the cents when they talk.</summary>
        private static string Spoken(Money amount)
        {
            string text = Estate.Rounded(amount).Said;
            return text.EndsWith(".00", StringComparison.Ordinal) ? text.Substring(0, text.Length - 3) : text;
        }

        // ---- As time passes --------------------------------------------------------------------------------

        private void StepRivals()
        {
            if (!RivalsRace || _clock.Hour != RichHour || PlayerPerson.IsMinor) return;
            Money mine = NetWorthOf(PlayerPerson);
            if (_rivalGeneration != GenerationNow)
            {
                // Somebody new carries on, with another fortune. Nobody was passed.
                _rivalGeneration = GenerationNow;
                foreach (Rival rival in _rivals) rival.IsAhead = WorthOf(rival) > mine;
                _milestone = Math.Max(_milestone, MilestoneAt(mine));
            }
            if (Today.Day == 1) StepRivalMonth(mine);
            if (Today.Day == 2 && Today.Month == 1) CompareYears(mine);
            LookForWanted();
            foreach (Rival rival in _rivals) LookWhoLeads(rival, mine);
            int reached = MilestoneAt(mine);
            if (reached > _milestone)
            {
                _milestone = reached;
                if (AnyRival() is Rival speaker) Say(speaker, RivalCause.Milestone, Money.FromUnits(Milestones[reached - 1]));
            }
            if (_rivals.Count > 0 && Words(QuietBeforeChat) && _rivalRng!.Chance(Fix.Ratio(1, DaysOfChat)) && AnyRival() is Rival bored) Say(bored, RivalCause.Chat, Money.Zero);
        }

        private static int MilestoneAt(Money worth)
        {
            int at = 0;
            while (at < Milestones.Length && worth >= Money.FromUnits(Milestones[at])) at++;
            return at;
        }

        private void StepRivalMonth(Money mine)
        {
            Fix market = !HasMarket || _rivalIndex <= 0 ? Fix.Zero : Fix.Clamp(Fix.Ratio(_index.Value, _rivalIndex) - Fix.One, WorstMonth, BestMonth);
            _rivalIndex = HasMarket ? _index.Value : 0;
            bool left = false;
            for (int i = _rivals.Count - 1; i >= 0; i--)
            {
                Rival rival = _rivals[i];
                RivalField field = RivalPack.Fields[rival.Field];
                if (rival.Rich == 0)
                {
                    Fix grows = Fix.Clamp(field.Growth + market * field.FollowsMarket + _rivalRng!.NextNormal() * field.Swing, WorstMonth, BestMonth);
                    Money most = HasRichList ? Settings.Rich!.Entry * _macro.Size * Fix.Ratio(9, 10) : MostOther;
                    rival.Worth = Money.Min(most, rival.Worth + rival.Worth * grows + RivalPack.SavesAMonth * _macro.PriceLevel);
                }
                else if (RichOf(rival) == null)
                {
                    Leave(rival, mine);
                    left = true;
                    Tell(Player, NoticeKind.Info, rival.Name + " is no longer on the rich list, and out of your race.", NoticeTopic.Rival);
                    continue;
                }
                rival.Mood -= Math.Sign(rival.Mood);
                if (IsOver(rival, mine) && ++rival.MonthsApart >= MonthsUntilOver)
                {
                    bool beaten = mine > WorthOf(rival);
                    string last = beaten ? Quoted(LineOf(rival, new RivalRemark { Cause = RivalCause.Farewell, Line = Draw(rival, RivalCause.Farewell) })) : "";
                    Leave(rival, mine);
                    left = true;
                    Tell(Player, NoticeKind.Info, beaten ? rival.Name + " gives up the race: " + last : rival.Name + " has moved on to bigger things, and out of your race.", NoticeTopic.Rival);
                    continue;
                }
                if (!IsOver(rival, mine)) rival.MonthsApart = 0;
                Money worth = WorthOf(rival), change = worth - rival.MonthStart;
                rival.MonthStart = worth;
                Money large = Money.Max(LeastToTell * _macro.PriceLevel, worth * Fix.Ratio(rival.Rich == 0 ? 10 : 8, 100));
                if (Words(QuietBetween) && _rivalRng!.Chance(Fix.Ratio(1, 2)))
                {
                    if (change > large) Say(rival, RivalCause.GoodMonth, change);
                    else if (-change > large) Say(rival, RivalCause.BadMonth, -change);
                }
                if (rival.Lots.Count < field.MostBuildings && _rivalRng!.Chance(Fix.Ratio(8, 100))) TakeBuilding(rival, Today);
            }
            if (!left) MeetRival(mine);
            if (!Words(QuietBetween) || Fix.Max(market, -market) < LargeMarketMonth || !_rivalRng!.Chance(Fix.Ratio(1, 2)) || !(AnyRival() is Rival speaker)) return;
            Say(speaker, market > Fix.Zero ? RivalCause.MarketRose : RivalCause.MarketFell, Money.Zero);
        }

        /// <summary>True when one of the two has left the other far behind.</summary>
        private bool IsOver(Rival rival, Money mine)
        {
            Money theirs = WorthOf(rival);
            if (mine > theirs * Fix.FromInt(rival.Place == 2 ? 2 : 4)) return rival.Place < 2 || RichToRace(mine, Fix.One) is RichPerson other && WorthOf(other) > theirs;
            return rival.Place == 0 && theirs > Money.Max(mine, LeastRace * _macro.PriceLevel) * Fix.FromInt(12);
        }

        private void Leave(Rival rival, Money mine)
        {
            _rivals.Remove(rival);
            _pastRivals.Add(new PastRival { Name = rival.Name, Style = rival.Style, Field = rival.Field, MetOn = rival.MetOn, LeftOn = Today, Beaten = mine > WorthOf(rival) });
            if (_pastRivals.Count > PastKept) _pastRivals.RemoveAt(0);
        }

        private void LookWhoLeads(Rival rival, Money mine)
        {
            Money theirs = WorthOf(rival);
            bool turned = rival.IsAhead ? mine > theirs * ClearlyMore : theirs > mine * ClearlyMore;
            if (!turned) return;
            rival.IsAhead = !rival.IsAhead;
            RivalCause cause = rival.IsAhead ? RivalCause.PassedYou : RivalCause.YouPassed;

            // Two fortunes of the same size trade places again and again. That is only news once.
            foreach (RivalRemark item in rival.Remarks)
                if ((item.Cause == RivalCause.PassedYou || item.Cause == RivalCause.YouPassed) && Today.DayNumber - item.On.DayNumber < PassAgainDays) return;
            if (!rival.IsAhead) Sulk(rival);
            Say(rival, cause, theirs);
        }

        private void CompareYears(Money mine)
        {
            Rival? speaker = null;
            foreach (Rival rival in _rivals) if (speaker == null && Today.DayNumber - rival.MetOn.DayNumber > 180) speaker = rival;
            if (speaker != null && _mineAtNewYear > Money.Zero && speaker.YearStart > Money.Zero && mine > Money.Zero)
            {
                bool ahead = Grown(speaker.YearStart, WorthOf(speaker)) > Grown(_mineAtNewYear, mine);
                Say(speaker, ahead ? RivalCause.AheadThisYear : RivalCause.BehindThisYear, Money.Zero);
            }
            _mineAtNewYear = mine;
            foreach (Rival rival in _rivals) rival.YearStart = WorthOf(rival);
        }

        /// <summary>How many times as much it is now. Somebody who began with next to nothing counts as a million times.</summary>
        private static Fix Grown(Money from, Money to) => to.Cents / from.Cents >= 1_000_000 ? Fix.FromInt(1_000_000) : Fix.Ratio(to.Cents, from.Cents);

        // ---- Who they are ----------------------------------------------------------------------------------

        private void MeetRival(Money mine)
        {
            long days = Today.DayNumber - Started.DayNumber;
            if (days < FirstMeeting) return;
            for (int place = 0; place < MostRivals; place++)
            {
                if (_rivals.Exists(rival => rival.Place == place)) continue;
                bool isTime = place == 0 || (place == 1 ? mine >= SecondFrom * _macro.PriceLevel || days >= YearsUntilSecond * 365 : HasRichList && (mine >= ThirdFrom * _macro.PriceLevel || days >= YearsUntilThird * 365));
                if (!isTime) continue;
                if (Meet(place, mine) is Rival met) Say(met, RivalCause.Hello, Money.Zero);
                return; // One new face a month is enough.
            }
        }

        private Rival? Meet(int place, Money mine)
        {
            Rng rng = _rivalRng!;
            Money least = Money.Min(MostOther * Fix.Ratio(1, 20), Money.Max(mine, LeastRace * _macro.PriceLevel));
            Money target = place == 0 ? least * Fix.Ratio(110 + rng.NextBelow(90), 100) : Money.Max(LeastSecond * _macro.PriceLevel, least * Fix.FromInt(6 + (int)rng.NextBelow(10)));
            var rival = new Rival { Place = place, MetOn = Today, YearStart = target, Style = Unlike(RivalPack.Styles.Count, item => item.Style) };
            if (HasRichList && (place == 2 || target >= Settings.Rich!.Entry * _macro.Size * Fix.Ratio(7, 10)))
            {
                RichPerson? person = place == 2 && mine < Settings.Rich!.Entry * _macro.Size * Fix.Ratio(1, 5) ? SomeRich() : RichToRace(mine, place == 1 ? Fix.FromInt(3) : Fix.Ratio(11, 10));
                if (person == null) return null;
                rival.Rich = person.Number;
                rival.FirstName = person.FirstName;
                rival.LastName = person.LastName;
                rival.Birthday = person.Birthday;
                int field = RivalPack.Fields.FindIndex(item => item.Id == (person.Stakes.Count > 0 ? "business" : "property"));
                rival.Field = Math.Max(0, field);
            }
            else
            {
                rival.Field = Unlike(RivalPack.Fields.Count, item => item.Field);
                NameRival(rival);
                // Old enough to have a nephew who starts companies.
                int age = Math.Max(34, Math.Min(80, PlayerPerson.AgeOn(Today) - 6 + (int)rng.NextBelow(13))) + (int)rng.NextBelow(12);
                rival.Birthday = Today.AddDays(-(age * 1_461L / 4) - rng.NextBelow(365));
                rival.Worth = target;
            }
            rival.Number = ++_lastRival;
            rival.MonthStart = rival.YearStart = WorthOf(rival);
            rival.IsAhead = rival.MonthStart > mine;
            _rivals.Add(rival);
            _rivals.Sort((a, b) => a.Place.CompareTo(b.Place));
            for (long left = 1 + rng.NextBelow(RivalPack.Fields[rival.Field].MostBuildings); left > 0; left--) TakeBuilding(rival, Today.AddDays(-400 - (int)rng.NextBelow(2_500)));
            return rival;
        }

        /// <summary>Any of a number of kinds that no rival of today has, if there is one.</summary>
        private int Unlike(int count, Func<Rival, int> of)
        {
            var free = new List<int>();
            for (int i = 0; i < count; i++) if (!_rivals.Exists(rival => of(rival) == i)) free.Add(i);
            return free.Count == 0 ? (int)_rivalRng!.NextBelow(count) : free[(int)_rivalRng!.NextBelow(free.Count)];
        }

        /// <summary>From the same names as the rich list, but never the full name of anyone on it.</summary>
        private void NameRival(Rival rival)
        {
            RichSettings names = Settings.Rich!;
            for (int tries = 0; tries < 200; tries++)
            {
                rival.FirstName = names.FirstNames[(int)_rivalRng!.NextBelow(names.FirstNames.Count)];
                rival.LastName = names.LastNames[(int)_rivalRng.NextBelow(names.LastNames.Count)];
                bool taken = _rich.Exists(person => person.Name == rival.Name) || _pastRivals.Exists(past => past.Name == rival.Name) || _rivals.Exists(other => other.FirstName == rival.FirstName || other.LastName == rival.LastName);
                if (!taken) return;
            }
        }

        /// <summary>True if this person races already, or shares a name with somebody who does.</summary>
        private bool IsRacing(RichPerson person) => _rivals.Exists(rival => rival.Rich == person.Number || rival.FirstName == person.FirstName || rival.LastName == person.LastName);

        private RichPerson? SomeRich()
        {
            List<RichPlace> places = RichList().FindAll(item => !IsRacing(item.Person));
            return places.Count == 0 ? null : places[(int)_rivalRng!.NextBelow(Math.Min(NearListPlace, places.Count))].Person;
        }

        /// <summary>The poorest person on the rich list with at least so many times the player's fortune, or else the richest there is.</summary>
        private RichPerson? RichToRace(Money mine, Fix times)
        {
            RichPerson? found = null;
            foreach (RichPlace item in RichList())
            {
                if (IsRacing(item.Person)) continue;
                if (found == null || item.Worth >= mine * times) found = item.Person;
            }
            return found;
        }

        // ---- Buildings -------------------------------------------------------------------------------------

        /// <summary>Puts a rival's name on a building that belongs to nobody in the game. Most of them stand where the player lives.</summary>
        private void TakeBuilding(Rival rival, GameDate since)
        {
            if (!HasEstate) return;
            Rng rng = _rivalRng!;
            Money most = WorthOf(rival) * Fix.Ratio(35, 100), best = Money.Zero;
            int chosen = -1, city = rng.Chance(Fix.Ratio(80, 100)) ? PlayerPerson.City : (int)rng.NextBelow(Map.HomeCities);
            for (int tries = 0; tries < 40; tries++)
            {
                IReadOnlyList<Lot> lots = Estate.Lots.In(Map.Cities[city].First + (int)rng.NextBelow(MapSettings.PerCity));
                Holding holding = Estate.Of(lots[(int)rng.NextBelow(lots.Count)]);
                if (!CanTake(holding)) continue;
                Money value = Estate.ValueOf(holding);
                if (value > most || value <= best) continue;
                best = value;
                chosen = holding.Lot;
            }
            if (chosen >= 0) rival.Lots.Add(new RivalLot(chosen, since));
        }

        private bool CanTake(Holding holding) =>
            holding.Owner == null && holding.Building >= 0 && Estate.AuctionOf(holding.Lot) == null && Estate.LeasebackOf(holding.Lot) == null && JobOn(holding.Lot) == null && RivalAt(holding.Lot) == null && !IsKnownOwner(holding.Lot);

        /// <summary>What someone well known asks for a building of theirs depends on what they think of the player.</summary>
        private KnownOwner? KnownOwnerOf(int lot)
        {
            if (RivalsRace)
            foreach (Rival rival in _rivals)
                foreach (RivalLot item in rival.Lots)
                    if (item.Lot == lot) return new KnownOwner(item.Since, Fix.Ratio(rival.Mood >= Friendly ? 90 : rival.Mood <= Cold ? 115 : rival.Mood < 0 ? 105 : 100, 100));
            return _buyers?.Known(lot);
        }

        private List<NamedBid> BidsOfRivals(Auction auction, Holding holding)
        {
            var bids = new List<NamedBid>();
            Money value = Estate.ValueOf(holding);
            foreach (Rival rival in RivalsAt(auction))
            {
                // Someone who is angry gets carried away and pays too much.
                Fix keen = Fix.Ratio(95, 100) + Fix.Ratio(Math.Max(0, -rival.Mood), 1_000) + _rivalRng!.NextNormal() * Fix.Ratio(5, 100);
                bids.Add(new NamedBid(rival.Number, Estate.Rounded(value * (keen + Estate.MoodAt(holding)))));
            }
            return bids;
        }

        private Rival? RivalOf(int number) => number == 0 ? null : _rivals.Find(rival => rival.Number == number);

        /// <summary>The player and a rival wanted the same lot, and one of them has it now.</summary>
        private void RivalAuction(Rival rival, Holding holding, bool rivalWon, Money price)
        {
            if (!rivalWon)
            {
                rival.Lost++;
                Feel(rival, -6);
                Sulk(rival);
                if (Words(QuietBetween)) Say(rival, RivalCause.LostAuction, price, holding.Lot);
                return;
            }
            rival.Won++;
            rival.Lots.Add(new RivalLot(holding.Lot, Today));
            if (rival.Rich == 0) rival.Worth = Money.Max(Money.Zero, rival.Worth - Money.Max(Money.Zero, price - Estate.ValueOf(holding)));
            Say(rival, RivalCause.WonAuction, price, holding.Lot);
        }

        /// <summary>Call when somebody in the game gets a lot.</summary>
        private void RivalSold(Person buyer, Holding holding)
        {
            if (!HasRivals) return;
            if (_wantedLot == holding.Lot) _wantedLot = -1;
            Rival? owner = RivalAt(holding.Lot);
            owner?.Lots.RemoveAll(item => item.Lot == holding.Lot);
            if (buyer.Actor != Player || !RivalsRace) return;
            if (owner != null)
            {
                if (owner.Mood < Friendly) Feel(owner, -5);
                Say(owner, RivalCause.YouBoughtTheirs, Money.Zero, holding.Lot);
            }
            else if (Estate.KindOf(holding) is BuildingKind kind && kind.Floors >= TowerFloors && Words(QuietBetween) && AnyRival() is Rival speaker) Say(speaker, RivalCause.Tower, Money.Zero, holding.Lot);
        }

        private void WantLot(int lot)
        {
            _wantedLot = lot;
            _wantedOn = Today;
        }

        /// <summary>An owner who named the player a price does not wait forever, and a rival may have the money.</summary>
        private void LookForWanted()
        {
            if (_wantedLot < 0 || Today.DayNumber - _wantedOn.DayNumber < DaysToHaggle) return;
            int lot = _wantedLot;
            _wantedLot = -1;
            Holding? holding = Estate.Find(lot);
            if (holding == null || !CanTake(holding)) return;
            Money value = Estate.ValueOf(holding);
            foreach (Rival rival in _rivals)
            {
                if (rival.Mood >= Friendly || Today < rival.SulksUntil || WorthOf(rival) * Fix.Ratio(1, 2) < value || rival.Lots.Count >= RivalPack.Fields[rival.Field].MostBuildings) continue;
                if (!_rivalRng!.Chance(RivalPack.Styles[rival.Style].Tries * Fix.Ratio(1, 2))) continue;
                Estate.ForgetTalks(lot);
                rival.Lots.Add(new RivalLot(lot, Today));
                Say(rival, RivalCause.BoughtIt, value, lot);
                return;
            }
        }

        // ---- Words -----------------------------------------------------------------------------------------

        /// <summary>True if nobody said anything for so many days.</summary>
        private bool Words(int days) => Today.DayNumber - _lastWord.DayNumber >= days;

        private Rival? AnyRival() => !RivalsRace || _rivals.Count == 0 ? null : _rivals[(int)_rivalRng!.NextBelow(_rivals.Count)];

        /// <summary>A line they have not used lately, if there is one.</summary>
        private int Draw(Rival rival, RivalCause cause)
        {
            int count = RivalPack.Styles[rival.Style].Lines[(int)cause].Count, line = (int)_rivalRng!.NextBelow(count), last = -1;
            if (cause == RivalCause.Chat)
            {
                if (rival.Told == (1L << count) - 1) rival.Told = 0;
                while ((rival.Told >> line & 1) != 0) line = (line + 1) % count;
                rival.Told |= 1L << line;
                return line;
            }
            for (int tries = 0; tries < count; tries++, line = (line + 1) % count)
                if (!rival.Remarks.Exists(item => item.Cause == cause && item.Line == line)) return line;
            foreach (RivalRemark item in rival.Remarks) if (item.Cause == cause) last = item.Line;
            return line == last ? (line + 1) % count : line;
        }

        private void Say(Rival rival, RivalCause cause, Money amount, int lot = -1)
        {
            var remark = new RivalRemark { Cause = cause, Line = Draw(rival, cause), On = Today, Amount = amount, Lot = lot };
            rival.Remarks.Add(remark);
            if (rival.Remarks.Count > Rival.RemarksKept) rival.Remarks.RemoveAt(0);
            _lastWord = Today;
            Tell(Player, NoticeKind.Info, rival.Name + ": " + Quoted(LineOf(rival, remark)), NoticeTopic.Rival, default, rival.Number);
        }

        private static string Quoted(string text) => "\u201c" + text + "\u201d";

        private void Feel(Rival rival, int change)
        {
            Fix felt = Fix.FromInt(change) * RivalPack.Styles[rival.Style].Temper;
            rival.Mood = Math.Max(-100, Math.Min(100, rival.Mood + (int)(felt.Raw / Fix.Scale)));
        }

        private void Sulk(Rival rival)
        {
            if (RivalPack.Styles[rival.Style].Sulks) rival.SulksUntil = Today.AddDays(SulkDays);
        }

        private CommandCode ApplyToRivals(ActorId actor, RivalCommand command, out string message)
        {
            if (!HasRivals || actor != Player) return Deny("There are no rivals in this world.", out message);
            if (command is RaceRivals race)
            {
                if (race.On == !_rivalsOff) return Deny(race.On ? "You have rivals already." : "You have no rivals now.", out message);
                _rivalsOff = !race.On;
                _rivals.Clear();
                _wantedLot = -1;
                message = race.On ? "Somebody will show up on the first of a month." : "Your rivals leave you alone.";
                return CommandCode.Accepted;
            }
            var answer = (AnswerRival)command;
            Rival? rival = RivalOf(answer.Number);
            RivalRemark? remark = rival?.Open(Today);
            if (rival == null || remark == null) return Deny("There is nothing to answer now.", out message);
            if (answer.Answer != RivalAnswer.Kind && answer.Answer != RivalAnswer.Tease && answer.Answer != RivalAnswer.Nothing) return Deny("That answer does not exist.", out message, CommandCode.OutOfRange);
            remark.Answer = answer.Answer;
            if (answer.Answer == RivalAnswer.Nothing)
            {
                message = "You let it pass.";
                return CommandCode.Accepted;
            }
            bool kind = answer.Answer == RivalAnswer.Kind;
            remark.Reply = (int)_rivalRng!.NextBelow(RivalPack.Styles[rival.Style].Lines[(int)(kind ? RivalCause.Thanks : RivalCause.Stung)].Count);
            Feel(rival, kind ? 12 : -15);
            message = rival.Name + ": " + Quoted(ReplyOf(rival, remark));
            return CommandCode.Accepted;
        }
    }
}
