using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// The richest people in the world. Their fortunes are parts of the game's own companies at today's prices, and
    /// private wealth that grows with the economy. Nothing here ever looks at how the player is doing.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int RichHour = 18;
        private const int LongestAge = 105;
        private static readonly Fix KeptOfSale = Fix.Ratio(80, 100), KeptOfDividend = Fix.Ratio(75, 100);
        private static readonly Fix MostOfCompany = Fix.Ratio(75, 100);
        private static readonly Fix PrivateTail = Fix.Ratio(10, 12), NewcomerTail = Fix.Ratio(10, 15);
        private static readonly Fix WorstMonth = Fix.Ratio(-50, 100), BestMonth = Fix.One, ClearLead = Fix.Ratio(105, 100);
        private static readonly Money MostOther = Money.FromUnits(10_000_000_000_000_000);
        private static readonly Money Trillion = Money.FromUnits(1_000_000_000_000);
        private static readonly int[] PlacesToTell = { 1, 2, 3, 10, 25, 50 };

        private readonly List<RichPerson> _rich = new List<RichPerson>();
        private Rng? _richRng;
        private int _lastRich;
        private long _richIndex;

        /// <summary>The number of the richest person when that was last looked at. Zero is the player, below zero nobody.</summary>
        private int _richest = -1;
        private bool _hadTrillionaire;

        /// <summary>The best place the player was told about, or zero.</summary>
        private int _bestPlaceTold;

        public bool HasRichList => _richRng != null;

        /// <summary>How many people the list has.</summary>
        public int RichListLength => Settings.Rich?.Listed ?? 0;

        private void OpenRich(RichSettings settings)
        {
            _richRng = Rng.ForStream(Seed, "rich");
            _rich.Clear();
            _lastRich = 0;
            var found = new List<(Company Company, long Shares, Money Worth)>();
            foreach (Company company in Companies.Companies)
            {
                if (company.State != CompanyState.Listed || company.Founder >= 0) continue;
                long shares = DrawPart(settings.Families, company, company.Shares);
                if (shares > 0) found.Add((company, shares, Exchange.Cost(Exchange.Listings[company.Listing].Last, shares)));
            }
            found.Sort((a, b) => a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : a.Company.Listing.CompareTo(b.Company.Listing));
            int most = Math.Max(0, settings.LastNames.Count - settings.PrivateFamilies);
            for (int i = 0; i < found.Count && i < most; i++) AddFamily(found[i].Company, found[i].Shares, found[i].Worth);
            for (int i = 0; i < settings.PrivateFamilies; i++)
                AddFamily(null, 0, Money.Min(settings.PrivateMost, settings.PrivateLeast * Tail(PrivateTail, Fix.FromInt(100))) * _macro.Size);
            FillRichList();
            foreach (RichPerson person in _rich) person.MonthStart = WorthOf(person);
            _richIndex = _index.Value;
            _richest = _rich.Count == 0 ? -1 : RichList()[0].Person.Number;
        }

        private void SyncRich(StateSync s)
        {
            bool open = s.Value("open", HasRichList);
            if (!open)
            {
                // A game saved before there was a rich list.
                if (s.Loading && Settings.Rich != null && HasMarket) OpenRich(Settings.Rich);
                return;
            }
            if (Settings.Rich == null) throw new ArgumentException("This save has a rich list, but these settings have none.");
            _richRng ??= Rng.ForStream(Seed, "rich");
            s.Group("random", _richRng.Sync);
            _lastRich = s.Value("last_number", _lastRich);
            _richIndex = s.Value("index", _richIndex);
            _richest = s.Value("richest", _richest);
            _hadTrillionaire = s.Value("had_trillionaire", _hadTrillionaire);
            _bestPlaceTold = s.Value("best_place_told", _bestPlaceTold);
            s.List("people", _rich, RichPerson.Sync);
        }

        // ---- What they own ---------------------------------------------------------------------------------

        /// <summary>By the same rules as anyone's net worth: shares at their last price, and everything else.</summary>
        public Money WorthOf(RichPerson person)
        {
            Money total = person.Other;
            foreach (FamilyStake stake in person.Stakes) total += Exchange.Cost(Exchange.Listings[stake.Listing].Last, stake.Shares);
            return total;
        }

        /// <summary>The richest first. The player is not among them.</summary>
        public List<RichPlace> RichList()
        {
            var places = new List<RichPlace>(_rich.Count);
            foreach (RichPerson person in _rich) places.Add(new RichPlace(person, WorthOf(person)));
            places.Sort((a, b) => a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : a.Person.Number.CompareTo(b.Person.Number));
            return places;
        }

        /// <summary>The place in the world of someone with this much, starting at 1. Below the list it is an estimate from how wealth is spread.</summary>
        public long PlaceOf(Money worth)
        {
            if (!HasRichList) return 0;
            int richer = 0;
            Money last = Money.Zero;
            foreach (RichPerson person in _rich)
            {
                Money theirs = WorthOf(person);
                if (theirs > worth) richer++;
                if (last == Money.Zero || theirs < last) last = theirs;
            }
            return richer < _rich.Count || _rich.Count == 0 ? richer + 1 : Math.Max(_rich.Count + 1, EstimatedPlace(worth, last));
        }

        private long EstimatedPlace(Money worth, Money last)
        {
            RichSettings settings = Settings.Rich!;
            List<WealthStep> steps = settings.Steps;
            Fix size = _macro.Size;
            Money lowest = steps[0].Worth * size;
            if (worth < lowest)
            {
                // Nearly everyone has something. The last places are for people who owe more than they own.
                if (worth >= Money.Zero) return Between(settings.Adults * 95 / 100, steps[0].People, Fix.Ratio(worth.Cents, lowest.Cents));
                return Between(settings.Adults * 95 / 100, settings.Adults, Fix.Min(Fix.One, Fix.Ratio(Math.Min(-worth.Cents, lowest.Cents * 100), lowest.Cents * 100)));
            }
            for (int i = 0; i < steps.Count; i++)
            {
                bool top = i == steps.Count - 1;
                Money from = steps[i].Worth * size, to = top ? last : steps[i + 1].Worth * size;
                if (!top && worth >= to) continue;
                if (to <= from) return _rich.Count + 1;
                long most = steps[i].People, fewest = top ? _rich.Count : steps[i + 1].People;
                Fix along = FixMath.Ln(Fix.Ratio(worth.Cents, from.Cents)) / FixMath.Ln(Fix.Ratio(to.Cents, from.Cents));
                return WideMath.MulDiv(most, FixMath.Exp(-FixMath.Ln(Fix.Ratio(most, fewest)) * Fix.Min(Fix.One, along)).Raw, Fix.Scale) + 1;
            }
            return _rich.Count + 1;
        }

        private static long Between(long from, long to, Fix share) => from + WideMath.MulDiv(to - from, share.Raw, Fix.Scale);

        // ---- As time passes --------------------------------------------------------------------------------

        private void StepRich()
        {
            if (!HasRichList || _clock.Hour != RichHour) return;
            MakeRoomForOwners();
            if (Today.Day == 1) StepRichMonth(Settings.Rich!);
            TellPlace();
        }

        /// <summary>
        /// When people with a brokerage account have bought nearly all of a company, the family sold to them as well. A company that
        /// buys back its own shares for years buys from the family too, which could otherwise end up with more shares than there are.
        /// </summary>
        private void MakeRoomForOwners()
        {
            foreach (Company company in Companies.Companies)
            {
                Fix bought = Fix.Zero;
                foreach (BrokerAccount account in Broker.Accounts) bought += PartOf(account, company);
                long families = 0;
                foreach (RichPerson person in _rich)
                    foreach (FamilyStake stake in person.Stakes)
                        if (stake.Listing == company.Listing) families += stake.Shares;
                if (families == 0) continue;
                long room = WideMath.MulDiv(company.Shares, Fix.Min(MostOfCompany, Fix.One - Fix.Min(Fix.One, bought)).Raw, Fix.Scale);
                if (families <= room) continue;
                foreach (RichPerson person in _rich)
                    foreach (FamilyStake stake in person.Stakes)
                        if (stake.Listing == company.Listing) Sell(person, stake, stake.Shares - WideMath.MulDiv(stake.Shares, room, families));
                DropEmptyStakes();
            }
        }

        private void Sell(RichPerson person, FamilyStake stake, long shares)
        {
            if (shares <= 0) return;
            stake.Shares -= shares;
            Earn(person, Exchange.Cost(Exchange.Listings[stake.Listing].Last, shares) * KeptOfSale);
        }

        private static void Earn(RichPerson person, Money amount) => person.Other = Money.Min(MostOther, Money.Max(Money.Zero, person.Other + amount));

        private void DropEmptyStakes()
        {
            foreach (RichPerson person in _rich) person.Stakes.RemoveAll(stake => stake.Shares <= 0);
        }

        private void StepRichMonth(RichSettings settings)
        {
            Fix market = _richIndex <= 0 ? Fix.Zero : Fix.Clamp(Fix.Ratio(_index.Value, _richIndex) - Fix.One, WorstMonth, BestMonth);
            _richIndex = _index.Value;
            Fix month = Fix.Ratio(1, 12);
            foreach (RichPerson person in _rich)
            {
                Money dividends = Money.Zero;
                foreach (FamilyStake stake in person.Stakes)
                {
                    dividends += Exchange.Cost(Companies.At(stake.Listing)!.Dividend, stake.Shares) * Fix.Ratio(1, 3);
                    Sell(person, stake, WideMath.MulDiv(stake.Shares, (settings.SellsPerYear * month).Raw, Fix.Scale));
                }
                Fix grows = Fix.Clamp(market * settings.FollowsMarket + settings.PrivateGrowth * month + _richRng!.NextNormal() * settings.PrivateSwing, WorstMonth, BestMonth);
                Earn(person, person.Other * grows + dividends * KeptOfDividend);
                Earn(person, -(WorthOf(person) * (settings.SpendsPerYear * month)));
            }
            DropEmptyStakes();
            for (int i = _rich.Count - 1; i >= 0; i--)
                if (_rich[i].Birthday.Month == Today.Month && _richRng!.Chance(ChanceToDie(_rich[i].AgeOn(Today)))) Inherit(_rich[i], settings);
            if (Today.Month == 1 && _richRng!.Chance(settings.NewcomersPerYear)) AddNewcomer(settings);
            FillRichList();
            FollowRichest();
            foreach (RichPerson person in _rich) person.MonthStart = WorthOf(person);
        }

        private static Fix ChanceToDie(int age) =>
            age >= LongestAge ? Fix.One : age >= 95 ? Fix.Ratio(28, 100) : age >= 85 ? Fix.Ratio(12, 100) : age >= 75 ? Fix.Ratio(4, 100) : age >= 65 ? Fix.Ratio(13, 1_000) : age >= 50 ? Fix.Ratio(5, 1_000) : Fix.Ratio(1, 1_000);

        /// <summary>The fortune goes to the children in equal parts, after tax and gifts to good causes.</summary>
        private void Inherit(RichPerson late, RichSettings settings)
        {
            _rich.Remove(late);
            int age = late.AgeOn(Today);
            int heirs = age < 40 ? 1 : _richRng!.Chance(Fix.Ratio(35, 100)) ? 1 : _richRng.Chance(Fix.Ratio(60, 100)) ? 2 : 3;
            Fix kept = Fix.One - settings.EstateTax;
            Money worth = WorthOf(late);
            for (int i = 0; i < heirs; i++)
            {
                int years = Math.Max(20, age - 22 - (int)_richRng!.NextBelow(14));
                RichPerson heir = AddPerson(late.LastName, late.Source, years);
                Earn(heir, late.Other * kept * Fix.Ratio(1, heirs));
                foreach (FamilyStake stake in late.Stakes)
                {
                    long shares = WideMath.MulDiv(stake.Shares, kept.Raw, Fix.Scale * heirs);
                    if (shares > 0) heir.Stakes.Add(new FamilyStake { Listing = stake.Listing, Shares = shares });
                }
            }
            AnnounceRich(late.Name + " has died at " + age + ". " + (heirs == 1 ? "One heir shares" : heirs == 2 ? "Two heirs share" : "Three heirs share") + " a fortune of " + worth.Said);
        }

        /// <summary>Leaves exactly as many people as the list has: the richest of them, with new ones for those who lost too much.</summary>
        private void FillRichList()
        {
            RichSettings settings = Settings.Rich!;
            Money entry = settings.Entry * _macro.Size;
            _rich.RemoveAll(person => WorthOf(person) < entry);
            while (_rich.Count < settings.Listed) AddNewcomer(settings);
            if (_rich.Count == settings.Listed) return;
            List<RichPlace> places = RichList();
            for (int i = settings.Listed; i < places.Count; i++) _rich.Remove(places[i].Person);
        }

        private void AddNewcomer(RichSettings settings)
        {
            Money least = settings.Entry * _macro.Size, entry = MostOther;
            foreach (RichPerson person in _rich) entry = Money.Min(entry, WorthOf(person));
            if (_rich.Count < settings.Listed || entry < least) entry = least;
            RichPerson added = AddPerson(FreeLastName(), settings.Sources[(int)_richRng!.NextBelow(settings.Sources.Count)], 32 + (int)_richRng.NextBelow(35));
            Earn(added, entry * Tail(NewcomerTail, Fix.FromInt(6)));
        }

        /// <summary>Whoever built a company that joins the market still owns a big part of it, and may be one of the richest people there are.</summary>
        private void AddFounder(Company company, long unsold)
        {
            if (!HasRichList || company.Founder >= 0) return;
            long shares = DrawPart(Settings.Rich!.Founders, company, Math.Max(0, unsold));
            if (shares <= 0) return;
            RichPerson founder = AddPerson(FreeLastName(), company.Settings.Name, 32 + (int)_richRng!.NextBelow(35));
            founder.Stakes.Add(new FamilyStake { Listing = company.Listing, Shares = shares });
            founder.MonthStart = WorthOf(founder);
            FillRichList();
            for (int i = 0; i < _rich.Count; i++)
                if (_rich[i] == founder) AnnounceRich(founder.Name + ", the founder of " + company.Settings.Name + ", joins the rich list with " + founder.MonthStart.Said);
        }

        // ---- Companies change under them -------------------------------------------------------------------

        private void SplitStakes(int listing, int parts, bool merge)
        {
            foreach (RichPerson person in _rich)
                foreach (FamilyStake stake in person.Stakes)
                    if (stake.Listing == listing) stake.Shares = merge ? stake.Shares / parts : stake.Shares * parts;
            DropEmptyStakes();
        }

        private void EndStakes(int listing, long perShare)
        {
            foreach (RichPerson person in _rich)
            {
                foreach (FamilyStake stake in person.Stakes)
                {
                    if (stake.Listing != listing) continue;
                    Earn(person, Exchange.Cost(perShare, stake.Shares) * KeptOfSale);
                    stake.Shares = 0;
                }
            }
            DropEmptyStakes();
        }

        // ---- People ----------------------------------------------------------------------------------------

        private long DrawPart(List<FamilyPart> parts, Company company, long most)
        {
            Money worth = Exchange.Cost(Exchange.Listings[company.Listing].Last, company.Shares);
            foreach (FamilyPart part in parts)
            {
                if (worth < part.From * _macro.Size) continue;
                if (!_richRng!.Chance(part.Chance)) return 0;
                Fix share = part.Least + (part.Most - part.Least) * Fix.FromRaw(_richRng.NextBelow(Fix.Scale));
                return Math.Min(most, WideMath.MulDiv(company.Shares, share.Raw, Fix.Scale));
            }
            return 0;
        }

        /// <summary>One, two or three people of one family, who share a fortune.</summary>
        private void AddFamily(Company? company, long shares, Money worth)
        {
            RichSettings settings = Settings.Rich!;
            Rng rng = _richRng!;
            string name = FreeLastName(), source = company == null ? settings.Sources[(int)rng.NextBelow(settings.Sources.Count)] : company.Settings.Name;
            int members = rng.Chance(Fix.Ratio(45, 100)) ? 1 : rng.Chance(Fix.Ratio(64, 100)) ? 2 : 3;
            int oldest = 45 + (int)rng.NextBelow(40);
            Money other = company == null ? worth : worth * (Fix.Ratio(10, 100) + Fix.FromRaw(rng.NextBelow(Fix.Scale / 4)));
            Fix left = Fix.One;
            for (int i = 0; i < members; i++)
            {
                int behind = members - i;
                Fix part = behind == 1 ? left : left * Fix.Ratio(70 + rng.NextBelow(61), 100 * behind);
                left -= part;
                RichPerson person = AddPerson(name, source, Math.Max(24, oldest - (i == 0 ? 0 : (int)rng.NextBelow(32))));
                Earn(person, other * part);
                long mine = WideMath.MulDiv(shares, part.Raw, Fix.Scale);
                if (mine > 0) person.Stakes.Add(new FamilyStake { Listing = company!.Listing, Shares = mine });
            }
        }

        private RichPerson AddPerson(string lastName, string source, int age)
        {
            var person = new RichPerson
            {
                Number = ++_lastRich, LastName = lastName, FirstName = FreeFirstName(lastName), Source = source,
                Birthday = Today.AddDays(-(age * 1_461L / 4) - _richRng!.NextBelow(365)),
            };
            _rich.Add(person);
            return person;
        }

        /// <summary>The last name fewest people on the list have, so that people who share one are a family.</summary>
        private string FreeLastName() => LeastUsed(Settings.Rich!.LastNames, (person, name) => person.LastName == name);
        private string FreeFirstName(string lastName) => LeastUsed(Settings.Rich!.FirstNames, (person, name) => person.FirstName == name, lastName);

        private string LeastUsed(List<string> names, Func<RichPerson, string, bool> uses, string lastName = "")
        {
            var best = new List<string>();
            int fewest = int.MaxValue;
            foreach (string name in names)
            {
                int used = 0;
                foreach (RichPerson person in _rich)
                    if (uses(person, name)) used += person.LastName == lastName ? 1_000 : 1;
                if (used > fewest) continue;
                if (used < fewest) best.Clear();
                fewest = used;
                best.Add(name);
            }
            return best[(int)_richRng!.NextBelow(best.Count)];
        }

        /// <summary>1 or more: usually little above it, now and then many times it, the way large fortunes are spread.</summary>
        private Fix Tail(Fix power, Fix most) => Fix.Min(most, FixMath.Exp(-FixMath.Ln(Fix.FromRaw(1_000_000 + _richRng!.NextBelow(Fix.Scale - 1_000_000))) * power));

        // ---- News ------------------------------------------------------------------------------------------

        private void AnnounceRich(string text) => _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.RichNews, default, -1, text));

        private void FollowRichest()
        {
            RichPlace first = RichList()[0];
            Money mine = NetWorthOf(PlayerPerson);
            bool isPlayer = mine >= first.Worth;
            int richest = isPlayer ? 0 : first.Person.Number;

            // Two fortunes of nearly the same size would trade places every month.
            RichPerson? old = _rich.Find(person => person.Number == _richest);
            if (!isPlayer && old != null && first.Worth < WorthOf(old) * ClearLead) richest = _richest;
            if (richest != _richest && !isPlayer) AnnounceRich(first.Person.Name + " is now the richest person in the world, with " + first.Worth.Said);
            _richest = richest;
            if (_hadTrillionaire || (isPlayer ? mine : first.Worth) < Trillion) return;
            _hadTrillionaire = true;
            if (isPlayer) Tell(Player, NoticeKind.Info, "You are the first trillionaire in the world.", NoticeTopic.Rich);
            else AnnounceRich(first.Person.Name + " becomes the first trillionaire in the world");
        }

        /// <summary>Tells the player about each better place on the list once.</summary>
        private void TellPlace()
        {
            long place = PlaceOf(NetWorthOf(PlayerPerson));
            foreach (int step in PlacesToTell)
            {
                if (place > step || step > RichListLength) continue;
                if (_bestPlaceTold != 0 && _bestPlaceTold <= step) return;
                _bestPlaceTold = step;
                Tell(Player, NoticeKind.Info, step == 1 ? "You are the richest person in the world." : "You are now number " + place.ToString(CultureInfo.InvariantCulture) + " on the rich list.", NoticeTopic.Rich);
                return;
            }
        }
    }
}
