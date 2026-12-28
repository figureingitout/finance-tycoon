using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>What events in the world do to the worth of shares. The world owns the events and only tells how far they push.</summary>
    public sealed partial class CompanyEngine
    {
        // Powers of e. Never saved, because the world works them out again from its events.
        private Fix _eventMarket;
        private readonly Fix[] _eventSectors = new Fix[12];

        private Fix EventPush(Company c) => c.Settings.Beta * _eventMarket + _eventSectors[(int)c.Settings.Sector];

        /// <summary>How far all events together push the whole market and each line of business, as powers of e.</summary>
        public void SetEventPush(Fix market, Fix[] sectors)
        {
            if (sectors.Length != _eventSectors.Length) throw new ArgumentException("One push for each line of business.", nameof(sectors));
            _eventMarket = market;
            for (int i = 0; i < sectors.Length; i++) _eventSectors[i] = sectors[i];
        }

        /// <summary>Adds what holders of shares earn today for the risk that an event begins, as powers of e.</summary>
        public void PayForRisk(Fix market, Fix[] sectors)
        {
            foreach (Company c in _companies) if (c.State == CompanyState.Listed && !c.InCourt) c.Outlook += c.Settings.Beta * market + sectors[(int)c.Settings.Sector];
        }

        /// <summary>
        /// An event is over. Its push on a line of business turns into growth and its push on the whole market into outlook,
        /// and no price moves because of it.
        /// </summary>
        public void SettleEvent(Fix market, Fix[] sectors, GameDate today)
        {
            var before = new List<long>();
            foreach (Company c in _companies) before.Add(ValueNow(c, today));
            _eventMarket -= market;
            for (int i = 0; i < sectors.Length; i++) _eventSectors[i] -= sectors[i];
            for (int i = 0; i < _companies.Count; i++)
            {
                Company c = _companies[i];
                if (c.InCourt || c.State != CompanyState.Listed) continue;
                Fix growth = sectors[(int)c.Settings.Sector] * GrowthFade;
                c.TrueGrowth += growth;
                c.SeenGrowth += growth;
                c.Outlook += FixMath.Ln(Fix.Ratio(before[i], ValueNow(c, today)));
            }
        }
    }
}
