using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person does with boats, cars and other fancy things.</summary>
    public abstract class ThingCommand : Command
    {
        protected ThingCommand(int number) { Number = number; }

        /// <summary>Which of the person's things it is, or 0.</summary>
        public int Number { get; private set; }
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }

    public sealed class BuyThing : ThingCommand
    {
        public BuyThing(string thing) : base(0) { Thing = thing; }
        public string Thing { get; private set; }
        public override string Kind => "buy_thing";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Thing = s.Value("thing", Thing);
        }
    }

    public sealed class SellThing : ThingCommand
    {
        public SellThing(int number) : base(number) { }
        public override string Kind => "sell_thing";
    }

    /// <summary>Takes a week off on a boat, with the family if there is one.</summary>
    public sealed class RestOnBoard : ThingCommand
    {
        public RestOnBoard(int number) : base(number) { }
        public override string Kind => "rest_on_board";
    }

    /// <summary>Invites everybody who matters.</summary>
    public sealed class ThrowParty : ThingCommand
    {
        public ThrowParty(int number) : base(number) { }
        public override string Kind => "throw_party";
    }

    /// <summary>Gives a watch or jewelry to a husband or wife.</summary>
    public sealed class GiveThing : ThingCommand
    {
        public GiveThing(int number) : base(number) { }
        public override string Kind => "give_thing";
    }
}
