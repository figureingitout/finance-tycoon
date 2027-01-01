namespace Tycoon.Sim.Core
{
    public enum NoticeKind
    {
        /// <summary>Good or neutral news that needs nothing from the player.</summary>
        Info = 1,

        /// <summary>Money arrived.</summary>
        Income = 2,

        /// <summary>Money went out, or a payment is coming up.</summary>
        Payment = 3,

        /// <summary>Something the player should look at soon, such as a lost job or an unpaid bill.</summary>
        Urgent = 4,

        /// <summary>An ordinary bill that was paid. It only shows up in totals, such as the summary of time away.</summary>
        Quiet = 5,
    }

    /// <summary>The part of life a notice is about, so that a screen can open the right page.</summary>
    public enum NoticeTopic
    {
        Other = 0,
        Work = 1,
        Study = 2,
        Living = 3,
        Debts = 4,
        Taxes = 5,
        Orders = 6,
        Dividends = 7,
        Margin = 8,

        /// <summary>Interest from bonds.</summary>
        Interest = 9,

        /// <summary>A business the person owns. The notice's listing is the number of the business.</summary>
        OwnBusiness = 10,

        /// <summary>News about a good. Nobody gets a notice of it; it only sorts the news.</summary>
        Goods = 11,

        /// <summary>Goods that the person keeps or has on the way.</summary>
        Storage = 12,

        /// <summary>News about a route. Nobody gets a notice of it; it only sorts the news.</summary>
        Freight = 13,

        /// <summary>A lot the person owns or bid for. The notice's listing is the number of the lot.</summary>
        Property = 14,

        /// <summary>A bank the person owns. The notice's listing is the number of the bank.</summary>
        Bank = 15,

        /// <summary>News from another country. Nobody gets a notice of it; it only sorts the news.</summary>
        Abroad = 16,

        /// <summary>The list of the richest people in the world.</summary>
        Rich = 17,

        /// <summary>What the run was started for.</summary>
        Goal = 18,

        /// <summary>An achievement. Nobody gets a notice of it; it only sorts the news.</summary>
        Achievement = 19,

        /// <summary>A partner, a child, or anything the family decided.</summary>
        Family = 20,

        /// <summary>A recession, a boom or anything else that happens to the whole country, a line of business or a city.</summary>
        World = 21,

        /// <summary>A price the player wanted to hear about. Nobody gets a notice of it; it only sorts the news.</summary>
        PriceAlert = 22,

        /// <summary>A trip to another city.</summary>
        Travel = 23,

        /// <summary>An office the person has. The notice's listing is the number of the state.</summary>
        Offices = 24,

        /// <summary>A year that ended. Nobody gets a notice of it; it only sorts the news.</summary>
        Year = 25,

        /// <summary>Something a rival said. The notice's listing is the number of the rival.</summary>
        Rival = 26,

        /// <summary>Something that asks for an answer, or what came of one. The notice's listing is the number of the choice.</summary>
        Choice = 27,

        /// <summary>The player reached a weekly goal. Never comes from the simulation.</summary>
        Weekly = 28,

        /// <summary>Boats, cars and other fancy things.</summary>
        Things = 29,

        /// <summary>The player's own hedge fund: clients, fees and trouble.</summary>
        Fund = 30,

        /// <summary>A visit to a casino.</summary>
        Casino = 31,

        /// <summary>The player's own asset manager and its ETFs.</summary>
        Etfs = 32,

        /// <summary>Gifts to hospitals, schools and other places. The notice's listing is the number of the gift.</summary>
        Giving = 40,

        /// <summary>A project that takes years, such as an own island. The notice's listing is its number.</summary>
        Giants = 41,
    }

    /// <summary>Something that happened to one person, in words ready to show. The simulation never reads these back.</summary>
    public readonly struct Notice
    {
        public readonly ActorId Actor;
        public readonly NoticeKind Kind;
        public readonly string Text;
        public readonly NoticeTopic Topic;

        /// <summary>Money that came in or went out, or zero.</summary>
        public readonly Money Amount;

        /// <summary>The listed company it is about, or -1. For <see cref="NoticeTopic.OwnBusiness"/>, the business. For <see cref="NoticeTopic.Property"/>, the lot.</summary>
        public readonly int Listing;

        public Notice(ActorId actor, NoticeKind kind, string text, NoticeTopic topic, Money amount = default, int listing = -1)
        {
            Actor = actor;
            Kind = kind;
            Text = text;
            Topic = topic;
            Amount = amount;
            Listing = listing;
        }
    }
}
