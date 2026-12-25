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
    }

    /// <summary>Something that happened to one person, in words ready to show. The simulation never reads these back.</summary>
    public readonly struct Notice
    {
        public readonly ActorId Actor;
        public readonly NoticeKind Kind;
        public readonly string Text;

        public Notice(ActorId actor, NoticeKind kind, string text)
        {
            Actor = actor;
            Kind = kind;
            Text = text;
        }
    }
}
