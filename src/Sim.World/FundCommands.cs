using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person does with their own hedge fund.</summary>
    public abstract class FundCommand : Command
    {
    }

    public sealed class StartFund : FundCommand
    {
        public StartFund(string name, Money amount)
        {
            Name = name;
            Amount = amount;
        }

        public string Name { get; private set; }

        /// <summary>The founder's own money that goes in.</summary>
        public Money Amount { get; private set; }
        public override string Kind => "start_fund";

        public override void Sync(StateSync s)
        {
            Name = s.Value("name", Name);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Puts more of the founder's own money into the fund, or takes some out.</summary>
    public sealed class MoveFundMoney : FundCommand
    {
        public MoveFundMoney(Money amount, bool into)
        {
            Amount = amount;
            Into = into;
        }

        public Money Amount { get; private set; }
        public bool Into { get; private set; }
        public override string Kind => "move_fund_money";

        public override void Sync(StateSync s)
        {
            Amount = s.Value("amount", Amount);
            Into = s.Value("into", Into);
        }
    }

    /// <summary>Whether new clients may bring money.</summary>
    public sealed class SetFundClients : FundCommand
    {
        public SetFundClients(bool welcome) { Welcome = welcome; }
        public bool Welcome { get; private set; }
        public override string Kind => "set_fund_clients";
        public override void Sync(StateSync s) => Welcome = s.Value("welcome", Welcome);
    }

    /// <summary>Sells everything, pays the clients out and ends the fund.</summary>
    public sealed class CloseFund : FundCommand
    {
        public override string Kind => "close_fund";
        public override void Sync(StateSync s) { }
    }
}
