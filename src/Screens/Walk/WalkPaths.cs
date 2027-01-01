using System;
using System.Collections.Generic;

namespace Tycoon.Screens
{
    /// <summary>Finds ways on foot. Everybody needs a third of a meter of room to each side.</summary>
    internal sealed class WalkPaths
    {
        /// <summary>Half as wide as somebody who walks, and a little more room for a way that is planned.</summary>
        private const float Body = 0.3f, Planned = 0.33f;

        /// <summary>How much more a step on the road counts than one on the sidewalk.</summary>
        private const float Road = 2.2f;

        /// <summary>How far around the way it looks, in meters, and after how many steps it gives up.</summary>
        private const int Around = 45, Least = 60, Most = 330, Steps = 60_000;

        private readonly WalkTown _town;
        private readonly WalkTraffic _traffic;

        /// <summary>True while a way also has to go around the cars that are there right now.</summary>
        private bool _avoidsCars;

        public WalkPaths(WalkTown town, WalkTraffic traffic)
        {
            _town = town;
            _traffic = traffic;
        }

        /// <summary>It looks at spots closer together than the thinnest post is wide, so that none slips through between them.</summary>
        private bool HasRoom(float x, float y, float body)
        {
            for (int i = -3; i <= 3; i++)
            {
                if (_town.IsSolid(x + body * i / 3, y) || (i != 0 && _town.IsSolid(x, y + body * i / 3))) return false;
            }
            return true;
        }

        /// <summary>True if somebody can stand here now.</summary>
        public bool IsFree(float x, float y) => HasRoom(x, y, Body) && !_traffic.Blocks(x, y);

        /// <summary>True if somebody can stand here and also walk away from here to several sides.</summary>
        public bool IsOpen(float x, float y)
        {
            _avoidsCars = true;
            if (!IsClear(x, y, x, y)) return false;
            int ways = 0;
            for (int i = 0; i < 16; i++) if (IsClear(x, y, x + MathF.Cos(i * MathF.PI / 8), y + MathF.Sin(i * MathF.PI / 8))) ways++;
            return ways >= 4;
        }

        /// <summary>True if there is room all along a straight line. It looks close enough together to notice a thin fence.</summary>
        private bool IsClear(float fromX, float fromY, float toX, float toY)
        {
            float far = MathF.Sqrt((toX - fromX) * (toX - fromX) + (toY - fromY) * (toY - fromY));
            int parts = Math.Max(1, (int)MathF.Ceiling(far / 0.1f));
            for (int i = 1; i <= parts; i++)
            {
                float x = fromX + (toX - fromX) * i / parts, y = fromY + (toY - fromY) * i / parts;
                if (!HasRoom(x, y, Planned) || (_avoidsCars && _traffic.Blocks(x, y))) return false;
            }
            return true;
        }

        private bool IsGood(float x, float y) => _avoidsCars ? IsOpen(x, y) : IsClear(x, y, x, y);

        /// <summary>Somebody too close to a wall or a fence to set off, or wedged between a car and a post, gets the nearest spot with room, without passing through anything.</summary>
        public void StepOff(ref float x, ref float y, bool avoidsCars)
        {
            _avoidsCars = avoidsCars;
            if (IsGood(x, y)) return;
            for (int ring = 1; ring < 16; ring++)
            {
                for (int i = 0; i < 16; i++)
                {
                    float toX = x + MathF.Cos(i * MathF.PI / 8) * ring / 10, toY = y + MathF.Sin(i * MathF.PI / 8) * ring / 10;
                    if (!IsGood(toX, toY)) continue;
                    bool isOpen = true;
                    for (int part = 1; part < 10; part++) isOpen &= !_town.IsSolid(x + (toX - x) * part / 10, y + (toY - y) * part / 10);
                    if (!isOpen) continue;
                    (x, y) = (toX, toY);
                    return;
                }
            }
        }

        /// <summary>The corners of the way to a place, or to the nearest spot one can reach.</summary>
        /// <param name="x">Where it starts. It may move a little, away from a wall.</param>
        public List<(float X, float Y)> Find(ref float x, ref float y, float toX, float toY, bool avoidsCars)
        {
            StepOff(ref x, ref y, avoidsCars);

            // Squares of one meter, counted from the start.
            int half = Math.Max(Least, Math.Min(Most, (int)MathF.Ceiling(MathF.Sqrt((toX - x) * (toX - x) + (toY - y) * (toY - y))) + Around)), size = 2 * half + 1, start = half * size + half;
            float left = x - half, near = y - half;
            int goalX = Math.Max(0, Math.Min(size - 1, (int)MathF.Round(toX - left))), goalY = Math.Max(0, Math.Min(size - 1, (int)MathF.Round(toY - near)));
            var from = new int[size * size];
            var cost = new float[size * size];
            Array.Fill(from, -1);
            Array.Fill(cost, float.MaxValue);
            var open = new Heap();
            open.Add(0, start);
            cost[start] = 0;
            int best = start;
            float bestFar = float.MaxValue;
            for (int step = 0; open.Count > 0 && step < (avoidsCars ? Steps / 4 : Steps); step++)
            {
                int at = open.Take(), column = at % size, row = at / size;
                float far = Far(column - goalX, row - goalY);
                if (far < bestFar)
                {
                    (best, bestFar) = (at, far);
                    if (far < 1) break;
                }
                for (int i = 0; i < 9; i++)
                {
                    int acrossBy = i % 3 - 1, upBy = i / 3 - 1, nextColumn = column + acrossBy, nextRow = row + upBy;
                    if (i == 4 || nextColumn < 0 || nextRow < 0 || nextColumn >= size || nextRow >= size) continue;
                    int next = nextRow * size + nextColumn;
                    float total = cost[at] + Far(acrossBy, upBy) * (IsRoad(left + nextColumn, near + nextRow) ? Road : 1);
                    if (total >= cost[next] - 1e-4f || !IsClear(left + column, near + row, left + nextColumn, near + nextRow)) continue;
                    cost[next] = total;
                    from[next] = at;
                    open.Add(total + Far(nextColumn - goalX, nextRow - goalY) * 1.25f, next);
                }
            }

            var squares = new List<(float X, float Y)>();
            for (int at = best; at != start; at = from[at]) squares.Add((left + at % size, near + at / size));
            squares.Reverse();

            // Straight pieces instead of steps.
            var way = new List<(float X, float Y)>();
            (float X, float Y) here = (x, y);
            for (int i = 0; i < squares.Count;)
            {
                int far = Math.Min(squares.Count - 1, i + 24);
                while (far > i && !IsClear(here.X, here.Y, squares[far].X, squares[far].Y)) far--;
                way.Add(here = squares[far]);
                i = far + 1;
            }
            if (bestFar < 2 && IsClear(here.X, here.Y, toX, toY)) way.Add((toX, toY));
            return way;
        }

        private static float Far(float x, float y) => MathF.Sqrt(x * x + y * y);

        private static bool IsRoad(float x, float y)
        {
            float inX = x - MathF.Floor(x / WalkTown.Pitch) * WalkTown.Pitch, inY = y - MathF.Floor(y / WalkTown.Pitch) * WalkTown.Pitch;
            const float low = WalkTown.Block + WalkTown.Sidewalk, high = WalkTown.Pitch - WalkTown.Sidewalk;
            return (inX > low && inX < high) || (inY > low && inY < high);
        }

        /// <summary>Gives back the square with the least cost first.</summary>
        private sealed class Heap
        {
            private (float Cost, int Square)[] _all = new (float, int)[1024];

            public int Count { get; private set; }

            public void Add(float cost, int square)
            {
                if (Count == _all.Length) Array.Resize(ref _all, 2 * Count);
                int at = Count++;
                while (at > 0 && _all[(at - 1) / 2].Cost > cost)
                {
                    _all[at] = _all[(at - 1) / 2];
                    at = (at - 1) / 2;
                }
                _all[at] = (cost, square);
            }

            public int Take()
            {
                int first = _all[0].Square, at = 0;
                (float Cost, int Square) last = _all[--Count];
                while (2 * at + 1 < Count)
                {
                    int child = 2 * at + 1;
                    if (child + 1 < Count && _all[child + 1].Cost < _all[child].Cost) child++;
                    if (_all[child].Cost >= last.Cost) break;
                    _all[at] = _all[child];
                    at = child;
                }
                _all[at] = last;
                return first;
            }
        }
    }
}
