namespace Tycoon.Sim.Core
{
    /// <summary>Who changes the plan of a business or a bank from one quarter to the next.</summary>
    public enum PlanControl
    {
        /// <summary>Only the owner. Nobody suggests anything.</summary>
        Owner = 1,

        /// <summary>Whoever runs it suggests changes, and nothing happens without the owner's yes.</summary>
        Asks = 2,

        /// <summary>Whoever runs it changes the plan every quarter.</summary>
        Manager = 3,
    }
}
