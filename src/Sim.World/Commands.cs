using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// A request to change the world. Players, AI and admins all use these. A command never states a role or
    /// says it is allowed: the engine works that out from the actor.
    /// </summary>
    public abstract class Command
    {
        /// <summary>A stable name used in logs and replay files.</summary>
        public abstract string Kind { get; }
        public abstract void WriteTo(StateHasher hash);
    }

    public sealed class TransferMoney : Command
    {
        public TransferMoney(AccountId from, AccountId to, Money amount)
        {
            From = from;
            To = to;
            Amount = amount;
        }

        public AccountId From { get; }
        public AccountId To { get; }
        public Money Amount { get; }
        public override string Kind => "transfer_money";

        public override void WriteTo(StateHasher hash)
        {
            hash.Write((long)From.Value);
            hash.Write((long)To.Value);
            hash.Write(Amount);
        }
    }

    /// <summary>Central Bank only. Also switches off the AI rate policy, or it would undo the change.</summary>
    public sealed class SetBaseRate : Command
    {
        public SetBaseRate(Fix rate) { Rate = rate; }
        public Fix Rate { get; }
        public override string Kind => "set_base_rate";
        public override void WriteTo(StateHasher hash) => hash.Write(Rate);
    }

    /// <summary>Central Bank only.</summary>
    public sealed class SetRatePolicy : Command
    {
        public SetRatePolicy(bool automatic) { Automatic = automatic; }
        public bool Automatic { get; }
        public override string Kind => "set_rate_policy";
        public override void WriteTo(StateHasher hash) => hash.Write(Automatic);
    }

    /// <summary>Admin only.</summary>
    public sealed class TriggerMacroShock : Command
    {
        public TriggerMacroShock(MacroShockKind shock, Fix size)
        {
            Shock = shock;
            Size = size;
        }

        public MacroShockKind Shock { get; }
        public Fix Size { get; }
        public override string Kind => "trigger_macro_shock";

        public override void WriteTo(StateHasher hash)
        {
            hash.Write((long)Shock);
            hash.Write(Size);
        }
    }

    public enum CommandCode
    {
        Accepted = 0,
        UnknownActor = 1,
        AlreadyHandled = 2,
        NotAllowed = 3,
        NotYourAccount = 4,
        InvalidAmount = 5,
        UnknownAccount = 6,
        NotEnoughMoney = 7,
        OutOfRange = 8,
        UnknownCommand = 9,
        SameAccount = 10,
    }

    public readonly struct CommandResult
    {
        public readonly CommandCode Code;

        /// <summary>A plain-language reason, ready to show the player.</summary>
        public readonly string Message;

        /// <summary>Position in the command log, or -1 if the engine ignored a repeat.</summary>
        public readonly long LogIndex;

        public CommandResult(CommandCode code, string message, long logIndex)
        {
            Code = code;
            Message = message;
            LogIndex = logIndex;
        }

        public bool Accepted => Code == CommandCode.Accepted;
    }

    /// <summary>One line of the permanent log. Each entry's chain value covers every entry before it.</summary>
    public readonly struct LoggedCommand
    {
        public readonly long Tick;
        public readonly ActorId Actor;

        /// <summary>The sender's own counter. It must rise, so a double tap or network retry applies once.</summary>
        public readonly long Number;
        public readonly Command Command;
        public readonly CommandCode Code;
        public readonly ulong Chain;

        public LoggedCommand(long tick, ActorId actor, long number, Command command, CommandCode code, ulong chain)
        {
            Tick = tick;
            Actor = actor;
            Number = number;
            Command = command;
            Code = code;
            Chain = chain;
        }
    }
}
