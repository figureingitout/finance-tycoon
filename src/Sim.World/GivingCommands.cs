using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person gives away.</summary>
    public abstract class GivingCommand : Command
    {
    }

    /// <summary>Pays for something that carries a name.</summary>
    public sealed class GiveNamed : GivingCommand
    {
        public GiveNamed(string cause, string gift, string city, string name, bool pledges)
        {
            Cause = cause;
            Gift = gift;
            City = city;
            Name = name;
            Pledges = pledges;
        }

        public string Cause { get; private set; }
        public string Gift { get; private set; }

        /// <summary>The city, or empty for a gift to the whole country.</summary>
        public string City { get; private set; }

        /// <summary>One of the names in the family.</summary>
        public string Name { get; private set; }

        /// <summary>True to pay a part now and a part in each of the next years.</summary>
        public bool Pledges { get; private set; }
        public override string Kind => "give_named";

        public override void Sync(StateSync s)
        {
            Cause = s.Value("cause", Cause);
            Gift = s.Value("gift", Gift);
            City = s.Value("city", City);
            Name = s.Value("name", Name);
            Pledges = s.Value("pledges", Pledges);
        }
    }

    /// <summary>Gives money without a name on anything.</summary>
    public sealed class GiveToCause : GivingCommand
    {
        public GiveToCause(string cause, string city, Money amount)
        {
            Cause = cause;
            City = city;
            Amount = amount;
        }

        public string Cause { get; private set; }
        public string City { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "give_to_cause";

        public override void Sync(StateSync s)
        {
            Cause = s.Value("cause", Cause);
            City = s.Value("city", City);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Pays everything that is left of a promise.</summary>
    public sealed class PayPledge : GivingCommand
    {
        public PayPledge(int number) { Number = number; }
        public int Number { get; private set; }
        public override string Kind => "pay_pledge";
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }
}
