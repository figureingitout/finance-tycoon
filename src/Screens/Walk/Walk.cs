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
        private const float Eyes = 1.86f;

        /// <summary>In meters a second.</summary>
        private const float Stroll = 2.1f, Hurry = 3.1f;

        /// <summary>The fastest the view turns by itself, in parts of a round a second (as an angle).</summary>
        public const float TurnsAtMost = 0.62f;

        /// <summary>How far behind the player the view stays, and how fast it moves closer if a wall is in the way.</summary>
        private const float Back = 4.4f, Nearest = 0.9f, Closes = 10;

        /// <summary>From above: how far away and how steep.</summary>
        private const float AboveFar = 62, AboveTilt = 0.95f;

        /// <summary>How far away one can still read a sign, in meters.</summary>
        private const float SignsTo = 62;

        private readonly WalkPaths _paths;
        private List<(float X, float Y)> _way = new List<(float X, float Y)>();
        private (float X, float Y) _goal;
        private float _stuck, _far = Back, _lookGoal, _tiltGoal, _look, _tilt, _faces = float.NaN;
        private int _tries;

        public readonly WalkTown Town;
        public readonly WalkTraffic Traffic;
        public readonly WalkCrowd Crowd;

        public WalkSight Sight { get; private set; } = WalkSight.Behind;

        /// <summary>How the thumb pushes, from -1 to 1 to the right and ahead.</summary>
        public float PushRight, PushAhead;

        /// <summary>True while a finger turns the view, so that it does not turn by itself.</summary>
        public bool IsLooking;

        public WalkCrowd.Person Player => Crowd.Player;

        /// <summary>True while the player goes to a place that was tapped.</summary>
        public bool IsOnTheWay => _way.Count > 0;

        /// <param name="start">A lot to begin in front of, or null for a corner in the middle.</param>
        public Walk(WalkTown town, LotQuote? start = null)
        {
            Town = town;
            var luck = new WalkLuck(41);
            Traffic = new WalkTraffic(luck);
            Crowd = new WalkCrowd(luck);
            _paths = new WalkPaths(town, Traffic);
            (float x, float y, float angle) = start != null ? WalkTown.InFrontOf(start) : (3 * WalkTown.Pitch + 9, 3 * WalkTown.Pitch - 1, 0.1f);
            Put(x, y, angle);
        }

        /// <summary>The same walk in a neighborhood that looks different now, for example because a house was finished.</summary>
        public Walk(WalkTown town, Walk before)
        {
            Town = town;
            Traffic = before.Traffic;
            Crowd = before.Crowd;
            _paths = new WalkPaths(town, Traffic);
            (_look, _lookGoal, _tilt, _tiltGoal, _far, Sight) = (before._look, before._lookGoal, before._tilt, before._tiltGoal, before._far, before.Sight);
        }

        private void Put(float x, float y, float angle)
        {
            _paths.Find(ref x, ref y, x, y, false); // Away from anything that stands there.
            (Player.X, Player.Y, Player.Angle, Player.Pace) = (x, y, angle, 0);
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

        /// <summary>Goes to a place on the ground.</summary>
        public void GoTo(float x, float y)
        {
            _goal = (x, y);
            (_stuck, _tries, _faces) = (0, 0, float.NaN);
            _way = _paths.Find(ref Player.X, ref Player.Y, x, y, false);
        }

        /// <summary>Goes to the sidewalk in front of a lot and looks at it.</summary>
        public void GoTo(LotQuote lot)
        {
            (float x, float y, float angle) = WalkTown.InFrontOf(lot);
            (float startX, float startY) = WalkTown.PlaceOf(lot);
            (float nearX, float nearY) = PlaceOf(lot);
            GoTo(nearX + x - startX, nearY + y - startY);
            _faces = angle;
            if (_way.Count == 0) Face();
        }

        /// <summary>What a tap on the screen meets: a lot, or a place on the ground, or neither. From 0 to 1 from the left and from the top.</summary>
        public LotQuote? At(float across, float down, float aspect, out (float X, float Y)? ground)
        {
            WalkCamera camera = Camera(aspect);
            (float x, float y, float z) = camera.Way(across, down, aspect);
            ground = null;
            if (!Town.Meets(camera.X, camera.Y, camera.Z, x, y, z, Sight == WalkSight.Above ? Player.Y : float.NaN, out LotQuote? lot, out float atX, out float atY)) return null;
            if (lot == null) ground = (atX, atY);
            return lot;
        }

        /// <summary>The nearest left corner of a lot, in the round of the neighborhood that is nearest to the player.</summary>
        public (float X, float Y) PlaceOf(LotQuote lot)
        {
            (float x, float y) = WalkTown.PlaceOf(lot);
            float half = WalkTown.Block / 2;
            return (WalkTraffic.Near(x + half, Player.X, LotMaker.Side * WalkTown.Pitch) - half, WalkTraffic.Near(y + half, Player.Y, Town.Rows * WalkTown.Pitch) - half);
        }

        /// <summary>Where a sign over a lot belongs: above its front, or over its roof when seen from above.</summary>
        /// <returns>False if it is too far away, or if a building stands between.</returns>
        public bool SignOf(LotQuote lot, float aspect, out float across, out float down, out float far)
        {
            (float x, float y) = PlaceOf(lot);
            (float frontX, float frontY, _) = WalkTown.InFrontOf(lot);
            (float startX, float startY) = WalkTown.PlaceOf(lot);
            (across, down) = (0, 0);
            WalkCamera camera = Camera(aspect);
            if (Sight == WalkSight.Above) (x, y) = (x + (lot.Size == 1 ? WalkTown.Lot : WalkTown.Block) / 2, y + (lot.Size == 4 ? WalkTown.Block : WalkTown.Lot) / 2);
            else (x, y) = (x + frontX - startX, y + frontY - startY);
            far = MathF.Sqrt((x - Player.X) * (x - Player.X) + (y - Player.Y) * (y - Player.Y));
            if (far > SignsTo) return false;
            float z = Sight != WalkSight.Above ? 3.5f : (WalkTown.GoneOf(Player.Y - y - (lot.Size == 4 ? WalkTown.Block : WalkTown.Lot) / 2, Town.HighOf(lot)) > 0.5f ? WalkTown.CutAt : MathF.Min(Town.HighOf(lot), 24)) + 1;
            if (!camera.Shows(x, y, z, aspect, out across, out down) || across < 0 || across > 1 || down < 0 || down > 1) return false;
            if (Sight == WalkSight.Above) return true;
            float wayX = x - camera.X, wayY = y - camera.Y, wayZ = z - camera.Z, length = MathF.Sqrt(wayX * wayX + wayY * wayY + wayZ * wayZ);
            return !Town.Meets(camera.X, camera.Y, camera.Z, wayX / length, wayY / length, wayZ / length, float.NaN, out _, out float atX, out float atY) || MathF.Abs(atX - camera.X) + MathF.Abs(atY - camera.Y) > MathF.Abs(wayX) + MathF.Abs(wayY) - 1;
        }

        public void Step(float seconds)
        {
            if (!(seconds > 0)) return;
            seconds = MathF.Min(seconds, 0.05f);
            float push = MathF.Min(1, MathF.Sqrt(PushRight * PushRight + PushAhead * PushAhead)), goal = 0, heading = Player.Angle, longest = float.MaxValue;
            if (push > 0.08f)
            {
                _way.Clear();
                _faces = float.NaN;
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
                        else _way = _paths.Find(ref Player.X, ref Player.Y, _goal.X, _goal.Y, true);
                    }
                }
                Player.Angle += WalkCrowd.Shortest(heading - Player.Angle) * MathF.Min(1, seconds * 9);
                Follow(heading, push > 0.08f, seconds);
            }
            float soft = 1 - MathF.Exp(-9 * seconds);
            if (!float.IsNaN(_faces) && _way.Count == 0) Turn(_faces, 0, seconds);
            _look += (_lookGoal - _look) * soft;
            _tilt += (_tiltGoal - _tilt) * soft;

            WalkCrowd.Step(Player, seconds);
            Crowd.Walk(seconds, Player.X, Player.Y, Town.Rows);
            Traffic.Drive(seconds, Player.X, Player.Y);
            KeepBack(seconds);
        }

        /// <summary>Slides along what is in the way.</summary>
        private bool Move(float x, float y)
        {
            if (_paths.IsFree(Player.X + x, Player.Y + y)) (Player.X, Player.Y) = (Player.X + x, Player.Y + y);
            else if (MathF.Abs(x) > 1e-4f && _paths.IsFree(Player.X + x, Player.Y)) Player.X += x;
            else if (MathF.Abs(y) > 1e-4f && _paths.IsFree(Player.X, Player.Y + y)) Player.Y += y;
            else
            {
                // Never stays inside something that drove up.
                if (!_paths.IsFree(Player.X, Player.Y)) (Player.X, Player.Y) = (Player.X + x, Player.Y + y);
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
            if (!float.IsNaN(_faces)) _tiltGoal = 0.22f;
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
            float backX = -MathF.Cos(_look + turn), backY = -MathF.Sin(_look + turn), x = Player.X + MathF.Cos(Player.Angle) * ahead + MathF.Sin(_look) * 0.45f, y = Player.Y + MathF.Sin(Player.Angle) * ahead - MathF.Cos(_look) * 0.45f;
            for (float far = 0.4f; far <= Back + 0.2f; far += 0.1f) if (Town.IsWall(x + backX * far, y + backY * far)) return MathF.Max(Nearest, far - 0.35f);
            return Back;
        }

        /// <param name="aspect">The width of the picture for a height of 1.</param>
        public WalkCamera Camera(float aspect)
        {
            bool isUpright = aspect < 1;
            float Degrees(float value) => value * MathF.PI / 180;
            if (Sight == WalkSight.Above)
                return new WalkCamera { X = Player.X, Y = Player.Y - MathF.Cos(AboveTilt) * AboveFar, Z = 1 + MathF.Sin(AboveTilt) * AboveFar, Angle = MathF.PI / 2, Tilt = -AboveTilt, Opening = Degrees(isUpright ? 44 : 28) };
            float opening = Degrees(isUpright ? 74 : 56);
            if (Sight == WalkSight.Eyes) return new WalkCamera { X = Player.X, Y = Player.Y, Z = Eyes, Angle = _look, Tilt = _tilt, Opening = opening };
            float tilt = _tilt - 0.16f, level = MathF.Cos(tilt) * _far;
            return new WalkCamera
            {
                X = Player.X + MathF.Sin(_look) * 0.45f - MathF.Cos(_look) * level, Y = Player.Y - MathF.Cos(_look) * 0.45f - MathF.Sin(_look) * level,
                Z = MathF.Max(0.5f, Eyes + 0.12f - MathF.Sin(tilt) * _far), Angle = _look, Tilt = tilt, Opening = opening,
            };
        }
    }
}
