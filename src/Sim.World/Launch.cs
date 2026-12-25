using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public sealed class LaunchBid
    {
        public ActorId Actor { get; internal set; }
        public long Shares { get; internal set; }
        public long Limit { get; internal set; }
        public Money SetAside { get; internal set; }

        internal static LaunchBid Sync(StateSync s, LaunchBid bid)
        {
            bid ??= new LaunchBid();
            bid.Actor = new ActorId(s.Value("actor", bid.Actor.Value));
            bid.Shares = s.Value("shares", bid.Shares);
            bid.Limit = s.Value("limit", bid.Limit);
            bid.SetAside = s.Value("set_aside", bid.SetAside);
            return bid;
        }
    }

    /// <summary>A company that is taking bids for its first shares.</summary>
    public sealed class Launch
    {
        public int Number { get; internal set; }
        public CompanySettings Settings { get; internal set; } = new CompanySettings();

        /// <summary>The private business that goes public, or 0 for a company that the game brings.</summary>
        public int Firm { get; internal set; }

        /// <summary>All shares after the launch, and how many of them are sold in it.</summary>
        public long Shares { get; internal set; }
        public long Offered { get; internal set; }

        /// <summary>The price range, in ten-thousandths of a dollar.</summary>
        public long Low { get; internal set; }
        public long High { get; internal set; }
        public GameDate Began { get; internal set; }

        /// <summary>Bids count until the close of this day. Trading starts on the next workday.</summary>
        public GameDate Closes { get; internal set; }

        /// <summary>What investors would pay, which nobody knows before the end.</summary>
        internal long Wanted;
        internal Fix Noise = Fix.One;
        public List<LaunchBid> Bids { get; } = new List<LaunchBid>();

        internal static Launch Sync(StateSync s, Launch launch)
        {
            launch ??= new Launch();
            launch.Number = s.Value("number", launch.Number);
            s.Group("settings", launch.Settings.SyncAll);
            launch.Firm = s.Value("firm", launch.Firm);
            launch.Shares = s.Value("shares", launch.Shares);
            launch.Offered = s.Value("offered", launch.Offered);
            launch.Low = s.Value("low", launch.Low);
            launch.High = s.Value("high", launch.High);
            launch.Began = s.Value("began", launch.Began);
            launch.Closes = s.Value("closes", launch.Closes);
            launch.Wanted = s.Value("wanted", launch.Wanted);
            launch.Noise = s.Value("noise", launch.Noise);
            s.List("bids", launch.Bids, LaunchBid.Sync);
            return launch;
        }
    }
}
