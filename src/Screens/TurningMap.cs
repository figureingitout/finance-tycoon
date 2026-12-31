using System;
using System.Collections.Generic;
using Tycoon.Charts;

namespace Tycoon.Screens
{
    /// <summary>A part of a picture on its way to another side: four corners in points from the place the map turns around, and where they lie in the picture.</summary>
    public struct TurnedPiece
    {
        public float X0, Y0, X1, Y1, X2, Y2, X3, Y3;

        /// <summary>From 0 to 1, from the left and from the top.</summary>
        public float U0, V0, U1, V1, U2, V2, U3, V3;

        /// <summary>Its number in <see cref="TurningMap.Pictures"/>.</summary>
        public int Picture;

        /// <summary>From 0, nothing to see, to 1.</summary>
        public float Strength;
    }

    /// <summary>
    /// A neighborhood while it turns from one side to the next, like a model on a table: the ground stays level and everything stands upright.
    /// The pictures of both sides lie over a simple model of each building. In the middle of the way the next side takes over from the last
    /// one. The first and the last moment look like the two scenes.
    /// </summary>
    public sealed class TurningMap
    {
        // How the city is seen from above: 36 degrees down, along the diagonal of the blocks.
        private const float Diagonal = 0.70710678f, Sine = 0.58778525f, Cosine = 0.80901699f;

        /// <summary>When the next side takes over, as parts of the way. Each lot does so quickly at a moment of its own in between, <see cref="Fade"/> long.</summary>
        private const float Starts = 0.3f, Ends = 0.7f, Fade = 0.16f;

        /// <summary>What only one of the two pictures shows comes and goes within this part of the way.</summary>
        private const float Quick = 0.15f;

        /// <summary>
        /// So close to a side its own pictures lie over the models. They bring what no model has, such as lamps and the shadows of trees, and
        /// at the end of the way they look exactly like the drawing of that side.
        /// </summary>
        private const float Settles = 0.03f;

        /// <summary>Walls that are nearly seen from their side are left out, in square meters.</summary>
        private const float Thin = 0.02f;

        /// <summary>Half of the top edge of a tree, which is drawn with eight corners, as a part of its radius.</summary>
        private const float Corner = 0.42f;

        /// <summary>A face with the sums and differences of its corners' places on the ground, their heights, and where they lie in each picture.</summary>
        private struct Face
        {
            public float Sum0, Off0, High0, Sum1, Off1, High1, Sum2, Off2, High2, Sum3, Off3, High3;
            public Spots Last, Next;
            public bool OnLast, OnNext;
        }

        private struct Spots
        {
            public float U0, V0, U1, V1, U2, V2, U3, V3;
        }

        private struct Tree
        {
            public float Sum, Off, High, Radius, LastU, LastV, NextU, NextV;
            public bool OnLast, OnNext;
            public int Top;
        }

        /// <summary>A picture from one side and how large it is in meters, with the place of the lot's corner in it.</summary>
        private struct Print
        {
            public int Picture;
            public float Left, Top, Wide, High;

            public (float U, float V) At(float x, float y, float z) => (((x + y) * Diagonal - Left) / Wide, ((x - y) * Diagonal * Sine - z * Cosine - Top) / High);
        }

        /// <summary>A whole picture that stands upright: the middle of the ground it belongs to, and where it lies from there, in meters.</summary>
        private struct Whole
        {
            public float Sum, Off, Left, Top, Wide, High;
            public int Picture;
        }

        private sealed class Thing
        {
            public Whole LastWhole, NextWhole;
            public SpriteKind Kind;
            public float Sum, Off, Order, Starts;
            public Print Last = new Print { Picture = -1 }, Next = new Print { Picture = -1 };
            public SpritePlace LastPlace, NextPlace;
            public Face[][] Tops = new Face[0][];
            public byte[][] Orders = new byte[2][];
            public Tree[] Trees = new Tree[0];
            public Face Shadow, NextShadow, Edge, NextEdge;
            public int EdgePicture = -1, NextEdgePicture = -1;
        }

        private sealed class Block
        {
            public float Sum, Off, Order;
            public Thing? Street, NextStreet, Front, NextFront;
            public readonly SortedDictionary<int, Thing> Lots = new SortedDictionary<int, Thing>();
            public Thing[] Ordered = new Thing[0];
        }

        /// <summary>Where a price tag is from the point in the middle of the drawing, from both sides. What is to the right from the next side is in front from the first one.</summary>
        private struct Tag
        {
            public float Right, Front, High, NextHigh;
        }

        private readonly MapScene _from, _next;
        private readonly SortedDictionary<int, Tag> _tags = new SortedDictionary<int, Tag>();
        private readonly float _scale;
        private readonly List<Block> _blocks = new List<Block>();
        private TurnedPiece[] _pieces = new TurnedPiece[4096];

        public int From => _from.Turn;
        public int Next => _next.Turn;
        public List<(string Name, Ink? Tint)> Pictures { get; } = new List<(string, Ink?)>();

        /// <summary>What <see cref="Turn"/> made, back to front. Only the first <see cref="Count"/> are new.</summary>
        public TurnedPiece[] Pieces => _pieces;
        public int Count { get; private set; }

        /// <param name="next">The side after the first one: a quarter to the left.</param>
        public TurningMap(MapScene from, MapScene next, SpriteShapes shapes)
        {
            _from = from;
            _next = next;
            _scale = from.Across / Diagonal; // Points for a meter.
            var blocks = new SortedDictionary<int, Block>();
            Read(from, false, shapes, blocks);
            Read(next, true, shapes, blocks);
            foreach (Block block in blocks.Values)
            {
                foreach (Thing lot in block.Lots.Values) Build(lot, shapes);
                block.Ordered = new List<Thing>(block.Lots.Values).ToArray();
                _blocks.Add(block);
            }
            foreach (MapPin pin in from.Pins)
            {
                int at = pin.Lot < 0 ? -1 : next.Pins.FindIndex(other => other.Lot == pin.Lot);
                if (at < 0) continue;
                (float x, float y) = from.OnMap(from.Wide / 2, from.Deep / 2);
                (float nextX, float nextY) = next.OnMap(next.Wide / 2, next.Deep / 2);
                float right = pin.X - x, front = next.Pins[at].X - nextX;
                _tags[pin.Lot] = new Tag { Right = right, Front = front, High = front * Sine - (pin.Y - y), NextHigh = -right * Sine - (next.Pins[at].Y - nextY) };
            }
        }

        // ---- Putting it together ----------------------------------------------------------------------------

        private void Read(MapScene scene, bool isNext, SpriteShapes shapes, SortedDictionary<int, Block> blocks)
        {
            foreach (MapSprite sprite in scene.Sprites)
            {
                SpritePlace place = sprite.Place;
                if (!blocks.TryGetValue(place.Block, out Block? block)) blocks[place.Block] = block = new Block();
                (float footX, float footY) = scene.OnMap(place.X, place.Y);
                var print = new Print { Picture = Pictures.Count, Left = (sprite.X - footX) / _scale, Top = (sprite.Y - footY) / _scale, Wide = sprite.Width / _scale, High = sprite.Height / _scale };
                Pictures.Add((sprite.Name, sprite.Tint));
                if (place.Kind == SpriteKind.Street || place.Kind == SpriteKind.Front)
                {
                    // Roads lie on the right and in front of the blocks from every side, so each side has its own.
                    var thing = new Thing { Kind = place.Kind, LastPlace = place, NextPlace = place };
                    (thing.Last, thing.Next) = isNext ? (thing.Last, print) : (print, thing.Next);
                    if (shapes.Of(sprite.Name) is SpriteShapes.Model model) Take(thing, model, 0, 0, (x, y) => InFirst(x, y, place, isNext), (x, y) => (x, y), (x, y) => (x, y));
                    if (place.Kind == SpriteKind.Street) (block.Street, block.NextStreet) = isNext ? (block.Street, thing) : (thing, block.NextStreet);
                    else (block.Front, block.NextFront) = isNext ? (block.Front, thing) : (thing, block.NextFront);
                    if (!isNext) (block.Sum, block.Off) = Middle(place, false);
                    (thing.LastWhole, thing.NextWhole) = (All(print, place, isNext), All(print, place, isNext));
                    continue;
                }
                if (!block.Lots.TryGetValue(place.Lot, out Thing? lot)) block.Lots[place.Lot] = lot = new Thing { Kind = SpriteKind.Lot, Starts = Starts + (place.Block * 7 + place.Lot * 5) % 13 / 12f * (Ends - Starts - Fade) };
                if (place.Kind == SpriteKind.Edge)
                {
                    Face edge = Level(print, print.Left, print.Left + print.Wide, place, isNext);
                    if (isNext) (lot.NextEdge, lot.NextEdgePicture) = (edge, print.Picture);
                    else (lot.Edge, lot.EdgePicture) = (edge, print.Picture);
                    continue;
                }
                if (isNext) (lot.Next, lot.NextPlace, lot.NextWhole) = (print, place, All(print, place, isNext));
                else
                {
                    (lot.Last, lot.LastPlace, lot.LastWhole) = (print, place, All(print, place, isNext));
                    (lot.Sum, lot.Off) = Middle(place, false);
                }
            }
        }

        private (float Sum, float Off) Middle(SpritePlace place, bool isNext)
        {
            (float x, float y) = InFirst(place.Wide / 2, place.Deep / 2, place, isNext);
            return (x + y, x - y);
        }

        private Whole All(Print print, SpritePlace place, bool isNext)
        {
            (float sum, float off) = Middle(place, isNext);
            return new Whole
            {
                Sum = sum, Off = off, Left = print.Left - (place.Wide + place.Deep) / 2 * Diagonal, Top = print.Top - (place.Wide - place.Deep) / 2 * Diagonal * Sine,
                Wide = print.Wide, High = print.High, Picture = print.Picture,
            };
        }

        /// <summary>A place beside a lot's corner, as it lies from the first side around the middle of the land.</summary>
        private (float X, float Y) InFirst(float x, float y, SpritePlace place, bool isNext)
        {
            MapScene scene = isNext ? _next : _from;
            (x, y) = (x + place.X - scene.Wide / 2, y + place.Y - scene.Deep / 2);
            return isNext ? (y, -x) : (x, y); // The next side lies a quarter further to the left.
        }

        /// <summary>A part of a picture that lies on the ground, with all of its height.</summary>
        private Face Level(Print print, float left, float right, SpritePlace place, bool isNext)
        {
            var face = new Face();
            void Put(float across, float down, out float sum, out float off)
            {
                // On level ground the picture shows (x + y) and (x - y).
                float both = across / Diagonal, apart = down / (Diagonal * Sine);
                (float x, float y) = InFirst((both + apart) / 2, (both - apart) / 2, place, isNext);
                (sum, off) = (x + y, x - y);
            }
            Put(left, print.Top, out face.Sum0, out face.Off0);
            Put(right, print.Top, out face.Sum1, out face.Off1);
            Put(right, print.Top + print.High, out face.Sum2, out face.Off2);
            Put(left, print.Top + print.High, out face.Sum3, out face.Off3);
            float to = (right - print.Left) / print.Wide;
            var spots = new Spots { U1 = to, U2 = to, V2 = 1, V3 = 1, U0 = (left - print.Left) / print.Wide, U3 = (left - print.Left) / print.Wide };
            (face.Last, face.Next) = (spots, spots);
            return face;
        }

        private void Build(Thing lot, SpriteShapes shapes)
        {
            if (lot.Last.Picture < 0 || lot.Next.Picture < 0 || !(shapes.Of(Pictures[lot.Last.Picture].Name) is SpriteShapes.Model model)) return;
            (float wide, float deep) = From % 2 == 0 ? (lot.LastPlace.Wide, lot.LastPlace.Deep) : (lot.LastPlace.Deep, lot.LastPlace.Wide);
            Take(lot, model, From, Next, (x, y) =>
            {
                (x, y) = Turned(x, y, wide, deep, From);
                return InFirst(x, y, lot.LastPlace, false);
            }, (x, y) => Turned(x, y, wide, deep, From), (x, y) => Turned(x, y, wide, deep, Next));
            lot.Shadow = Level(lot.Last, lot.Last.Left, WallOf(lot, false), lot.LastPlace, false);
            lot.NextShadow = Level(lot.Next, lot.Next.Left, WallOf(lot, true), lot.NextPlace, true);
        }

        /// <summary>Shadows fall to the left. This is where the left wall of the high part of a building is, in meters to the right of the lot's nearest left corner.</summary>
        private static float WallOf(Thing lot, bool isNext)
        {
            float highest = 0, wall = float.PositiveInfinity;
            foreach (Face[] top in lot.Tops) highest = Math.Max(highest, top[top.Length - 1].High0);
            foreach (Face[] top in lot.Tops)
            {
                Face roof = top[top.Length - 1];
                if (roof.High0 < highest * 0.4f) continue;
                Spots at = isNext ? roof.Next : roof.Last;
                wall = Math.Min(wall, Math.Min(Math.Min(at.U0, at.U1), Math.Min(at.U2, at.U3)));
            }
            Print print = isNext ? lot.Next : lot.Last;
            return wall > 1 ? 0 : Math.Max(0, print.Left + wall * print.Wide);
        }

        /// <summary>Where a place on a lot lies beside its nearest left corner after some quarters to the left.</summary>
        private static (float X, float Y) Turned(float x, float y, float wide, float deep, int turn)
        {
            for (int i = 0; i < turn; i++)
            {
                (x, y) = (deep - y, x);
                (wide, deep) = (deep, wide);
            }
            return (x, y);
        }

        private static void Take(Thing thing, SpriteShapes.Model model, int from, int next, Func<float, float, (float X, float Y)> place, Func<float, float, (float X, float Y)> last, Func<float, float, (float X, float Y)> then)
        {
            (thing.Orders[0], thing.Orders[1]) = (model.Orders[from], model.Orders[next]);
            thing.Tops = new Face[model.Tops.Length][];
            for (int i = 0; i < thing.Tops.Length; i++)
            {
                SpriteShapes.Face[] faces = model.Tops[i];
                thing.Tops[i] = new Face[faces.Length];
                for (int j = 0; j < faces.Length; j++)
                {
                    SpriteShapes.Face old = faces[j];
                    var face = new Face { High0 = old.Z0, High1 = old.Z1, High2 = old.Z2, High3 = old.Z3, OnLast = (old.Seen >> from & 1) == 1, OnNext = (old.Seen >> next & 1) == 1 };
                    Put(old.X0, old.Y0, old.Z0, out face.Sum0, out face.Off0, out face.Last.U0, out face.Last.V0, out face.Next.U0, out face.Next.V0);
                    Put(old.X1, old.Y1, old.Z1, out face.Sum1, out face.Off1, out face.Last.U1, out face.Last.V1, out face.Next.U1, out face.Next.V1);
                    Put(old.X2, old.Y2, old.Z2, out face.Sum2, out face.Off2, out face.Last.U2, out face.Last.V2, out face.Next.U2, out face.Next.V2);
                    Put(old.X3, old.Y3, old.Z3, out face.Sum3, out face.Off3, out face.Last.U3, out face.Last.V3, out face.Next.U3, out face.Next.V3);
                    thing.Tops[i][j] = face;
                }
            }
            thing.Trees = new Tree[model.Trees.Length];
            for (int i = 0; i < thing.Trees.Length; i++)
            {
                SpriteShapes.Tree old = model.Trees[i];
                var tree = new Tree { High = old.Z, Radius = old.Radius, Top = old.Top, OnLast = (old.Seen >> from & 1) == 1, OnNext = (old.Seen >> next & 1) == 1 };
                Put(old.X, old.Y, old.Z, out tree.Sum, out tree.Off, out tree.LastU, out tree.LastV, out tree.NextU, out tree.NextV);
                thing.Trees[i] = tree;
            }

            void Put(float x, float y, float z, out float sum, out float off, out float lastU, out float lastV, out float nextU, out float nextV)
            {
                (float atX, float atY) = place(x, y);
                (sum, off) = (atX + atY, atX - atY);
                (lastU, lastV, nextU, nextV) = (0, 0, 0, 0);
                if (thing.Last.Picture >= 0)
                {
                    (atX, atY) = last(x, y);
                    (lastU, lastV) = thing.Last.At(atX, atY, z);
                }
                if (thing.Next.Picture < 0) return;
                (atX, atY) = then(x, y);
                (nextU, nextV) = thing.Next.At(atX, atY, z);
            }
        }

        // ---- One moment -------------------------------------------------------------------------------------

        /// <summary>From where the ground is seen at one moment, and what the screen shows of it.</summary>
        private struct Look
        {
            public float Cos, Sin, Sum, Off, Scale, Wide, High;

            /// <summary>How strong the last and the next picture are on what both of them show, and on what only the other one shows.</summary>
            public float Takes, Comes, Goes, Part;
            public bool IsPastMiddle;

            /// <summary>More is nearer to the viewer.</summary>
            public float Near(float sum, float off) => off * Cos - sum * Sin;

            public void Put(float sum, float off, float high, out float x, out float y)
            {
                sum -= Sum;
                off -= Off;
                x = (sum * Cos + off * Sin) * Diagonal * Scale;
                y = ((off * Cos - sum * Sin) * Diagonal * Sine - high * Cosine) * Scale;
            }
        }

        /// <summary>Works out one moment of the way.</summary>
        /// <param name="part">How far it is: 0 for the first side, 1 for the next one.</param>
        /// <param name="aroundX">The place on the ground that stays where it is, as it lies when nothing is turned.</param>
        /// <param name="wide">What the screen shows to each side of that place, and <paramref name="high"/> up and down, in points. The rest is left out.</param>
        public void Turn(float part, float aroundX, float aroundY, float wide, float high)
        {
            double angle = part * Math.PI / 2;
            (float x, float y) = _from.Lie(aroundX, aroundY);
            (x, y) = (x - _from.Wide / 2, y - _from.Deep / 2);
            var view = new Look
            {
                Cos = (float)Math.Cos(angle), Sin = (float)Math.Sin(angle), Sum = x + y, Off = x - y, Scale = _scale, Wide = wide, High = high, IsPastMiddle = part > 0.5f, Part = part,
                Takes = Soft((part - Starts) / (Ends - Starts)), Comes = Soft(part / Quick), Goes = Soft((part - 1 + Quick) / Quick),
            };
            Count = 0;
            foreach (Block block in _blocks) block.Order = view.Near(block.Sum, block.Off);
            _blocks.Sort((a, b) => a.Order.CompareTo(b.Order));

            float all = view.Takes;

            // The new roads come up over the old ones, which then go.
            foreach (Block block in _blocks) DrawStreet(block.Street, false, view, 1 - view.Goes);
            foreach (Block block in _blocks) DrawStreet(block.NextStreet, true, view, view.Takes);
            float settled = 1 - Soft(part / Settles), next = 1 - Soft((1 - part) / Settles);
            foreach (Block block in _blocks)
            {
                if (block.Street != null) Put(block.Street.LastWhole, view, settled);
                if (block.NextStreet != null) Put(block.NextStreet.NextWhole, view, next);
            }
            foreach (Block block in _blocks)
            {
                DrawFront(block, view, false);
                foreach (Thing lot in block.Ordered) lot.Order = view.Near(lot.Sum, lot.Off);
                Array.Sort(block.Ordered, (a, b) => a.Order.CompareTo(b.Order));
                foreach (Thing lot in block.Ordered)
                {
                    view.Takes = Soft((part - lot.Starts) / Fade);
                    Put(lot.Shadow, lot.Shadow.Last, lot.Last.Picture, view, (1 - Soft(part / Starts)) * (1 - settled));
                    Put(lot.NextShadow, lot.NextShadow.Next, lot.Next.Picture, view, Soft((part - Ends) / (1 - Ends)) * (1 - next));
                    if (lot.EdgePicture >= 0) Put(lot.Edge, lot.Edge.Last, lot.EdgePicture, view, 1 - view.Takes);
                    if (lot.NextEdgePicture >= 0) Put(lot.NextEdge, lot.NextEdge.Next, lot.NextEdgePicture, view, view.Takes);
                    if (lot.Tops.Length == 0) continue;
                    Draw(lot, view);
                    Put(lot.LastWhole, view, settled);
                    Put(lot.NextWhole, view, next);
                    if (lot.EdgePicture >= 0) Put(lot.Edge, lot.Edge.Last, lot.EdgePicture, view, settled);
                    if (lot.NextEdgePicture >= 0) Put(lot.NextEdge, lot.NextEdge.Next, lot.NextEdgePicture, view, next);
                }
                view.Takes = all;
                DrawFront(block, view, true);
                if (block.Front != null) Put(block.Front.LastWhole, view, settled);
                if (block.NextFront != null) Put(block.NextFront.NextWhole, view, next);
            }
        }

        /// <summary>Where the price tag of a lot stands, in points from the place the map turns around.</summary>
        public bool Finds(int lot, float part, float aroundX, float aroundY, out float x, out float y)
        {
            bool known = _tags.TryGetValue(lot, out Tag tag);
            double angle = part * Math.PI / 2;
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            (float atX, float atY) = _from.Lie(aroundX, aroundY);
            (atX, atY) = (atX - _from.Wide / 2, atY - _from.Deep / 2);
            float right = tag.Right - (atX + atY) * _from.Across, front = tag.Front - (atX - atY) * _from.Across;
            x = right * cos + front * sin;
            y = (front * cos - right * sin) * Sine - tag.High - (tag.NextHigh - tag.High) * Soft(part);
            return known;
        }

        private static float Soft(float part)
        {
            float at = Math.Max(0, Math.Min(1, part));
            return at * at * (3 - 2 * at);
        }

        private void DrawFront(Block block, Look view, bool inFront)
        {
            if (block.Front != null)
            {
                foreach (Tree tree in block.Front.Trees) if (view.Near(tree.Sum, tree.Off) > block.Order == inFront) Put(tree, tree.LastU, tree.LastV, block.Front.Last, view, 1 - view.Takes);
            }
            if (block.NextFront == null) return;
            foreach (Tree tree in block.NextFront.Trees) if (view.Near(tree.Sum, tree.Off) > block.Order == inFront) Put(tree, tree.NextU, tree.NextV, block.NextFront.Next, view, view.Takes);
        }

        private void Draw(Thing thing, Look view)
        {
            // While one picture gives way to the other, all of the new one lies over all of the old one. That keeps pictures apart, which draws faster.
            bool fades = view.Takes > 0 && view.Takes < 1;
            Draw(thing, view, true, !fades);
            if (fades) Draw(thing, view, false, true);
        }

        private void Draw(Thing thing, Look view, bool last, bool next)
        {
            foreach (byte top in thing.Orders[view.IsPastMiddle ? 1 : 0])
            {
                foreach (Face face in thing.Tops[top])
                {
                    float over = Over(face.OnLast, face.OnNext, view);
                    if (last && over < 1 && !Put(face, face.Last, thing.Last.Picture, view, 1)) continue;
                    if (next) Put(face, face.Next, thing.Next.Picture, view, over);
                }
                for (int i = 0; i < thing.Trees.Length; i++)
                {
                    Tree tree = thing.Trees[i];
                    if (tree.Top != top) continue;
                    float over = Over(tree.OnLast, tree.OnNext, view);
                    if (last && over < 1) Put(tree, tree.LastU, tree.LastV, thing.Last, view, 1);
                    if (next) Put(tree, tree.NextU, tree.NextV, thing.Next, view, over);
                }
            }
        }

        /// <summary>Roads, which each side has for itself.</summary>
        private void DrawStreet(Thing? street, bool isNext, Look view, float strength)
        {
            if (street == null || street.Tops.Length == 0) return;
            foreach (byte top in street.Orders[0])
            {
                foreach (Face face in street.Tops[top]) Put(face, isNext ? face.Next : face.Last, isNext ? street.Next.Picture : street.Last.Picture, view, strength);
            }
        }

        /// <summary>How strong the next picture lies over the last one.</summary>
        private static float Over(bool onLast, bool onNext, Look view) => onLast == onNext ? view.Takes : onLast ? view.Goes : view.Comes;

        /// <summary>False if it cannot be seen now.</summary>
        private bool Put(in Face face, in Spots at, int picture, Look view, float strength)
        {
            if (strength <= 0.004f) return true;
            var piece = new TurnedPiece { U0 = at.U0, V0 = at.V0, U1 = at.U1, V1 = at.V1, U2 = at.U2, V2 = at.V2, U3 = at.U3, V3 = at.V3, Picture = picture, Strength = strength };
            view.Put(face.Sum0, face.Off0, face.High0, out piece.X0, out piece.Y0);
            view.Put(face.Sum1, face.Off1, face.High1, out piece.X1, out piece.Y1);
            view.Put(face.Sum2, face.Off2, face.High2, out piece.X2, out piece.Y2);
            view.Put(face.Sum3, face.Off3, face.High3, out piece.X3, out piece.Y3);
            if ((piece.X2 - piece.X0) * (piece.Y3 - piece.Y1) - (piece.X3 - piece.X1) * (piece.Y2 - piece.Y0) < 2 * Thin * _scale * _scale) return false;
            return Add(piece, view);
        }

        private void Put(in Whole whole, Look view, float strength)
        {
            if (strength <= 0.004f) return;
            view.Put(whole.Sum, whole.Off, 0, out float x, out float y);
            float left = x + whole.Left * _scale, top = y + whole.Top * _scale, right = left + whole.Wide * _scale, bottom = top + whole.High * _scale;
            Add(new TurnedPiece { X0 = left, Y0 = top, X1 = right, Y1 = top, X2 = right, Y2 = bottom, X3 = left, Y3 = bottom, U1 = 1, U2 = 1, V2 = 1, V3 = 1, Picture = whole.Picture, Strength = strength }, view);
        }

        private void Put(in Tree tree, float u, float v, Print print, Look view, float strength)
        {
            if (strength <= 0.004f) return;
            view.Put(tree.Sum, tree.Off, tree.High, out float x, out float y);
            float half = tree.Radius * Corner, all = tree.Radius;
            Slice(-all, half, -half, all);
            Slice(-half, all, half, all);
            Slice(half, all, all, half);

            // From one height to another, with half of its width at each of them.
            void Slice(float top, float a, float bottom, float b) => Add(new TurnedPiece
            {
                X0 = x - a * _scale, Y0 = y + top * _scale, X1 = x + a * _scale, Y1 = y + top * _scale, X2 = x + b * _scale, Y2 = y + bottom * _scale, X3 = x - b * _scale, Y3 = y + bottom * _scale,
                U0 = u - a / print.Wide, V0 = v + top / print.High, U1 = u + a / print.Wide, V1 = v + top / print.High, U2 = u + b / print.Wide, V2 = v + bottom / print.High, U3 = u - b / print.Wide, V3 = v + bottom / print.High,
                Picture = print.Picture, Strength = strength,
            }, view);
        }

        private bool Add(in TurnedPiece piece, Look view)
        {
            if (Math.Max(Math.Max(piece.X0, piece.X1), Math.Max(piece.X2, piece.X3)) < -view.Wide || Math.Min(Math.Min(piece.X0, piece.X1), Math.Min(piece.X2, piece.X3)) > view.Wide) return false;
            if (Math.Max(Math.Max(piece.Y0, piece.Y1), Math.Max(piece.Y2, piece.Y3)) < -view.High || Math.Min(Math.Min(piece.Y0, piece.Y1), Math.Min(piece.Y2, piece.Y3)) > view.High) return false;
            if (Count == _pieces.Length) Array.Resize(ref _pieces, Count * 2);
            _pieces[Count++] = piece;
            return true;
        }
    }
}
