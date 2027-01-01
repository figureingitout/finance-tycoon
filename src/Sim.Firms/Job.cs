using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>One step of putting up a building.</summary>
    public sealed class BuildStage
    {
        public string Name = "";

        /// <summary>Its part of the work and of the price.</summary>
        public Fix Share;

        /// <summary>The goods that are used in this step and in no other.</summary>
        public List<int> Uses { get; } = new List<int>();
    }

    /// <summary>What a client wants done. The engine of businesses only needs to know where the work starts.</summary>
    public enum JobWork
    {
        /// <summary>A new building from the ground up.</summary>
        New = 0,

        /// <summary>Better fittings in a building that stands. It needs no permit.</summary>
        Renovation = 1,

        /// <summary>More floors on top of a building that stands.</summary>
        Floors = 2,

        /// <summary>Something new beside or below a building that stands, such as a side wing or a pool.</summary>
        Addition = 3,

        /// <summary>Something that is only fitted, such as solar panels. It needs no permit.</summary>
        Fitting = 4,
    }

    public enum JobState
    {
        /// <summary>Builders can still name a price.</summary>
        Bidding = 0,

        /// <summary>The bids are in and the client has to choose.</summary>
        Choosing = 1,

        /// <summary>The city looks at the plans.</summary>
        Permit = 2,
        Building = 3,
    }

    /// <summary>How much faster than usual a client wants the work done.</summary>
    public enum JobPace
    {
        Usual = 0,

        /// <summary>The crews work evenings and weekends.</summary>
        Overtime = 1,

        /// <summary>Several crews take turns and never stop.</summary>
        DayAndNight = 2,
    }

    /// <summary>What one builder asks for a job.</summary>
    public readonly struct JobBid
    {
        /// <summary>The number of the business, or 0 for a builder the game does not follow.</summary>
        public readonly int Firm;
        public readonly string Name;
        public readonly Money Price;
        public readonly int Days;

        /// <summary>How well it builds and how often it is on time. 1 is usual.</summary>
        public readonly Fix Standing;

        public JobBid(int firm, string name, Money price, int days, Fix standing)
        {
            Firm = firm;
            Name = name;
            Price = price;
            Days = days;
            Standing = standing;
        }

        internal static JobBid Sync(StateSync s, JobBid b) => new JobBid(s.Value("firm", b.Firm), s.Value("name", b.Name ?? ""), s.Value("price", b.Price), s.Value("days", b.Days), s.Value("standing", b.Standing));
    }

    /// <summary>A building that somebody wants put up, from the first bid to the last payment.</summary>
    public sealed class Job
    {
        public int Number { get; internal set; }

        /// <summary>The lot on the map and what will stand there. The engine of businesses only passes them on.</summary>
        public int Lot { get; internal set; }
        public int Building { get; internal set; }
        public int Area { get; internal set; }
        public JobWork Work { get; internal set; }

        /// <summary>The finish that is wanted, the number of new floors or the thing that is added. Nothing for a new building.</summary>
        public int Goal { get; internal set; }

        /// <summary>For a new building: the look that was ordered, or -1 to leave it to chance.</summary>
        public int Style { get; internal set; } = -1;

        /// <summary>The first stage this work needs. A renovation has no foundation.</summary>
        public int First { get; internal set; }
        public string Name { get; internal set; } = "";
        public int Region { get; internal set; }

        /// <summary>The person who pays, or null for one of the many clients the game does not follow.</summary>
        public ActorId? Client { get; internal set; }
        public AccountId ClientAccount { get; internal set; }
        public JobState State { get; internal set; }

        /// <summary>The day the bids are opened, the last day to choose, the day the permit comes or the day the materials are there.</summary>
        public GameDate Next { get; internal set; }
        public List<JobBid> Bids { get; } = new List<JobBid>();

        /// <summary>True when an earlier builder went bankrupt. The price then covers the stages from this one on.</summary>
        public bool IsResumed { get; internal set; }
        public int From { get; internal set; }

        /// <summary>What a job with all stages would cost with usual builders in the prices of the era's first year.</summary>
        public Money Value { get; internal set; }

        /// <summary>The days that the work takes when all goes well.</summary>
        public int UsualDays { get; internal set; }

        // ---- Once a builder is chosen ----
        public int Firm { get; internal set; }
        public string Builder { get; internal set; } = "";
        public Fix Standing { get; internal set; }
        public Money Price { get; internal set; }
        public Money Paid { get; internal set; }
        public GameDate Started { get; internal set; }
        public GameDate Due { get; internal set; }
        public int Stage { get; internal set; }

        /// <summary>How much of this stage is done.</summary>
        public Fix Done { get; internal set; }

        /// <summary>The first day on which the client could not pay for a finished stage.</summary>
        public GameDate UnpaidSince { get; internal set; }
        public bool Unpaid { get; internal set; }

        /// <summary>What the client pays extra for. The price already holds the extra money.</summary>
        public JobPace Pace { get; internal set; }

        internal static Job Sync(StateSync s, Job j)
        {
            j ??= new Job();
            j.Number = s.Value("number", j.Number);
            j.Lot = s.Value("lot", j.Lot);
            j.Building = s.Value("building", j.Building);
            j.Area = s.Value("area", j.Area);
            j.Work = (JobWork)s.Value("work", (int)j.Work);
            j.Goal = s.Value("goal", j.Goal);
            j.Style = s.Value("style", j.Style);
            j.First = s.Value("first", j.First);
            j.Name = s.Value("name", j.Name);
            j.Region = s.Value("region", j.Region);
            long client = s.Value("client", j.Client?.Value ?? -1L);
            j.Client = client < 0 ? (ActorId?)null : new ActorId(client);
            j.ClientAccount = new AccountId(s.Value("client_account", j.ClientAccount.Value));
            j.State = (JobState)s.Value("state", (int)j.State);
            j.Next = s.Value("next", j.Next);
            s.List("bids", j.Bids, JobBid.Sync);
            j.Value = s.Value("value", j.Value);
            j.UsualDays = s.Value("usual_days", j.UsualDays);
            j.Firm = s.Value("firm", j.Firm);
            j.Builder = s.Value("builder", j.Builder);
            j.Standing = s.Value("standing", j.Standing);
            j.Price = s.Value("price", j.Price);
            j.Paid = s.Value("paid", j.Paid);
            j.Started = s.Value("started", j.Started);
            j.Due = s.Value("due", j.Due);
            j.Stage = s.Value("stage", j.Stage);
            j.Done = s.Value("done", j.Done);
            j.UnpaidSince = s.Value("unpaid_since", j.UnpaidSince);
            j.Unpaid = s.Value("unpaid", j.Unpaid);
            j.IsResumed = s.Value("is_resumed", j.IsResumed);
            j.From = s.Value("from", j.From);
            j.Pace = (JobPace)s.Value("pace", (int)j.Pace);
            return j;
        }
    }

    public enum JobEventKind
    {
        /// <summary>The client can choose a builder.</summary>
        BidsIn = 1,
        NoBids = 2,

        /// <summary>A person's business got the job, or did not.</summary>
        Won = 3,
        Lost = 4,
        PermitCame = 5,

        /// <summary>A stage is finished and paid.</summary>
        StageDone = 6,

        /// <summary>The next stage waits for materials.</summary>
        Waiting = 7,
        ClientCannotPay = 8,

        /// <summary>The client did not pay for too long. The builder left.</summary>
        Stopped = 9,
        Finished = 10,

        /// <summary>The builder is bankrupt. Others are asked to finish what a client in the game began.</summary>
        BuilderBroke = 11,

        /// <summary>The client let the time to choose a new builder pass, or gave up.</summary>
        Abandoned = 12,
    }

    public readonly struct JobEvent
    {
        public readonly JobEventKind Kind;
        public readonly Job Job;

        /// <summary>The business it is about, or 0. For a client's own job it is the builder.</summary>
        public readonly int Firm;
        public readonly Money Amount;

        public JobEvent(JobEventKind kind, Job job, int firm = 0, Money amount = default)
        {
            Kind = kind;
            Job = job;
            Firm = firm;
            Amount = amount;
        }
    }
}
