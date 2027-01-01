using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Anything a person does with one lot.</summary>
    public abstract class EstateCommand : Command
    {
        protected EstateCommand(int lot) { Lot = lot; }

        /// <summary>The number of the lot on the map.</summary>
        public int Lot { get; private set; }

        public override void Sync(StateSync s) => Lot = s.Value("lot", Lot);
    }

    /// <summary>Offers a price for a lot. If the owner agrees it changes hands at once.</summary>
    public sealed class BuyLot : EstateCommand
    {
        public BuyLot(int lot, Money offer, Money borrow, int years, bool live) : base(lot)
        {
            Offer = offer;
            Borrow = borrow;
            Years = years;
            Live = live;
        }

        public Money Offer { get; private set; }

        /// <summary>The part paid with a mortgage, or zero.</summary>
        public Money Borrow { get; private set; }
        public int Years { get; private set; }

        /// <summary>True to move in. Banks ask less of people who live there.</summary>
        public bool Live { get; private set; }
        public override string Kind => "buy_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Offer = s.Value("offer", Offer);
            Borrow = s.Value("borrow", Borrow);
            Years = s.Value("years", Years);
            Live = s.Value("live", Live);
        }
    }

    /// <summary>Names the most a person would pay at an auction. Zero takes the bid back.</summary>
    public sealed class BidAtAuction : EstateCommand
    {
        public BidAtAuction(int lot, Money most) : base(lot) { Most = most; }
        public Money Most { get; private set; }
        public override string Kind => "bid_at_auction";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Most = s.Value("most", Most);
        }
    }

    /// <summary>Puts a lot up for sale at a price. Zero takes it off the market.</summary>
    public sealed class SellLot : EstateCommand
    {
        public SellLot(int lot, Money asking) : base(lot) { Asking = asking; }
        public Money Asking { get; private set; }
        public override string Kind => "sell_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Asking = s.Value("asking", Asking);
        }
    }

    public enum QuickSale
    {
        /// <summary>To the buyer who made an offer.</summary>
        TakeOffer = 0,

        /// <summary>At once and below its value.</summary>
        Now = 1,

        /// <summary>To the highest bidder in a month.</summary>
        Auction = 2,
    }

    public sealed class CloseSale : EstateCommand
    {
        public CloseSale(int lot, QuickSale way) : base(lot) { Way = way; }
        public QuickSale Way { get; private set; }
        public override string Kind => "close_sale";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Way = (QuickSale)s.Value("way", (int)Way);
        }
    }

    /// <summary>How a building is let and looked after.</summary>
    public sealed class SetLetting : EstateCommand
    {
        public SetLetting(int lot, bool letting, Fix rentLevel, Care care, bool managed) : base(lot)
        {
            Letting = letting;
            RentLevel = rentLevel;
            Care = care;
            Managed = managed;
        }

        public bool Letting { get; private set; }

        /// <summary>The rent asked, compared with similar buildings nearby.</summary>
        public Fix RentLevel { get; private set; }
        public Care Care { get; private set; }
        public bool Managed { get; private set; }
        public override string Kind => "set_letting";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Letting = s.Value("letting", Letting);
            RentLevel = s.Value("rent_level", RentLevel);
            Care = (Care)s.Value("care", (int)Care);
            Managed = s.Value("managed", Managed);
        }
    }

    public sealed class RepairLot : EstateCommand
    {
        public RepairLot(int lot) : base(lot) { }
        public override string Kind => "repair_lot";
    }

    public sealed class MoveInto : EstateCommand
    {
        public MoveInto(int lot) : base(lot) { }
        public override string Kind => "move_into";
    }

    /// <summary>Asks the Central Bank for a loan on a lot that ordinary banks do not lend on.</summary>
    public sealed class AskReserveForLot : EstateCommand
    {
        public AskReserveForLot(int lot, Money amount) : base(lot) { Amount = amount; }
        public Money Amount { get; private set; }
        public override string Kind => "ask_reserve_for_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Borrows on a lot the person already owns. It pays off the mortgage there was.</summary>
    public sealed class TakeMortgage : EstateCommand
    {
        public TakeMortgage(int lot, Money amount, int years) : base(lot)
        {
            Amount = amount;
            Years = years;
        }

        public Money Amount { get; private set; }
        public int Years { get; private set; }
        public override string Kind => "take_mortgage";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("amount", Amount);
            Years = s.Value("years", Years);
        }
    }

    /// <summary>Asks builders for prices to put up a building. What stands there now is torn down.</summary>
    public sealed class OrderBuilding : EstateCommand
    {
        public OrderBuilding(int lot, int building, int style = 0) : base(lot)
        {
            Building = building;
            Style = style;
        }

        /// <summary>The number of the building in the map file.</summary>
        public int Building { get; private set; }

        /// <summary>The look: 0 for the first one, or a place in the building's list of styles, counted from 1.</summary>
        public int Style { get; private set; }
        public override string Kind => "order_building";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Building = s.Value("building", Building);
            Style = s.Value("style", Style);
        }
    }

    /// <summary>Has a house painted. 0 brings back the color it was built with.</summary>
    public sealed class PaintLot : EstateCommand
    {
        public PaintLot(int lot, HomePaint paint) : base(lot) { Paint = paint; }

        public HomePaint Paint { get; private set; }
        public override string Kind => "paint_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Paint = HomePaint.From(s.Value("paint", Paint.Number));
        }
    }

    /// <summary>Asks builders for prices to make a building nicer, taller or bigger. It stays standing.</summary>
    public sealed class UpgradeLot : EstateCommand
    {
        public UpgradeLot(int lot, JobWork work, int goal) : base(lot)
        {
            Work = work;
            Goal = goal;
        }

        public JobWork Work { get; private set; }

        /// <summary>The finish that is wanted, the number of new floors, or the place of a thing to add in the map's list.</summary>
        public int Goal { get; private set; }
        public override string Kind => "upgrade_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Work = (JobWork)s.Value("work", (int)Work);
            Goal = s.Value("goal", Goal);
        }
    }

    /// <summary>Gives the job to one of the builders who named a price, or calls it off.</summary>
    public sealed class ChooseBuilder : EstateCommand
    {
        public ChooseBuilder(int lot, int bid, int job = 0) : base(lot)
        {
            Bid = bid;
            Job = job;
        }

        /// <summary>The place of the bid on the list, or -1 to call the job off.</summary>
        public int Bid { get; private set; }

        /// <summary>The number of the job, or 0 for the oldest one on the lot that can still be given away.</summary>
        public int Job { get; private set; }
        public override string Kind => "choose_builder";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Bid = s.Value("bid", Bid);
            Job = s.Value("job", Job);
        }
    }

    /// <summary>Pays a builder more to finish the rest of a job faster.</summary>
    public sealed class RushJob : EstateCommand
    {
        public RushJob(int lot, int job, JobPace pace) : base(lot)
        {
            Job = job;
            Pace = pace;
        }

        public int Job { get; private set; }
        public JobPace Pace { get; private set; }
        public override string Kind => "rush_job";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Job = s.Value("job", Job);
            Pace = (JobPace)s.Value("pace", (int)Pace);
        }
    }

    /// <summary>Uses an empty building for an own business or for storing own goods.</summary>
    public sealed class UseLot : EstateCommand
    {
        public UseLot(int lot, int use) : base(lot) { Use = use; }

        /// <summary>The number of the business, -1 to store goods, or 0 to clear the building out.</summary>
        public int Use { get; private set; }
        public override string Kind => "use_lot";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Use = s.Value("use", Use);
        }
    }
}
