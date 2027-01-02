using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something that carries the name of whoever pays for it, from a bench to a whole hospital. Everything about it comes from the era pack.</summary>
    public sealed class GiftKind
    {
        public string Id = "";

        /// <summary>What the money pays for.</summary>
        public string Name = "";
        public string About = "";

        /// <summary>What the sign says after the name.</summary>
        public string Sign = "";

        /// <summary>What it costs when the game begins.</summary>
        public Money Price;

        /// <summary>How long it takes until it is open.</summary>
        public int Days;

        /// <summary>How much a town thinks of somebody for as long as the name stays on it, in points.</summary>
        public int Lasting;

        /// <summary>What people read on the day it opens. {sign} is the whole name and {place} is where it is.</summary>
        public string Opening = "";

        /// <summary>A building of its own, which stands on the map of its city.</summary>
        public bool IsBuilding;

        /// <summary>For the whole country, so it belongs to no city and there is only one.</summary>
        public bool IsCountry;
    }

    /// <summary>A kind of place that lives from gifts. Every city has one of each.</summary>
    public sealed class CauseKind
    {
        public string Id = "";

        /// <summary>How a page is called, and how a sentence goes on, such as "the children's hospital in Chicago".</summary>
        public string Name = "";
        public string Place = "";

        /// <summary>The kind of neighborhood where a new building of this kind goes, if there is room.</summary>
        public string Near = "";
        public string About = "";
        public List<GiftKind> Gifts { get; } = new List<GiftKind>();

        /// <summary>What people there write to somebody whose name is on a wall.</summary>
        public List<string> Letters { get; } = new List<string>();
        public GiftKind? Find(string id) => Gifts.Find(gift => gift.Id == id);
    }

    /// <summary>The places that somebody can give to, and how a large gift may be paid.</summary>
    public sealed class GivingSettings
    {
        public List<CauseKind> Causes { get; } = new List<CauseKind>();

        /// <summary>The smallest gift without a name on anything.</summary>
        public Money Least;

        /// <summary>From this price on a gift may be promised and paid over <see cref="PledgeYears"/> years.</summary>
        public Money PledgeFrom;
        public int PledgeYears = 5;

        /// <summary>How long a place waits for a part that is due before it takes the name down.</summary>
        public int PledgeWaits = 60;

        /// <summary>Gifts from this size on are in the news.</summary>
        public Money NewsFrom;
        public CauseKind? Find(string id) => Causes.Find(cause => cause.Id == id);
    }

    /// <summary>A gift with a name on it.</summary>
    public sealed class NamedGift
    {
        public int Number { get; internal set; }
        public ActorId Giver { get; internal set; }
        public string Cause { get; internal set; } = "";
        public string Gift { get; internal set; } = "";

        /// <summary>The city, or -1 for a gift to the whole country.</summary>
        public int City { get; internal set; } = -1;

        /// <summary>Whose name is on it.</summary>
        public string Name { get; internal set; } = "";
        public GameDate Given { get; internal set; }
        public GameDate Opens { get; internal set; }
        public bool IsOpen { get; internal set; }
        public Money Price { get; internal set; }
        public Money Paid { get; internal set; }

        /// <summary>The day on which the next part of a promise is due. It means nothing once everything is paid.</summary>
        public GameDate NextDue { get; internal set; }

        /// <summary>For a building: the neighborhood and the block that was a park before, or -1 where the city had no room left.</summary>
        public int Neighborhood { get; internal set; } = -1;
        public int Block { get; internal set; } = -1;

        public Money Owed => Price - Paid;
        public bool IsOnMap => Block >= 0;

        internal static NamedGift Sync(StateSync s, NamedGift gift)
        {
            gift ??= new NamedGift();
            gift.Number = s.Value("number", gift.Number);
            gift.Giver = new ActorId(s.Value("giver", gift.Giver.Value));
            gift.Cause = s.Value("cause", gift.Cause);
            gift.Gift = s.Value("gift", gift.Gift);
            gift.City = s.Value("city", gift.City);
            gift.Name = s.Value("name", gift.Name);
            gift.Given = s.Value("given", gift.Given);
            gift.Opens = s.Value("opens", gift.Opens);
            gift.IsOpen = s.Value("is_open", gift.IsOpen);
            gift.Price = s.Value("price", gift.Price);
            gift.Paid = s.Value("paid", gift.Paid);
            gift.NextDue = s.Value("next_due", gift.NextDue);
            gift.Neighborhood = s.Value("neighborhood", gift.Neighborhood);
            gift.Block = s.Value("block", gift.Block);
            return gift;
        }
    }

    /// <summary>Everybody who remembers how somebody did business with them.</summary>
    public enum TrustGroup
    {
        /// <summary>Owners who sell a building or a business.</summary>
        Sellers = 0,
        Builders = 1,

        /// <summary>People who work in the person's businesses.</summary>
        Staff = 2,
        Tenants = 3,

        /// <summary>Everybody else, from neighbors to newspapers.</summary>
        Town = 4,
    }

    /// <summary>What people remember. The order never changes, because saves keep a date for each.</summary>
    public enum DeedKind
    {
        PaidTheAsk = 0,
        ClosedADeal = 1,
        Insulted = 2,
        PaidABuilder = 3,
        PaidLate = 4,
        LeftUnpaid = 5,
        PaidWell = 6,
        PaidBadly = 7,
        OpenedAPlace = 8,
        HadAStrike = 9,
        ClosedAPlace = 10,
        ClosedABusiness = 11,
        KeptItUp = 12,
        Renovated = 13,
        LetItRot = 14,
        AskedTooMuch = 15,
        Gave = 16,
        NameOpened = 17,
        BrokeAPromise = 18,
        LostABank = 19,
    }

    /// <summary>One thing that people remember.</summary>
    public sealed class Deed
    {
        public DeedKind Kind { get; internal set; }
        public TrustGroup Group { get; internal set; }
        public GameDate Date { get; internal set; }
        public string Text { get; internal set; } = "";

        /// <summary>How much it changed what the group thought, in points.</summary>
        public Fix Change { get; internal set; }

        internal static Deed Sync(StateSync s, Deed deed)
        {
            deed ??= new Deed();
            deed.Kind = (DeedKind)s.Value("kind", (int)deed.Kind);
            deed.Group = (TrustGroup)s.Value("group", (int)deed.Group);
            deed.Date = s.Value("date", deed.Date);
            deed.Text = s.Value("text", deed.Text);
            deed.Change = s.Value("change", deed.Change);
            return deed;
        }
    }

    /// <summary>What others think of one person, and what that person gave away.</summary>
    public sealed class GoodName
    {
        public const int Groups = 5, Kinds = 20;

        public ActorId Actor { get; internal set; }

        /// <summary>For each group, from -100 to 100. Everybody begins at zero.</summary>
        internal readonly Fix[] Trust = new Fix[Groups];

        /// <summary>For each kind of deed, the day it last counted.</summary>
        internal readonly GameDate[] Last = new GameDate[Kinds];

        /// <summary>The newest last.</summary>
        public List<Deed> Deeds { get; } = new List<Deed>();

        /// <summary>Everything ever given, and how often.</summary>
        public Money Given { get; internal set; }
        public int Times { get; internal set; }

        /// <summary>Given since <see cref="Since"/>. Ten small gifts in a month count like one large one.</summary>
        internal Money Lately;
        internal GameDate Since;

        internal static GoodName Sync(StateSync s, GoodName name)
        {
            name ??= new GoodName();
            name.Actor = new ActorId(s.Value("actor", name.Actor.Value));
            for (int i = 0; i < Groups; i++) name.Trust[i] = s.Value("trust_" + i, name.Trust[i]);
            for (int i = 0; i < Kinds; i++) name.Last[i] = s.Value("last_" + i, name.Last[i]);
            s.List("deeds", name.Deeds, Deed.Sync);
            name.Given = s.Value("given", name.Given);
            name.Times = s.Value("times", name.Times);
            name.Lately = s.Value("lately", name.Lately);
            name.Since = s.Value("since", name.Since);
            return name;
        }
    }
}
