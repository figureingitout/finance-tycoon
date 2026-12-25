using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.AdminTools
{
    /// <summary>
    /// The hidden sandbox menu's engine access. This assembly is left out of release builds. It has no special
    /// powers of its own: it submits ordinary commands as the Central Bank, and they are logged like any other.
    /// </summary>
    public sealed class AdminConsole
    {
        private readonly LocalGameService _service;

        public AdminConsole(LocalGameService service) { _service = service; }

        public CommandResult SetBaseRate(Fix rate) => Submit(new SetBaseRate(rate));
        public CommandResult SetRatePolicy(bool automatic) => Submit(new SetRatePolicy(automatic));
        public CommandResult TriggerShock(MacroShockKind kind, Fix size) => Submit(new TriggerMacroShock(kind, size));

        public CommandResult SetTaxRate(TaxRateKind tax, int bracket, Fix rate) => Submit(new SetTaxRate(tax, bracket, rate));

        private CommandResult Submit(Command command) => Do(OwnerReason.Test, command);

        /// <summary>Does something as the game's owner, with the reason that goes into the log.</summary>
        public CommandResult Do(OwnerReason reason, Command command)
        {
            GameWorld world = _service.World;
            CommandResult result = world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(reason, command));
            _service.Deliver();
            return result;
        }
    }
}
