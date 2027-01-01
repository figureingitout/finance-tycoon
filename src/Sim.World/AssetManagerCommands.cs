using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person does with their own asset manager.</summary>
    public abstract class ManagerCommand : Command
    {
    }

    public sealed class StartManager : ManagerCommand
    {
        public StartManager(string name) { Name = name; }
        public string Name { get; private set; }
        public override string Kind => "start_manager";
        public override void Sync(StateSync s) => Name = s.Value("name", Name);
    }

    /// <summary>Moves money between the owner's bank account and that of the business.</summary>
    public sealed class MoveManagerMoney : ManagerCommand
    {
        public MoveManagerMoney(Money amount, bool into)
        {
            Amount = amount;
            Into = into;
        }

        public Money Amount { get; private set; }
        public bool Into { get; private set; }
        public override string Kind => "move_manager_money";

        public override void Sync(StateSync s)
        {
            Amount = s.Value("amount", Amount);
            Into = s.Value("into", Into);
        }
    }

    /// <summary>Makes a new fund and takes it public.</summary>
    public sealed class LaunchEtf : ManagerCommand
    {
        /// <param name="parts">Only for <see cref="MixWay.Own"/>: the part of each in hundredths of a percent, 10,000 together.</param>
        public LaunchEtf(string name, string ticker, Fix fee, MixWay way, IEnumerable<long> listings, IEnumerable<long>? parts, Money seed)
        {
            Name = name;
            Ticker = ticker;
            Fee = fee;
            Way = way;
            Listings.AddRange(listings);
            if (parts != null) Parts.AddRange(parts);
            Seed = seed;
        }

        public string Name { get; private set; }
        public string Ticker { get; private set; }

        /// <summary>Taken from the fund a little every day, as a part per year.</summary>
        public Fix Fee { get; private set; }
        public MixWay Way { get; private set; }

        /// <summary>What is inside, by its place on the exchange.</summary>
        public List<long> Listings { get; } = new List<long>();
        public List<long> Parts { get; } = new List<long>();

        /// <summary>The owner's money that it begins with. They get units for it.</summary>
        public Money Seed { get; private set; }
        public override string Kind => "launch_etf";

        public override void Sync(StateSync s)
        {
            Name = s.Value("name", Name);
            Ticker = s.Value("ticker", Ticker);
            Fee = s.Value("fee", Fee);
            Way = (MixWay)s.Value("way", (int)Way);
            s.Packed("listings", Listings);
            s.Packed("parts", Parts);
            Seed = s.Value("seed", Seed);
        }
    }

    public abstract class EtfCommand : ManagerCommand
    {
        protected EtfCommand(string etf) { Etf = etf; }
        public string Etf { get; private set; }
        public override void Sync(StateSync s) => Etf = s.Value("etf", Etf);
    }

    /// <summary>Changes what is inside, from the next close on.</summary>
    public sealed class ChangeEtf : EtfCommand
    {
        public ChangeEtf(string etf, MixWay way, IEnumerable<long> listings, IEnumerable<long>? parts) : base(etf)
        {
            Way = way;
            Listings.AddRange(listings);
            if (parts != null) Parts.AddRange(parts);
        }

        public MixWay Way { get; private set; }
        public List<long> Listings { get; } = new List<long>();
        public List<long> Parts { get; } = new List<long>();
        public override string Kind => "change_etf";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Way = (MixWay)s.Value("way", (int)Way);
            s.Packed("listings", Listings);
            s.Packed("parts", Parts);
        }
    }

    public sealed class SetEtfFee : EtfCommand
    {
        public SetEtfFee(string etf, Fix fee) : base(etf) { Fee = fee; }
        public Fix Fee { get; private set; }
        public override string Kind => "set_etf_fee";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Fee = s.Value("fee", Fee);
        }
    }

    /// <summary>Pays everyone out at the next close and takes the fund off the exchange.</summary>
    public sealed class CloseEtf : EtfCommand
    {
        public CloseEtf(string etf) : base(etf) { }
        public override string Kind => "close_etf";
    }

    /// <summary>Sells the business with all its funds.</summary>
    public sealed class SellManager : ManagerCommand
    {
        public override string Kind => "sell_manager";
        public override void Sync(StateSync s) { }
    }
}
