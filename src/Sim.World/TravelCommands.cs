using Tycoon.Sim.Core;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Something a player does about where they are, where they live, or the people who work for them elsewhere.</summary>
    public abstract class PlaceCommand : Command
    {
        protected PlaceCommand(string place) { Place = place; }

        /// <summary>A city, or a state for commands about an office that is already open.</summary>
        public string Place { get; private set; }

        /// <summary>False for what someone may still do while a court looks at their money.</summary>
        public virtual bool MovesMoney => true;
        public override void Sync(StateSync s) => Place = s.Value("place", Place);
    }

    /// <summary>Moves to another city for good. A renter takes the same kind of home there.</summary>
    public sealed class MoveToCity : PlaceCommand
    {
        public MoveToCity(string city) : base(city) { }
        public override string Kind => "move_to_city";
    }

    /// <summary>Goes to another city for some nights and comes back. Everything is paid at once.</summary>
    public sealed class TakeTrip : PlaceCommand
    {
        public TakeTrip(string city, TripWay way, int nights) : base(city)
        {
            Way = way;
            Nights = nights;
        }

        public TripWay Way { get; private set; }
        public int Nights { get; private set; }
        public override string Kind => "take_trip";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Way = (TripWay)s.Value("way", (int)Way);
            Nights = s.Value("nights", Nights);
        }
    }

    /// <summary>Starts the way home now.</summary>
    public sealed class GoHome : PlaceCommand
    {
        public GoHome() : base("") { }
        public override string Kind => "go_home";
        public override bool MovesMoney => false;
    }

    /// <summary>Opens an office in a city, or moves the one in that state there.</summary>
    public sealed class OpenOffice : PlaceCommand
    {
        public OpenOffice(string city, int lot) : base(city) { Lot = lot; }

        /// <summary>The owner's own office building, or -1 for rented rooms.</summary>
        public int Lot { get; private set; }
        public override string Kind => "open_office";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Lot = s.Value("lot", Lot);
        }
    }

    /// <summary>Hires, changes or lets go the people of an office.</summary>
    public sealed class StaffOffice : PlaceCommand
    {
        public StaffOffice(string state, OfficeJob job, int level) : base(state)
        {
            Job = job;
            Level = level;
        }

        public OfficeJob Job { get; private set; }

        /// <summary>How good a deal maker or scout is, from 1 to 3, or how many property managers there are. 0 is nobody.</summary>
        public int Level { get; private set; }
        public override string Kind => "staff_office";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Job = (OfficeJob)s.Value("job", (int)Job);
            Level = s.Value("level", Level);
        }
    }

    public sealed class CloseOffice : PlaceCommand
    {
        public CloseOffice(string state) : base(state) { }
        public override string Kind => "close_office";
    }
}
