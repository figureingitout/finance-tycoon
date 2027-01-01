using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person does with the animals on their land.</summary>
    public abstract class HerdCommand : EstateCommand
    {
        protected HerdCommand(int lot, string animal) : base(lot) { Animal = animal; }

        /// <summary>The ID of the kind of animal, such as "cattle".</summary>
        public string Animal { get; private set; }

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Animal = s.Value("animal", Animal);
        }
    }

    public sealed class BuyAnimals : HerdCommand
    {
        public BuyAnimals(int lot, string animal, int count) : base(lot, animal) { Count = count; }
        public int Count { get; private set; }
        public override string Kind => "buy_animals";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Count = s.Value("count", Count);
        }
    }

    /// <summary>Sells grown animals. When the last of them go, the young ones go with them.</summary>
    public sealed class SellAnimals : HerdCommand
    {
        public SellAnimals(int lot, string animal, int count) : base(lot, animal) { Count = count; }
        public int Count { get; private set; }
        public override string Kind => "sell_animals";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Count = s.Value("count", Count);
        }
    }

    /// <summary>Whether half of the young ones stay in fall, so that the herd grows, or all of them are sold.</summary>
    public sealed class SetHerd : HerdCommand
    {
        public SetHerd(int lot, string animal, bool grow) : base(lot, animal) { Grow = grow; }
        public bool Grow { get; private set; }
        public override string Kind => "set_herd";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Grow = s.Value("grow", Grow);
        }
    }
}
