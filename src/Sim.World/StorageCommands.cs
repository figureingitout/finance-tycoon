using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Anything a person does with goods they keep themselves.</summary>
    public abstract class StorageCommand : Command
    {
        protected StorageCommand(string good, string region, long amount)
        {
            Good = good;
            Region = region;
            Amount = amount;
        }

        public string Good { get; private set; }

        /// <summary>Where the goods are.</summary>
        public string Region { get; private set; }

        /// <summary>Thousandths of a unit.</summary>
        public long Amount { get; private set; }

        public override void Sync(StateSync s)
        {
            Good = s.Value("good", Good);
            Region = s.Value("region", Region);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Buys goods and keeps them in rented room.</summary>
    public sealed class BuyGoods : StorageCommand
    {
        public BuyGoods(string good, string region, long amount) : base(good, region, amount) { }
        public override string Kind => "buy_goods";
    }

    /// <summary>Sells stored goods where they are.</summary>
    public sealed class SellGoods : StorageCommand
    {
        public SellGoods(string good, string region, long amount) : base(good, region, amount) { }
        public override string Kind => "sell_goods";
    }

    /// <summary>Sends stored goods to another region.</summary>
    public sealed class SendGoods : StorageCommand
    {
        public SendGoods(string good, string region, string to, string way, long amount) : base(good, region, amount)
        {
            To = to;
            Way = way;
        }

        public string To { get; private set; }
        public string Way { get; private set; }
        public override string Kind => "send_goods";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            To = s.Value("to", To);
            Way = s.Value("way", Way);
        }
    }
}
