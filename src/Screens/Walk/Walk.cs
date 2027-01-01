using System;
using System.Collections.Generic;
using Tycoon.Service;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>The three ways to see the city while walking.</summary>
    public enum WalkSight
    {
        Behind = 0,
        Eyes = 1,
        Above = 2,
    }

    /// <summary>From where the city is seen. Meters, z up. Angles go to the left from the east, and up from level.</summary>
    public struct WalkCamera
    {
        public float X, Y, Z, Angle, Tilt;

        /// <summary>How much it sees from top to bottom.</summary>
        public float Opening;

        /// <summary>Where a place shows on the screen, from 0 to 1 from the left and from the top. False if it is behind.</summary>
        /// <param name="aspect">The width of the picture for a height of 1.</param>
        public readonly bool Shows(float x, float y, float z, float aspect, out float across, out float down)
        {
            float east = x - X, north = y - Y, up = z - Z, sin = MathF.Sin(Angle), cos = MathF.Cos(Angle), sinTilt = MathF.Sin(Tilt), cosTilt = MathF.Cos(Tilt);
            float level = east * cos + north * sin, right = east * sin - north * cos, ahead = level * cosTilt + up * sinTilt, high = up * cosTilt - level * sinTilt, half = MathF.Tan(Opening / 2);
            across = down = 0;
            if (ahead < 0.1f) return false;
            across = 0.5f + right / (ahead * half * aspect) / 2;
            down = 0.5f - high / (ahead * half) / 2;
            return true;
        }

        /// <summary>The way one looks at a point of the screen.</summary>
        internal readonly (float X, float Y, float Z) Way(float across, float down, float aspect)
        {
            float sin = MathF.Sin(Angle), cos = MathF.Cos(Angle), sinTilt = MathF.Sin(Tilt), cosTilt = MathF.Cos(Tilt), half = MathF.Tan(Opening / 2);
            float right = (across * 2 - 1) * half * aspect, high = (1 - down * 2) * half, level = cosTilt - high * sinTilt;
            float x = level * cos + right * sin, y = level * sin - right * cos, z = sinTilt + high * cosTilt, length = MathF.Sqrt(x * x + y * y + z * z);
            return (x / length, y / length, z / length);
        }

        /// <summary>True if a ball of this size may be on the screen.</summary>
        public readonly bool MaySee(float x, float y, float z, float radius, float aspect)
        {
            float east = x - X, north = y - Y, up = z - Z, sin = MathF.Sin(Angle), cos = MathF.Cos(Angle), sinTilt = MathF.Sin(Tilt), cosTilt = MathF.Cos(Tilt);
            float level = east * cos + north * sin, right = MathF.Abs(east * sin - north * cos), ahead = level * cosTilt + up * sinTilt, high = MathF.Abs(up * cosTilt - level * sinTilt);
            float half = MathF.Tan(Opening / 2), wide = half * aspect;
            return ahead > -radius && right - ahead * wide < radius * MathF.Sqrt(1 + wide * wide) && high - ahead * half < radius * MathF.Sqrt(1 + half * half);
        }
    }

    /// <summary>
    /// A walk through a neighborhood: where the player is, where they look and where they go. It knows nothing about the phone. The view never
    /// jumps and turns slowly by itself, because quick turns make some people sick.
    /// </summary>
    public sealed class Walk
    {
        private const float Eyes = 1.68f;

        /// <summary>How fast somebody gets up or down a step, in meters a second. Enough for the stairs of a pier.</summary>
        private const float Climbs = 2.4f;

        /// <summary>In meters a second.</summary>
        private const float Stroll = 2.1f, Hurry = 3.1f;

        /// <summary>The fastest the view turns by itself, in parts of a round a second (as an angle).</summary>
        public const float TurnsAtMost = 0.62f;

        /// <summary>How far behind the player the view stays, and how fast it moves closer if a wall is in the way.</summary>
        private const float Back = 4.4f, BackDriving = 7.4f, Nearest = 0.9f, Closes = 10;

        /// <summary>From above: how far away and how steep.</summary>
        private const float AboveFar = 62, AboveTilt = 0.95f;

        /// <summary>How far away one can still read a sign, in meters.</summary>
        private const float SignsTo = 62, SignsToOnLand = 230;

        /// <summary>The same in a home: how far behind, how far above and how steep.</summary>
        private const float BackInside = 2.4f, InsideFar = 17, InsideTilt = 1.08f, InsideDown = -0.13f;

        private readonly WalkPaths _paths;
        private List<(float X, float Y)> _way = new List<(float X, float Y)>();
        private (float X, float Y) _goal;
        private float _stuck, _far = Back, _lookGoal, _tiltGoal, _look, _tilt, _faces = float.NaN, _facesUp = 0.22f;
        private int _tries;

        /// <summary>True if what the player walks to has been brought nearer already.</summary>
        private bool _isFetched;

        /// <summary>After getting in or out the view glides over from where it was. In meters.</summary>
        private float _shiftX, _shiftY, _shiftUp;
        private bool _getsOut;
        private string _brought = "";

        public readonly WalkTown Town;
        public readonly WalkTraffic Traffic;
        public readonly WalkCrowd Crowd;

        /// <summary>For the reports to the maker of the game.</summary>
        public readonly WalkNotes Notes;

        /// <summary>The animals of ranch land and of ranches in a city, or null where there are none.</summary>
        public readonly WalkHerds? Herds;

        public WalkSight Sight { get; private set; } = WalkSight.Behind;

        /// <summary>How the thumb pushes, from -1 to 1 to the right and ahead.</summary>
        public float PushRight, PushAhead;

        /// <summary>True while a finger turns the view, so that it does not turn by itself.</summary>
        public bool IsLooking;

        public WalkCrowd.Person Player => Crowd.Player;

        /// <summary>What the player drives right now, or null on foot.</summary>
        public WalkRide? Riding { get; private set; }

        /// <summary>What stands at the side of the road and belongs to the player.</summary>
        public IReadOnlyList<WalkRide> Rides => Traffic.Rides;

        /// <summary>The home the player is in, or null outside.</summary>
        public WalkInside? Inside { get; private set; }

        /// <summary>How long the walk has gone on, for the waves. It begins again after an hour.</summary>
        public float Seconds { get; private set; }

        /// <summary>True while the player goes to a place that was tapped.</summary>
        public bool IsOnTheWay => _way.Count > 0;

        /// <param name="start">A lot to begin in front of, or null for a corner in the middle.</param>
        public Walk(WalkTown town, LotQuote? start = null)
        {
            Town = town;
            var luck = new WalkLuck(41);
            Traffic = new WalkTraffic(luck);
            Crowd = new WalkCrowd(luck);
            if (town.Range != null)
            {
                Traffic.Empty();
                start ??= town.Range.Nicest;
            }
            Herds = HerdsOf(town, null);
            Notes = new WalkNotes();
            _paths = new WalkPaths(town, Traffic, Herds);
            (float x, float y, float angle) = start != null ? WalkTown.InFrontOf(start) : (3 * WalkTown.Pitch + 9, 3 * WalkTown.Pitch - 1, 0.1f);
            Put(x, y, angle);
        }

        /// <summary>The same walk in a neighborhood that looks different now, for example because a house was finished.</summary>
        public Walk(WalkTown town, Walk before)
        {
            Town = town;
            Traffic = before.Traffic;
            Crowd = before.Crowd;
            Herds = HerdsOf(town, before.Herds);
            Notes = before.Notes;
            _paths = new WalkPaths(town, Traffic, Herds);
            (Riding, _brought, Inside) = (before.Riding, before._brought, before.Inside);
            (_look, _lookGoal, _tilt, _tiltGoal, _far, Sight) = (before._look, before._lookGoal, before._tilt, before._tiltGoal, before._far, before.Sight);
        }

        private void Put(float x, float y, float angle)
        {
            _paths.Find(ref x, ref y, x, y, false); // Away from anything that stands there.
            (Player.X, Player.Y, Player.Angle, Player.Pace, Player.Ground) = (x, y, angle, 0, Town.HighAt(x, y));
            _look = _lookGoal = angle;
            _tilt = _tiltGoal = 0.06f;
        }

        public void See(WalkSight sight)
        {
            if (sight == WalkSight.Behind && Sight != WalkSight.Behind) _far = Back;
            Sight = sight;
        }

        /// <summary>A finger turns the view. Angles, to the left and up.</summary>
        public void Look(float left, float up)
        {
            if (Sight == WalkSight.Above) return;
            _lookGoal += left;
            _tiltGoal = MathF.Max(-0.7f, MathF.Min(1.1f, _tiltGoal + up));
            _faces = float.NaN;
        }

        // ---- Going inside -----------------------------------------------------------------------------------

        public void GoIn(WalkInside inside)
        {
            if (Riding != null) return;
            Inside = inside;
            Notes.Add("went into " + WalkNotes.PlaceOf(inside.Home.Plan.Trade), 1);
            (float x, float y, float angle) = inside.Start;
            Stand(x, y, angle, inside.Z);
            _far = 1.4f;
        }

        /// <summary>Back to the sidewalk in front of the building.</summary>
        public void GoOut()
        {
            if (Inside == null) return;
            LotQuote lot = Inside.Lot;
            Inside = null;
            (float x, float y, float angle) = WalkTown.AtDoorOf(lot);
            (float startX, float startY) = WalkTown.PlaceOf(lot);
            (float nearX, float nearY) = PlaceOf(lot);
            (x, y) = (nearX + x - startX, nearY + y - startY);
            Stand(x, y, angle, Town.HighAt(x, y));
            _paths.Find(ref Player.X, ref Player.Y, x, y, false);
            _far = Back;
        }

        private void Stand(float x, float y, float angle, float high)
        {
            (Player.X, Player.Y, Player.Angle, Player.Pace, Player.Ground) = (x, y, angle, 0, high);
            _look = _lookGoal = angle;
            _tilt = _tiltGoal = Inside != null ? InsideDown : 0.02f;
            (_shiftX, _shiftY, _shiftUp, _faces) = (0, 0, 0, float.NaN);
            _way.Clear();
            GoingTo = null;
        }

        private bool IsFree(float x, float y) => Inside != null ? Inside.IsFree(x, y) : _paths.IsFree(x, y);

        private List<(float X, float Y)> WayTo(float x, float y, bool again) => Inside != null ? Inside.Find(Player.X, Player.Y, x, y) : _paths.Find(ref Player.X, ref Player.Y, x, y, again);

        // ---- Driving ---------------------------------------------------------------------------------------

        /// <summary>Puts what the player owns at the side of the road nearby. What is there already stays where it is.</summary>
        public void Bring(IReadOnlyList<WalkRide> rides)
        {
            string all = "";
            foreach (WalkRide ride in rides) all += ride.Id + "|" + ride.Paint + "|";
            if (all == _brought) return;
            _brought = all;
            if (Riding != null) Leave();
            Traffic.Rides.Clear();
            WalkRide.Park(rides, Player.X, Player.Y, Town, Traffic);
        }

        /// <summary>What the player walks to in order to get in, or null.</summary>
        public WalkRide? GoingTo { get; private set; }

        /// <summary>Nobody wants to walk further than this, in meters, to get something they left somewhere. It is brought to them instead.</summary>
        private const float TooFar = 100;

        /// <summary>Walks to its door first if it is not right here.</summary>
        public void GetIn(WalkRide ride)
        {
            if (Riding != null) return;
            float far = MathF.Abs(ride.X - Player.X) + MathF.Abs(ride.Y - Player.Y);
            _isFetched = far > TooFar;
            if (_isFetched) WalkRide.Park(new[] { ride }, Player.X, Player.Y, Town, Traffic);
            if (!ride.Covers(Player.X, Player.Y, 1.6f))
            {
                float side = ride.WideHalf + 0.6f;
                GoTo(ride.X - MathF.Sin(ride.Angle) * side, ride.Y + MathF.Cos(ride.Angle) * side);
                GoingTo = ride;
                if (_way.Count > 0) return;
            }
            Enter(ride);
        }

        private void Enter(WalkRide ride)
        {
            GoingTo = null;
            _way.Clear();
            _faces = float.NaN;
            _getsOut = false;
            Notes.Add(ride.IsBike ? "got on a motorcycle" : "got into a car", 1);
            Glide(() =>
            {
                Riding = ride;
                (Player.X, Player.Y, Player.Angle, Player.Pace) = (ride.X, ride.Y, ride.Angle, 0);
            });
            _tiltGoal = 0.02f;
        }

        /// <summary>Brakes first if it still drives.</summary>
        public void GetOut() => _getsOut = Riding != null;

        private void Leave()
        {
            WalkRide ride = Riding!;
            Glide(() =>
            {
                Riding = null;
                _getsOut = false;
                ride.Stop();

                // On the driver's side if there is room, and otherwise at the nearest place with room.
                (float cos, float sin, float side) = (MathF.Cos(ride.Angle), MathF.Sin(ride.Angle), ride.WideHalf + 0.6f);
                float end = ride.LongHalf + 0.8f;
                foreach ((float along, float way) in new[] { (0f, side), (0f, -side), (0f, side + 1), (0f, -side - 1), (-end, 0f), (end, 0f), (0f, side) })
                {
                    (Player.X, Player.Y) = (ride.X + cos * along - sin * way, ride.Y + sin * along + cos * way);
                    if (_paths.IsOpen(Player.X, Player.Y)) break;
                }
                _paths.StepOff(ref Player.X, ref Player.Y, true);
                (Player.Angle, Player.Pace) = (ride.Angle, 0);
            });
        }

        /// <summary>Whatever changes, the view starts where it was before.</summary>
        private void Glide(Action change)
        {
            WalkCamera before = Camera(0.5f);
            change();
            WalkCamera after = Camera(0.5f);
            (_shiftX, _shiftY, _shiftUp) = (_shiftX + before.X - after.X, _shiftY + before.Y - after.Y, _shiftUp + before.Z - after.Z);
        }

        private void Drive(float seconds)
        {
            WalkRide ride = Riding!;
            float push = MathF.Min(1, MathF.Sqrt(PushRight * PushRight + PushAhead * PushAhead)), goal = 0, steer = 0;
            if (!_getsOut && push > 0.1f)
            {
                if (Sight == WalkSight.Above)
                {
                    // The thumb points to where it should go on the screen.
                    float off = WalkCrowd.Shortest(MathF.PI / 2 + MathF.Atan2(-PushRight, PushAhead) - ride.Angle);
                    (goal, steer) = MathF.Abs(off) > 2.4f ? (-WalkRide.Backward, 0) : (push * WalkRide.Fastest, MathF.Max(-1, MathF.Min(1, off * 1.6f)));
                }
                else if (PushAhead < -0.35f) (goal, steer) = (PushAhead * WalkRide.Backward, -PushRight);
                else
                {
                    // Straight ahead means along the street and in its lane, so nobody has to steer to stay there, or to get past cars at the curb.
                    float off = WalkRide.OffStreet(ride.Angle);
                    (goal, steer) = (push * WalkRide.Fastest, MathF.Abs(PushRight) < 0.22f && MathF.Abs(off) < 0.6f ? MathF.Max(-1, MathF.Min(1, (off + ride.ToLane(ride.Angle)) * 1.4f)) : -PushRight * MathF.Abs(PushRight));
                }
            }
            ride.Drive(goal, steer, seconds, Town, Traffic, Crowd);
            (Player.X, Player.Y, Player.Angle) = (ride.X, ride.Y, ride.Angle);
            if (!IsLooking && Sight != WalkSight.Above && (MathF.Abs(ride.Speed) > 0.3f || _shiftX != 0)) Turn(ride.Angle, 0.02f, seconds);
            if (_getsOut && ride.Speed == 0) Leave();
        }

        /// <summary>What the player owns at a point of the screen, or null.</summary>
        public WalkRide? RideAt(float across, float down, float aspect)
        {
            WalkCamera camera = Camera(aspect);
            (float x, float y, float z) = camera.Way(across, down, aspect);
            WalkRide? best = null;
            float nearest = float.MaxValue;
            foreach (WalkRide ride in Rides)
            {
                if (ride == Riding || Inside != null) continue;
                for (float far = 0; far < MathF.Min(nearest, 90); far += 0.2f)
                {
                    float up = camera.Z + z * far;
                    if (up < 0) break;
                    if (up > ride.High + 0.3f || !ride.Covers(camera.X + x * far, camera.Y + y * far, 0.3f)) continue;
                    (best, nearest) = (ride, far);
                    break;
                }
            }
            return best;
        }

        /// <summary>Where the name of something the player owns belongs: over its roof.</summary>
        public bool SignOf(WalkRide ride, float aspect, out float across, out float down, out float far)
        {
            far = MathF.Sqrt((ride.X - Player.X) * (ride.X - Player.X) + (ride.Y - Player.Y) * (ride.Y - Player.Y));
            (across, down) = (0, 0);
            return Riding == null && Inside == null && far < 30 && Camera(aspect).Shows(ride.X, ride.Y, ride.High + 0.35f, aspect, out across, out down) && across > 0 && across < 1 && down > 0 && down < 1;
        }

        // ---- Walking ---------------------------------------------------------------------------------------

        /// <summary>Goes to a place on the ground.</summary>
        public void GoTo(float x, float y)
        {
            if (Riding != null) return;
            if (Inside == null) y = Town.Ashore(x, y);
            _goal = (x, y);
            GoingTo = null;
            (_stuck, _tries, _faces, _facesUp) = (0, 0, float.NaN, 0.22f);
            _way = WayTo(x, y, false);
        }

        /// <summary>Goes to the sidewalk in front of a lot and looks at it.</summary>
        public void GoTo(LotQuote lot)
        {
            (float x, float y, float angle) = InFrontOf(lot);
            GoTo(x, y);
            _faces = angle;
            if (_way.Count == 0) Face();
        }

        // ---- In a casino ------------------------------------------------------------------------------------

        /// <summary>How far away from a table one may stand and still play there.</summary>
        private const float Reaches = 1.2f;

        /// <summary>The table or the row of machines the player stands at, or null.</summary>
        public WalkTable? Table { get; private set; }

        private void FindTable()
        {
            (WalkTable? best, float nearest) = (null, Reaches * Reaches);
            if (Inside != null)
            {
                (float x, float z) = Inside.Into(Player.X, Player.Y);
                foreach (WalkTable one in Inside.Home.Tables)
                {
                    (float atX, float atZ) = one.Nearest(x, z);
                    float far = (atX - x) * (atX - x) + (atZ - z) * (atZ - z);
                    if (far < nearest) (best, nearest) = (one, far);
                }
            }
            Table = best;
        }

        /// <summary>The table or the machines at a point of the screen, or null.</summary>
        public WalkTable? TableAt(float across, float down, float aspect)
        {
            if (Inside == null) return null;
            WalkCamera camera = Camera(aspect);
            (float x, float y, float up) = camera.Way(across, down, aspect);
            (float fromX, float fromZ) = Inside.Into(camera.X, camera.Y);
            (float toX, float toZ) = Inside.Into(camera.X + x, camera.Y + y);
            float[] from = { fromX, camera.Z - Inside.Z, fromZ }, way = { toX - fromX, up, toZ - fromZ };
            (WalkTable? best, float nearest) = (null, float.MaxValue);
            foreach (WalkTable one in Inside.Home.Tables)
            {
                float[] low = { one.Low.X, one.Low.Y, one.Low.Z }, high = { one.High.X, one.High.Y, one.High.Z };
                (float into, float leaves) = (0, nearest);
                for (int i = 0; i < 3; i++)
                {
                    float per = 1 / (MathF.Abs(way[i]) < 1e-6f ? 1e-6f : way[i]), a = (low[i] - from[i]) * per, b = (high[i] - from[i]) * per;
                    (into, leaves) = (MathF.Max(into, MathF.Min(a, b)), MathF.Min(leaves, MathF.Max(a, b)));
                }
                if (into < leaves) (best, nearest) = (one, into);
            }
            return best;
        }

        /// <summary>Walks up to a table on the side where the player is, and looks at it.</summary>
        public void GoTo(WalkTable table)
        {
            if (Inside == null) return;
            (float x, float z) = Inside.Into(Player.X, Player.Y);
            (float atX, float atZ) = table.Nearest(x, z);
            float offX = x - atX, offZ = z - atZ, far = MathF.Max(.001f, MathF.Sqrt(offX * offX + offZ * offZ));
            if (far < .45f) (offX, offZ, far) = (0, 0, 1); // Right at it already.
            (float goalX, float goalZ) = (atX + offX / far * .5f, atZ + offZ / far * .5f);
            (float goX, float goY) = Inside.Out(goalX, goalZ);
            GoTo(goX, goY);
            (float endX, float endZ) = Inside.Into(_way.Count > 0 ? _way[^1].X : Player.X, _way.Count > 0 ? _way[^1].Y : Player.Y);
            (atX, atZ) = table.Inner(endX, endZ);
            _faces = MathF.Atan2(atZ - endZ, atX - endX) + (Inside.Back ? MathF.PI : 0);
            _facesUp = table.High.Y > 1.3f ? -0.08f : -0.42f; // Down at the cards, straight at a machine.
            if (_way.Count == 0) Face();
        }

        /// <summary>What a tap on the screen meets: a lot, or a place on the ground, or neither. From 0 to 1 from the left and from the top.</summary>
        public LotQuote? At(float across, float down, float aspect, out (float X, float Y)? ground)
        {
            WalkCamera camera = Camera(aspect);
            (float x, float y, float z) = camera.Way(across, down, aspect);
            ground = null;
            if (Inside != null)
            {
                float down_ = (camera.Z - Inside.Z) / MathF.Max(0.05f, -z);
                if (z < -0.05f) ground = (camera.X + x * down_, camera.Y + y * down_);
                return null;
            }
            if (!Town.Meets(camera.X, camera.Y, camera.Z, x, y, z, Sight == WalkSight.Above ? Player.Y : float.NaN, out LotQuote? lot, out float atX, out float atY)) return null;
            if (lot == null) ground = (atX, atY);
            return lot;
        }

        private static WalkHerds? HerdsOf(WalkTown town, WalkHerds? before)
        {
            var herds = new WalkHerds(town, before);
            return herds.Animals.Count > 0 ? herds : null;
        }

        /// <summary>Where one sees all of a lot, like <see cref="WalkTown.InFrontOf"/>, but in the round of the neighborhood that is nearest to the player.</summary>
        private (float X, float Y, float Angle) InFrontOf(LotQuote lot)
        {
            (float x, float y, float angle) = WalkTown.InFrontOf(lot);
            if (Town.Range != null) return (WalkTraffic.Near(x, Player.X, WalkRange.Around), WalkTraffic.Near(y, Player.Y, WalkRange.Around), angle);
            (float startX, float startY) = WalkTown.PlaceOf(lot);
            (float nearX, float nearY) = PlaceOf(lot);
            return (nearX + x - startX, nearY + y - startY, angle);
        }

        /// <summary>The nearest left corner of a lot, in the round of the neighborhood that is nearest to the player.</summary>
        public (float X, float Y) PlaceOf(LotQuote lot)
        {
            (float x, float y) = WalkTown.PlaceOf(lot);
            float half = WalkTown.Block / 2;
            return (WalkTraffic.Near(x + half, Player.X, Town.Columns * WalkTown.Pitch) - half, Town.NearY(y + half, Player.Y) - half);
        }

        /// <summary>Where a sign over a lot belongs: above its front, or over its roof when seen from above.</summary>
        /// <returns>False if it is too far away, or if a building stands between.</returns>
        public bool SignOf(LotQuote lot, float aspect, out float across, out float down, out float far)
        {
            (float x, float y) = PlaceOf(lot);
            (across, down) = (0, 0);
            WalkCamera camera = Camera(aspect);
            if (Sight == WalkSight.Above && !lot.IsRange) (x, y) = (x + (lot.Size == 1 ? WalkTown.Lot : WalkTown.Block) / 2, y + (lot.Size == 4 ? WalkTown.Block : WalkTown.Lot) / 2);
            else (x, y, _) = InFrontOf(lot);
            if (lot.IsRange) y += WalkTown.Street / 2 - WalkRange.Out; // Over the gate.
            far = MathF.Sqrt((x - Player.X) * (x - Player.X) + (y - Player.Y) * (y - Player.Y));
            if (far > (lot.IsRange ? SignsToOnLand : SignsTo) || Inside != null) return false;
            float z = lot.IsRange ? 5.1f : Sight != WalkSight.Above ? 3.5f : (WalkTown.GoneOf(Player.Y - y - (lot.Size == 4 ? WalkTown.Block : WalkTown.Lot) / 2, Town.HighOf(lot)) > 0.5f ? WalkTown.CutAt : MathF.Min(Town.HighOf(lot), 24)) + 1;
            if (!camera.Shows(x, y, z, aspect, out across, out down) || across < 0 || across > 1 || down < 0 || down > 1) return false;
            if (Sight == WalkSight.Above) return true;
            float wayX = x - camera.X, wayY = y - camera.Y, wayZ = z - camera.Z, length = MathF.Sqrt(wayX * wayX + wayY * wayY + wayZ * wayZ);
            return !Town.Meets(camera.X, camera.Y, camera.Z, wayX / length, wayY / length, wayZ / length, float.NaN, out _, out float atX, out float atY) || MathF.Abs(atX - camera.X) + MathF.Abs(atY - camera.Y) > MathF.Abs(wayX) + MathF.Abs(wayY) - 1;
        }

        public void Step(float seconds)
        {
            if (!(seconds > 0)) return;
            seconds = MathF.Min(seconds, 0.05f);
            Seconds = (Seconds + seconds) % 3600;
            float soft = 1 - MathF.Exp(-9 * seconds), shift = MathF.Sqrt(_shiftX * _shiftX + _shiftY * _shiftY + _shiftUp * _shiftUp), stays = shift < 0.01f ? 0 : 1 - MathF.Min(2.6f, 7 / shift) * seconds;
            (_shiftX, _shiftY, _shiftUp) = (_shiftX * stays, _shiftY * stays, _shiftUp * stays);
            if (Riding != null) Drive(seconds);
            else StepOn(seconds);
            _look += (_lookGoal - _look) * soft;
            _tilt += (_tiltGoal - _tilt) * soft;
            if (Inside != null) foreach (WalkCrowd.Person one in Inside.People) one.Waits += seconds;
            Herds?.Graze(seconds, Player.X, Player.Y);
            Crowd.Walk(seconds, Player.X, Player.Y, Town, Herds);
            if (Town.Range == null) Traffic.Drive(seconds, Player.X, Player.Y, Town.Shore != null);
            KeepBack(seconds);
            FindTable();
            Notes.Notice(this, seconds);
        }

        private void StepOn(float seconds)
        {
            float push = MathF.Min(1, MathF.Sqrt(PushRight * PushRight + PushAhead * PushAhead)), goal = 0, heading = Player.Angle, longest = float.MaxValue;
            if (push > 0.08f)
            {
                _way.Clear();
                _faces = float.NaN;
                GoingTo = null;
                heading = (Sight == WalkSight.Above ? MathF.PI / 2 : _look) + MathF.Atan2(-PushRight, PushAhead);
                goal = push * (push > 0.92f ? Hurry : Stroll);
            }
            else if (_way.Count > 0)
            {
                (float x, float y) = (_way[0].X - Player.X, _way[0].Y - Player.Y);
                longest = MathF.Sqrt(x * x + y * y);
                if (longest < 0.06f)
                {
                    _way.RemoveAt(0);
                    if (_way.Count == 0) Face();
                }
                else
                {
                    heading = MathF.Atan2(y, x);
                    goal = _way.Count == 1 ? MathF.Max(0.8f, MathF.Min(Hurry, longest * 1.6f)) : Hurry;
                }
            }

            Player.Pace += (goal - Player.Pace) * MathF.Min(1, seconds * 7);
            if (goal > 0)
            {
                float length = MathF.Min(Player.Pace * seconds, longest); // Exactly along the way it found.
                if (Move(MathF.Cos(heading) * length, MathF.Sin(heading) * length)) _stuck = 0;
                else
                {
                    Player.Pace *= 0.8f;
                    if (_way.Count > 0 && (_stuck += seconds) > 0.8f)
                    {
                        // A car stands in the way.
                        _stuck = 0;
                        if (++_tries > 8) _way.Clear();
                        else _way = WayTo(_goal.X, _goal.Y, true);
                    }
                }
                Player.Angle += WalkCrowd.Shortest(heading - Player.Angle) * MathF.Min(1, seconds * 9);
                Follow(heading, push > 0.08f, seconds);
            }
            if (!float.IsNaN(_faces) && _way.Count == 0) Turn(_faces, 0, seconds);
            if (Inside == null) Player.Ground += MathF.Max(-Climbs * seconds, MathF.Min(Climbs * seconds, Town.HighAt(Player.X, Player.Y) - Player.Ground));
            WalkCrowd.Step(Player, seconds);
            if (GoingTo == null || _way.Count > 0) return;
            if (GoingTo.Covers(Player.X, Player.Y, 5)) Enter(GoingTo);
            else if (_isFetched) GoingTo = null;
            else
            {
                // There is no way to it, so somebody brings it.
                WalkRide ride = GoingTo;
                WalkRide.Park(new[] { ride }, Player.X, Player.Y, Town, Traffic);
                GetIn(ride);
                _isFetched = true; // Only once.
            }
        }

        /// <summary>Slides along what is in the way.</summary>
        private bool Move(float x, float y)
        {
            if (IsFree(Player.X + x, Player.Y + y)) (Player.X, Player.Y) = (Player.X + x, Player.Y + y);
            else if (MathF.Abs(x) > 1e-4f && IsFree(Player.X + x, Player.Y)) Player.X += x;
            else if (MathF.Abs(y) > 1e-4f && IsFree(Player.X, Player.Y + y)) Player.Y += y;
            else
            {
                // Never stays inside something that drove up.
                if (!IsFree(Player.X, Player.Y)) (Player.X, Player.Y) = (Player.X + x, Player.Y + y);
                return false;
            }
            return true;
        }

        /// <summary>The view turns along with the way, slowly and never more than needed.</summary>
        private void Follow(float heading, bool isPushed, float seconds)
        {
            if (IsLooking || Sight == WalkSight.Above) return;
            if (!isPushed) Turn(heading, Sight == WalkSight.Eyes ? 0.12f : 0.35f, seconds);
            else if (Sight == WalkSight.Behind) _lookGoal += MathF.Max(-0.9f, MathF.Min(0.9f, WalkCrowd.Shortest(heading - _lookGoal))) * seconds * 0.55f;
        }

        private void Turn(float to, float enough, float seconds)
        {
            float off = WalkCrowd.Shortest(to - _lookGoal);
            if (MathF.Abs(off) <= enough) return;
            float rest = off - MathF.Sign(off) * enough, step = MathF.Max(-1, MathF.Min(1, rest * 1.7f)) * TurnsAtMost * seconds;
            _lookGoal += step;
        }

        /// <summary>At the end of the way to a lot: look at it.</summary>
        private void Face()
        {
            if (!float.IsNaN(_faces)) _tiltGoal = _facesUp;
        }

        // ---- The view --------------------------------------------------------------------------------------

        /// <summary>Behind the player it comes closer before a wall gets between them, softly, and goes back slowly.</summary>
        private void KeepBack(float seconds)
        {
            if (Sight != WalkSight.Behind) return;
            float now = Room(0, 0), soon = now, pace = Player.Pace;
            foreach (float turn in new[] { -0.5f, -0.25f, 0.25f, 0.5f }) soon = MathF.Min(soon, Room(turn, 0));
            soon = MathF.Min(soon, MathF.Min(Room(0, pace * 0.5f), Room(0, pace)));
            _far += _far > now ? MathF.Max(now - _far, -Closes * seconds) : MathF.Max(-7, MathF.Min(1.5f, (soon - _far) * 4)) * seconds; // Never a jump, even if a wall is in the way for a blink.
        }

        /// <summary>How far back there is no wall, from where the player will be.</summary>
        private float Room(float turn, float ahead)
        {
            float back = Inside != null ? BackInside : Riding == null ? Back : Riding.IsBike ? BackDriving - 2 : BackDriving;
            float backX = -MathF.Cos(_look + turn), backY = -MathF.Sin(_look + turn), x = Player.X + MathF.Cos(Player.Angle) * ahead + MathF.Sin(_look) * 0.45f, y = Player.Y + MathF.Sin(Player.Angle) * ahead - MathF.Cos(_look) * 0.45f;
            for (float far = 0.4f; far <= back + 0.2f; far += 0.1f) if (Inside != null ? Inside.Hides(x + backX * far, y + backY * far, 1.8f) : Town.IsWall(x + backX * far, y + backY * far)) return MathF.Max(Inside != null ? 0.5f : Nearest, far - 0.35f);
            return back;
        }

        /// <param name="aspect">The width of the picture for a height of 1.</param>
        public WalkCamera Camera(float aspect)
        {
            WalkCamera camera = Watch(aspect);
            (camera.X, camera.Y, camera.Z) = (camera.X + _shiftX, camera.Y + _shiftY, camera.Z + _shiftUp);
            return camera;
        }

        private WalkCamera Watch(float aspect)
        {
            bool isUpright = aspect < 1;
            static float Between(float at, float low, float high, float half) => high - low <= 2 * half ? (low + high) / 2 : MathF.Max(low + half, MathF.Min(high - half, at)); // Stays over the rooms.
            float Degrees(float value) => value * MathF.PI / 180;
            if (Sight == WalkSight.Above && Inside != null)
                return new WalkCamera { X = Between(Player.X, Inside.West, Inside.East, InsideFar * MathF.Tan(Degrees(isUpright ? 23 : 15)) * aspect - 0.5f), Y = Between(Player.Y, Inside.South, Inside.North, InsideFar * MathF.Tan(Degrees(isUpright ? 23 : 15)) / MathF.Sin(InsideTilt) - 0.5f) - MathF.Cos(InsideTilt) * InsideFar, Z = Inside.Z + 1 + MathF.Sin(InsideTilt) * InsideFar, Angle = MathF.PI / 2, Tilt = -InsideTilt, Opening = Degrees(isUpright ? 46 : 30) };
            if (Sight == WalkSight.Above)
                return new WalkCamera { X = Player.X, Y = Player.Y - MathF.Cos(AboveTilt) * AboveFar, Z = 1 + MathF.Sin(AboveTilt) * AboveFar, Angle = MathF.PI / 2, Tilt = -AboveTilt, Opening = Degrees(isUpright ? 44 : 28) };
            float opening = Degrees(isUpright ? 74 : 56);
            if (Riding != null)
            {
                (float up, float ahead, float left) = Riding.Seat;
                (float cos, float sin) = (MathF.Cos(Riding.Angle), MathF.Sin(Riding.Angle));
                if (Sight == WalkSight.Eyes) return new WalkCamera { X = Riding.X + cos * ahead - sin * left, Y = Riding.Y + sin * ahead + cos * left, Z = up, Angle = _look, Tilt = _tilt, Opening = opening };
                float down = _tilt - 0.2f, off = MathF.Cos(down) * _far;
                return new WalkCamera { X = Riding.X - MathF.Cos(_look) * off, Y = Riding.Y - MathF.Sin(_look) * off, Z = MathF.Max(0.6f, 1.35f - MathF.Sin(down) * _far), Angle = _look, Tilt = down, Opening = opening };
            }
            if (Sight == WalkSight.Eyes) return new WalkCamera { X = Player.X, Y = Player.Y, Z = Player.Ground + Eyes, Angle = _look, Tilt = _tilt, Opening = opening };
            if (Inside != null) return Behind(_tilt - 0.16f * MathF.Min(1, _far / BackInside), opening); // With a wall right behind, it looks at the room and not at the floor.
            float tilt = _tilt - 0.16f, level = MathF.Cos(tilt) * _far;
            return new WalkCamera
            {
                X = Player.X + MathF.Sin(_look) * 0.45f - MathF.Cos(_look) * level, Y = Player.Y - MathF.Cos(_look) * 0.45f - MathF.Sin(_look) * level,
                Z = Player.Ground + MathF.Max(0.32f, Eyes + 0.12f - MathF.Sin(tilt) * _far), Angle = _look, Tilt = tilt, Opening = opening,
            };
        }

        /// <summary>Behind the player in a home, but always on the same side of the walls.</summary>
        private WalkCamera Behind(float tilt, float opening)
        {
            float level = MathF.Cos(tilt) * _far, offX = MathF.Sin(_look) * 0.35f - MathF.Cos(_look) * level, offY = -MathF.Cos(_look) * 0.35f - MathF.Sin(_look) * level, share = 0;
            for (int i = 1; i <= 24 && !Inside!.Hides(Player.X + offX * i / 24, Player.Y + offY * i / 24, 1.8f); i++) share = i / 24f;
            return new WalkCamera
            {
                X = Player.X + offX * share, Y = Player.Y + offY * share, Z = Player.Ground + MathF.Max(0.32f, MathF.Min(Inside!.Home.High - 0.25f, Eyes + 0.12f - MathF.Sin(tilt) * _far * share)), Angle = _look, Tilt = tilt, Opening = opening,
            };
        }
    }
}
