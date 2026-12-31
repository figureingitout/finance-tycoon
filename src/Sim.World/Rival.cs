using System.Collections.Generic;
using Tycoon.Sim.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.World
{
    public enum RivalAnswer
    {
        None = 0,
        Kind = 1,
        Tease = 2,

        /// <summary>The player let it pass.</summary>
        Nothing = 3,
    }

    /// <summary>Something a rival said, with what the player answered.</summary>
    public sealed class RivalRemark
    {
        public RivalCause Cause { get; internal set; }

        /// <summary>Which of the lines for that cause.</summary>
        public int Line { get; internal set; }
        public GameDate On { get; internal set; }
        public Money Amount { get; internal set; }

        /// <summary>The lot it is about, or -1.</summary>
        public int Lot { get; internal set; } = -1;
        public RivalAnswer Answer { get; internal set; }

        /// <summary>Which line they gave back.</summary>
        public int Reply { get; internal set; }

        internal static RivalRemark Sync(StateSync s, RivalRemark r)
        {
            r ??= new RivalRemark();
            r.Cause = (RivalCause)s.Value("cause", (int)r.Cause);
            r.Line = s.Value("line", r.Line);
            r.On = s.Value("on", r.On);
            r.Amount = s.Value("amount", r.Amount);
            r.Lot = s.Value("lot", r.Lot);
            r.Answer = (RivalAnswer)s.Value("answer", (int)r.Answer);
            r.Reply = s.Value("reply", r.Reply);
            return r;
        }
    }

    /// <summary>A building that carries a rival's name.</summary>
    public readonly struct RivalLot
    {
        public readonly int Lot;
        public readonly GameDate Since;

        public RivalLot(int lot, GameDate since)
        {
            Lot = lot;
            Since = since;
        }
    }

    /// <summary>Someone who races the player. They play by the same prices, and never do anything to the player's money.</summary>
    public sealed class Rival
    {
        public const int RemarksKept = 6;

        /// <summary>Never used twice in a run.</summary>
        public int Number { get; internal set; }

        /// <summary>0 for one close to the player, 1 for one well ahead, 2 for one of the richest people in the world.</summary>
        public int Place { get; internal set; }

        /// <summary>Their number on the rich list, or 0 for someone who is not on it.</summary>
        public int Rich { get; internal set; }
        public string FirstName { get; internal set; } = "";
        public string LastName { get; internal set; } = "";
        public string Name => FirstName + " " + LastName;
        public GameDate Birthday { get; internal set; }
        public int Style { get; internal set; }
        public int Field { get; internal set; }

        /// <summary>What they have, unless they are on the rich list, which knows it better.</summary>
        public Money Worth { get; internal set; }
        public Money MonthStart { get; internal set; }
        public Money YearStart { get; internal set; }

        /// <summary>What they think of the player, from -100 to 100.</summary>
        public int Mood { get; internal set; }
        public GameDate MetOn { get; internal set; }

        /// <summary>True while they have more than the player, as far as they have noticed.</summary>
        public bool IsAhead { get; internal set; }

        /// <summary>Auctions where both bid, and one of them won.</summary>
        public int Won { get; internal set; }
        public int Lost { get; internal set; }

        /// <summary>They stay away from auctions until then.</summary>
        public GameDate SulksUntil { get; internal set; }

        /// <summary>Months in which the race was no race any more.</summary>
        public int MonthsApart { get; internal set; }
        /// <summary>Which of the small things they talk about have been told, as bits. All of them come before one comes back.</summary>
        public long Told { get; internal set; }
        public List<RivalLot> Lots { get; } = new List<RivalLot>();

        /// <summary>Oldest first.</summary>
        public List<RivalRemark> Remarks { get; } = new List<RivalRemark>();

        /// <summary>The last thing they said, if it can still be answered.</summary>
        public RivalRemark? Open(GameDate today)
        {
            RivalRemark? last = Remarks.Count == 0 ? null : Remarks[Remarks.Count - 1];
            return last != null && last.Answer == RivalAnswer.None && today.DayNumber - last.On.DayNumber < GameWorld.DaysToAnswer ? last : null;
        }

        internal static Rival Sync(StateSync s, Rival r)
        {
            r ??= new Rival();
            r.Number = s.Value("number", r.Number);
            r.Place = s.Value("place", r.Place);
            r.Rich = s.Value("rich", r.Rich);
            r.FirstName = s.Value("first_name", r.FirstName);
            r.LastName = s.Value("last_name", r.LastName);
            r.Birthday = s.Value("birthday", r.Birthday);
            r.Style = s.Value("style", r.Style);
            r.Field = s.Value("field", r.Field);
            r.Worth = s.Value("worth", r.Worth);
            r.MonthStart = s.Value("month_start", r.MonthStart);
            r.YearStart = s.Value("year_start", r.YearStart);
            r.Mood = s.Value("mood", r.Mood);
            r.MetOn = s.Value("met_on", r.MetOn);
            r.IsAhead = s.Value("is_ahead", r.IsAhead);
            r.Won = s.Value("won", r.Won);
            r.Lost = s.Value("lost", r.Lost);
            r.SulksUntil = s.Value("sulks_until", r.SulksUntil);
            r.MonthsApart = s.Value("months_apart", r.MonthsApart);
            r.Told = s.Value("told", r.Told);
            s.List("lots", r.Lots, (x, lot) => new RivalLot(x.Value("lot", lot.Lot), x.Value("since", lot.Since)));
            s.List("remarks", r.Remarks, RivalRemark.Sync);
            return r;
        }
    }

    /// <summary>Someone who raced the player once.</summary>
    public sealed class PastRival
    {
        public string Name { get; internal set; } = "";
        public int Style { get; internal set; }
        public int Field { get; internal set; }
        public GameDate MetOn { get; internal set; }
        public GameDate LeftOn { get; internal set; }

        /// <summary>True if the player was ahead at the end.</summary>
        public bool Beaten { get; internal set; }

        internal static PastRival Sync(StateSync s, PastRival p)
        {
            p ??= new PastRival();
            p.Name = s.Value("name", p.Name);
            p.Style = s.Value("style", p.Style);
            p.Field = s.Value("field", p.Field);
            p.MetOn = s.Value("met_on", p.MetOn);
            p.LeftOn = s.Value("left_on", p.LeftOn);
            p.Beaten = s.Value("beaten", p.Beaten);
            return p;
        }
    }

    public abstract class RivalCommand : Command { }

    /// <summary>Says something back to a rival. It moves what they think of the player, and with it how they bid.</summary>
    public sealed class AnswerRival : RivalCommand
    {
        public AnswerRival(int number, RivalAnswer answer)
        {
            Number = number;
            Answer = answer;
        }

        public int Number { get; private set; }
        public RivalAnswer Answer { get; private set; }
        public override string Kind => "answer_rival";

        public override void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            Answer = (RivalAnswer)s.Value("answer", (int)Answer);
        }
    }

    /// <summary>Turns rivals on or off for this run.</summary>
    public sealed class RaceRivals : RivalCommand
    {
        public RaceRivals(bool on) { On = on; }
        public bool On { get; private set; }
        public override string Kind => "race_rivals";
        public override void Sync(StateSync s) => On = s.Value("on", On);
    }
}
