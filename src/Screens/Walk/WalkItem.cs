using System;
using System.Collections.Generic;
using Tycoon.Service;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>A price or a few words over a building on the way.</summary>
    public readonly struct WalkSign
    {
        public readonly int Lot;
        public readonly string Text;

        /// <summary>True for the one that is picked.</summary>
        public readonly bool Light;

        public WalkSign(int lot, string text, bool light)
        {
            Lot = lot;
            Text = text;
            Light = light;
        }
    }

    /// <summary>A car or a motorcycle of the player's that waits in the street.</summary>
    public sealed class WalkOwned
    {
        public readonly string Id, Name;
        public readonly WalkRideKind Kind;

        /// <summary>The color as it looks on a page.</summary>
        public readonly uint Paint;

        public WalkOwned(string id, string name, WalkRideKind kind, uint paint)
        {
            (Id, Name, Kind, Paint) = (id, name, kind, paint);
        }

        /// <summary>What one can drive of all that a player owns, in the colors of the pictures in the shop. The newest first.</summary>
        /// <param name="most">No more than so many, or the street would be full of them.</param>
        public static List<WalkOwned> Of(ThingsView things, int most = 12)
        {
            var all = new List<WalkOwned>();
            foreach (OwnThingView one in things.Mine)
                if (one.GivenTo.Length == 0 && all.Count < most && KindOf(one.Offer.Id) is (WalkRideKind kind, uint paint)) all.Add(new WalkOwned("thing-" + one.Number, one.Offer.Name, kind, paint));
            return all;
        }

        private static (WalkRideKind, uint)? KindOf(string thing) => thing switch
        {
            "sports" => (WalkRideKind.Sports, 0x1d5fae), "sedan" => (WalkRideKind.Sedan, 0x1d3a5f), "supercar" => (WalkRideKind.Supercar, 0xb3401a), "classic" => (WalkRideKind.Classic, 0x8c1220),
            "offroader" => (WalkRideKind.OffRoader, 0x2f4a3a), "convertible" => (WalkRideKind.Convertible, 0xe9e4d8), "hypercar" => (WalkRideKind.Hypercar, 0x0f1d38), "racer" => (WalkRideKind.Racer, 0x0f4a8a), "coachbuilt" => (WalkRideKind.Coachbuilt, 0x5b0f1e),
            "scooter" => (WalkRideKind.Scooter, 0x1f7f86), "cruisebike" => (WalkRideKind.CruiseBike, 0x4a0f16), "sportbike" => (WalkRideKind.SportBike, 0xc8d21a), "sidecar" => (WalkRideKind.SideCar, 0x12291f), "recordbike" => (WalkRideKind.RecordBike, 0x173f86), "oneoff" => (WalkRideKind.OneOff, 0x0a0b0e),
            "goldbike" => (WalkRideKind.GoldBike, 0xe0a23a), "flybike" => (WalkRideKind.FlyBike, 0xb3261e), "rocketbike" => (WalkRideKind.RocketBike, 0xc4321c), "moonbike" => (WalkRideKind.MoonBike, 0xd9641e), "starbike" => (WalkRideKind.StarBike, 0x101318),
            _ => null,
        };
    }

    /// <summary>What a page shows of a walk. The walk itself goes on from frame to frame and belongs to the phone.</summary>
    public sealed class WalkScene
    {
        public TownView Town = null!;

        /// <summary>Goes up when the player sets out anew. The walk begins at <see cref="Start"/> then, and otherwise goes on where it was.</summary>
        public int Visit;
        public LotQuote? Start;
        public LotQuote? Picked;
        public WalkSight Sight;

        /// <summary>Goes up when the player wants to go to what is picked.</summary>
        public int Goes;
        public readonly List<WalkSign> Signs = new List<WalkSign>();

        /// <summary>What the player can drive here.</summary>
        public readonly List<WalkOwned> Owned = new List<WalkOwned>();

        /// <summary>The one the player drives or walks to in order to drive it, or empty.</summary>
        public string Drives = "";

        /// <summary>What a tap on something the player owns does.</summary>
        public Func<WalkOwned, PageButton> Take = null!;

        /// <summary>Gets out again.</summary>
        public PageButton? GetOut;

        /// <summary>What a tap on a building does.</summary>
        public Func<LotQuote, PageButton> Tap = null!;

        /// <summary>The home the player looks at from inside, or null in the street.</summary>
        public LotQuote? Inside;

        /// <summary>The rooms of the casinos here, by the number of the lot. All others follow from the lot, see <see cref="WalkHomePlan.Of"/>.</summary>
        public readonly Dictionary<int, WalkHomePlan> Casinos = new Dictionary<int, WalkHomePlan>();

        /// <summary>Tells the page which game the player stands at now, or none.</summary>
        public Func<CasinoGame, PageButton>? At;

        /// <summary>Takes down for the reports what happens on the walk.</summary>
        public Action<string, long> Tell = (what, amount) => { };

        /// <summary>Where the page thinks the player stands.</summary>
        public CasinoGame Stands;

        public WalkHomePlan PlanOf(LotQuote lot) => Casinos.TryGetValue(lot.Number, out WalkHomePlan plan) ? plan : WalkHomePlan.Of(lot);

        /// <summary>True if one can see what is behind the door.</summary>
        public bool HasRooms(LotQuote lot) => Casinos.ContainsKey(lot.Number) || WalkHomePlan.Has(lot);

        /// <summary>What a tap on the ground does, if a building was picked before.</summary>
        public PageButton? Leave;
        public string Words = "";
    }

    /// <summary>The street, seen by somebody who walks there. It takes everything the page has left.</summary>
    public sealed class WalkItem : PageItem
    {
        public WalkScene Scene = null!;

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                foreach (LotQuote lot in WalkTown.All(Scene.Town)) yield return Scene.Tap(lot);
                foreach (WalkOwned one in Scene.Owned) yield return Scene.Take(one);
                if (Scene.Leave != null) yield return Scene.Leave;
            }
        }

        public override string Words => string.Join("\n", Scene.Signs.ConvertAll(sign => sign.Text));
    }
}
