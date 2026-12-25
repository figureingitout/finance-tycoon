using Tycoon.Sim.Core;

namespace Tycoon.Sim.Macro
{
    /// <summary>An era's economy: where it starts and how strongly each part reacts. Loaded from the era pack.</summary>
    public sealed class MacroSettings
    {
        // Where the economy starts
        public Fix BaseRate;
        public Fix Inflation;
        public Fix ExpectedInflation;
        public Fix Unemployment;
        public Fix WageGrowth;
        public Fix OutputGap;
        public Money AnnualGdp;

        // Long-run anchors
        public Fix InflationTarget;
        public Fix NeutralRealRate;
        public Fix NaturalUnemployment;

        /// <summary>Everyone who works or looks for work.</summary>
        public long LaborForce = 170_000_000;
        public Fix PotentialGrowth;
        public Fix TermPremium;
        public Fix NormalCreditSpread;

        // Randomness, per month
        public Fix DemandShockSize;
        public Fix SupplyShockSize;
        public Fix RecessionChance;

        // Limits the Central Bank works within
        public Fix MinBaseRate;
        public Fix MaxBaseRate;

        public void WriteTo(StateHasher hash)
        {
            hash.Write(BaseRate);
            hash.Write(Inflation);
            hash.Write(ExpectedInflation);
            hash.Write(Unemployment);
            hash.Write(WageGrowth);
            hash.Write(OutputGap);
            hash.Write(AnnualGdp);
            hash.Write(InflationTarget);
            hash.Write(NeutralRealRate);
            hash.Write(NaturalUnemployment);
            hash.Write(LaborForce);
            hash.Write(PotentialGrowth);
            hash.Write(TermPremium);
            hash.Write(NormalCreditSpread);
            hash.Write(DemandShockSize);
            hash.Write(SupplyShockSize);
            hash.Write(RecessionChance);
            hash.Write(MinBaseRate);
            hash.Write(MaxBaseRate);
        }
    }
}
