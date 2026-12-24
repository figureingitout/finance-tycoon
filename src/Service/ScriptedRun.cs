using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// Plays a game with a fixed script of player and Central Bank actions, some of them deliberately refused.
    /// Replay tests, the command-line tool and the phone's self-test all use it.
    /// </summary>
    public static class ScriptedRun
    {
        public static GameWorld Play(ulong seed, WorldSettings settings, int years, DriftLog? drift = null)
        {
            var world = new GameWorld(seed, settings);
            Rng choices = Rng.ForStream(seed, "script");
            long end = (GameDate.Of(world.Today.Year + years, world.Today.Month, 1).DayNumber - world.Today.DayNumber) * GameClock.TicksPerDay;
            long playerNumber = 0, bankNumber = 0;
            while (world.CurrentTick < end)
            {
                world.Tick();
                drift?.Observe(world);
                if (choices.NextBelow(500) != 0) continue;
                switch (choices.NextBelow(6))
                {
                    case 0:
                        world.Submit(world.Player, ++playerNumber, new TransferMoney(world.PlayerCash, world.MoneyIssuer, Money.FromCents(choices.NextBelow(5_000))));
                        break;
                    case 1:
                        world.Submit(world.CentralBank, ++bankNumber, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromCents(1 + choices.NextBelow(50_000))));
                        break;
                    case 2:
                        world.Submit(world.CentralBank, ++bankNumber, new SetBaseRate(Fix.BasisPoints(25 * choices.NextBelow(40))));
                        break;
                    case 3:
                        world.Submit(world.CentralBank, ++bankNumber, new SetRatePolicy(true));
                        break;
                    case 4:
                        world.Submit(world.CentralBank, ++bankNumber, new TriggerMacroShock(
                            choices.NextBelow(2) == 0 ? MacroShockKind.Demand : MacroShockKind.Supply, Fix.BasisPoints(choices.NextBelow(801) - 400)));
                        break;
                    default:
                        world.Submit(world.Player, ++playerNumber, new SetBaseRate(Fix.Zero));
                        break;
                }
                world.TakeEvents();
            }
            return world;
        }
    }
}
