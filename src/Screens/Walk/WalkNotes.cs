using System;
using System.Collections.Generic;

namespace Tycoon.Screens
{
    /// <summary>What the reports to the maker of the game say about walks: how long and how far, in which view, which kinds of places somebody went into, and where they could not go on. No names and no addresses.</summary>
    public sealed class WalkNotes
    {
        /// <summary>Somebody who wants to go on and gets nowhere for so many seconds is stuck. That long ago they were somewhere else.</summary>
        internal const float StuckAfter = 5, StuckWithin = 0.5f;

        private readonly SortedDictionary<string, double> _amounts = new SortedDictionary<string, double>(StringComparer.Ordinal);
        private float _x = float.NaN, _y, _still, _stillX, _stillY;
        private bool _isSolid;

        /// <summary>What the player does now, for how smoothly it runs.</summary>
        public static string Doing(Walk walk) =>
            walk.Inside != null ? "walk inside" : walk.Riding != null ? "walk while driving" : walk.Town.Range != null ? "walk in ranch country" : walk.Town.Shore != null && walk.Player.Y < 0 ? "walk at the sea" : "walk";

        /// <summary>Something that happened.</summary>
        public void Add(string what, double amount)
        {
            _amounts.TryGetValue(what, out double before);
            _amounts[what] = before + amount;
        }

        /// <summary>Takes down one step of a walk.</summary>
        internal void Notice(Walk walk, float seconds)
        {
            string how = walk.Inside != null ? "inside" : walk.Riding == null ? "on foot" : walk.Riding!.IsBike ? "on a motorcycle" : "in a car";
            Add("seconds " + how, seconds);
            Add("seconds " + (walk.Sight == WalkSight.Behind ? "seen from behind" : walk.Sight == WalkSight.Eyes ? "through their eyes" : "seen from above"), seconds);
            if (walk.Town.Range != null) Add("seconds in ranch country", seconds);
            (float x, float y) = (walk.Player.X, walk.Player.Y);
            if (walk.Town.Shore != null && y < 0) Add("seconds at the sea", seconds);
            float far = float.IsNaN(_x) ? 0 : MathF.Sqrt((x - _x) * (x - _x) + (y - _y) * (y - _y));
            (_x, _y) = (x, y);
            if (far < 3) Add("meters " + how, far); // More than that is the way through a door.

            bool wants = walk.IsOnTheWay || walk.PushAhead * walk.PushAhead + walk.PushRight * walk.PushRight > 0.25f;
            _still = !wants || float.IsNaN(_stillX) || (x - _stillX) * (x - _stillX) + (y - _stillY) * (y - _stillY) > StuckWithin * StuckWithin ? 0 : _still + seconds;
            if (_still == 0) (_stillX, _stillY) = (x, y);
            if (_still > StuckAfter)
            {
                _still = 0;
                Add(walk.IsOnTheWay ? "times stuck on the way " + how : "times held up " + how, 1); // The second is mostly somebody who pushes against a wall.
            }

            // Nobody should ever stand in a wall.
            bool isSolid = walk.Inside == null && walk.Riding == null && walk.Town.IsSolid(x, y);
            if (isSolid && !_isSolid) Add("times in something solid", 1);
            _isSolid = isSolid;
        }

        /// <summary>Hands over whole numbers of what was noticed, and keeps the rest.</summary>
        public void Take(Action<string, long> tell)
        {
            foreach (string what in new List<string>(_amounts.Keys))
            {
                long whole = (long)_amounts[what];
                if (whole == 0) continue;
                _amounts[what] -= whole;
                tell(what, whole);
            }
        }

        /// <summary>What kind of place has these rooms.</summary>
        internal static string PlaceOf(WalkTrade trade) => trade switch
        {
            WalkTrade.Home => "a home", WalkTrade.Office => "an office", WalkTrade.Casino => "a casino", WalkTrade.Cars => "a car dealer", WalkTrade.Bikes => "a motorcycle dealer", WalkTrade.Jeweler => "a jeweler", _ => "a shop",
        };
    }
}
