using Tycoon.Sim.Core;

namespace Tycoon.Sim.Life
{
    /// <summary>How kind everyday life is, which only sandbox runs can change. Markets are the same for everyone.</summary>
    public sealed class LifeEase
    {
        public static readonly LifeEase Normal = new LifeEase(Fix.One, Fix.One, Fix.One);
        public static readonly LifeEase Easy = new LifeEase(Fix.Ratio(80, 100), Fix.Ratio(130, 100), Fix.Ratio(50, 100));
        public static readonly LifeEase Hard = new LifeEase(Fix.Ratio(125, 100), Fix.Ratio(75, 100), Fix.Ratio(160, 100));

        /// <summary>Compared with normal: living costs, the odds of being hired, and the odds of a layoff and the size of surprise bills.</summary>
        public readonly Fix Costs, Hiring, Trouble;

        private LifeEase(Fix costs, Fix hiring, Fix trouble)
        {
            Costs = costs;
            Hiring = hiring;
            Trouble = trouble;
        }
    }
}
