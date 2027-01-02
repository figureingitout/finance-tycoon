using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Tycoon.Screens
{
    /// <summary>A corner of a face, exactly as the graphics chip reads it. East is x, north is z and up is y.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WalkCorner
    {
        /// <summary>In centimeters.</summary>
        public short X, Y, Z, Nothing;

        /// <summary>Which way the face looks, 127 for all of it. Then a chance for the face from 0 to 31, so that no two windows show the same room, and 32 for walls, 64 for a roof and 96 for a door that can be painted.</summary>
        public sbyte NormalX, NormalY, NormalZ, Part;

        /// <summary>The number of its look, which of the four corners it is, and how wide and high the face is in tenths of a meter.</summary>
        public byte Look, Corner, Wide, High;
    }

    /// <summary>A tree of a model, in meters from its nearest left corner.</summary>
    public readonly struct WalkTree
    {
        public readonly float X, Y, Z, Wide, High, Angle;

        public WalkTree(float x, float y, float z, float wide, float high, float angle)
        {
            X = x;
            Y = y;
            Z = z;
            Wide = wide;
            High = high;
            Angle = angle;
        }
    }

    /// <summary>A car that stands somewhere.</summary>
    public readonly struct WalkCar
    {
        public readonly float X, Y;

        /// <summary>True if it stands along the streets that lead north.</summary>
        public readonly bool GoesNorth;
        public readonly byte Color;

        public WalkCar(float x, float y, bool goesNorth, byte color)
        {
            X = x;
            Y = y;
            GoesNorth = goesNorth;
            Color = color;
        }
    }

    /// <summary>A building, a park or a piece of street to walk past, made by the same scripts that draw the pictures of the map.</summary>
    public sealed class WalkModel
    {
        /// <summary>In meters, the size of the squares that are either free or not.</summary>
        internal const float Cell = 0.25f;

        /// <summary>Faces with less than this many square meters are left out from far away.</summary>
        private const float Small = 0.3f;

        /// <summary>What stands between the knees and the head of somebody blocks the way, in centimeters.</summary>
        private const int Knee = 60, Head = 170;

        public readonly string Name;
        public readonly float Wide, Deep, High;
        public readonly WalkTree[] Trees;
        public readonly WalkCar[] Cars;

        /// <summary>Four for each face, the largest faces first.</summary>
        public readonly WalkCorner[] Corners;

        /// <summary>The colors that walls, roof and front door were made with, for a home in one of the styles. Linear, and 1 in the fourth place. Others keep the color of each face.</summary>
        public Vector4[]? Paints { get; internal set; }

        /// <summary>So many of its faces are enough from far away.</summary>
        public readonly int FarFaces;

        private readonly bool[] _solid;
        private readonly int _across, _rows;

        public int Faces => Corners.Length / 4;

        internal WalkModel(string name, float wide, float deep, float high, WalkTree[] trees, WalkCar[] cars, byte[] body, int faces)
        {
            Name = name;
            Wide = wide;
            Deep = deep;
            High = high;
            Trees = trees;
            Cars = cars;
            _across = (int)Math.Ceiling(wide / Cell);
            _rows = (int)Math.Ceiling(deep / Cell);
            _solid = new bool[_across * _rows];
            int Read(int face, int corner, int axis)
            {
                int at = face * 24 + corner * 6 + axis * 2;
                return unchecked((short)(body[at] | body[at + 1] << 8));
            }

            var sizes = new float[faces];
            var order = new int[faces];
            var normals = new (sbyte X, sbyte Y, sbyte Z)[faces];
            for (int i = 0; i < faces; i++)
            {
                float ax = Read(i, 2, 0) - Read(i, 0, 0), ay = Read(i, 2, 1) - Read(i, 0, 1), az = Read(i, 2, 2) - Read(i, 0, 2);
                float bx = Read(i, 3, 0) - Read(i, 1, 0), by = Read(i, 3, 1) - Read(i, 1, 1), bz = Read(i, 3, 2) - Read(i, 1, 2);
                float x = ay * bz - az * by, y = az * bx - ax * bz, z = ax * by - ay * bx, length = MathF.Sqrt(x * x + y * y + z * z);
                sizes[i] = -length / 20_000;
                order[i] = i;
                if (length > 0) normals[i] = (Part(x / length), Part(z / length), Part(y / length));
            }
            Array.Sort(sizes, order);
            FarFaces = faces;
            Corners = new WalkCorner[4 * faces];
            for (int i = 0; i < faces; i++)
            {
                int face = order[i];
                if (FarFaces == faces && sizes[i] > -Small) FarFaces = i;
                byte wideOf = Tenths(face, 1), highOf = Tenths(face, 3);
                for (int corner = 0; corner < 4; corner++)
                {
                    Corners[4 * i + corner] = new WalkCorner
                    {
                        X = checked((short)Read(face, corner, 0)), Y = checked((short)Read(face, corner, 2)), Z = checked((short)Read(face, corner, 1)),
                        NormalX = normals[face].X, NormalY = normals[face].Y, NormalZ = normals[face].Z, Part = (sbyte)(face * 13 % 32 + 32 * body[25 * faces + face]),
                        Look = body[24 * faces + face], Corner = (byte)corner, Wide = wideOf, High = highOf,
                    };
                }
                Block(face);
            }

            if (FarFaces == 0) FarFaces = faces; // A palm has nothing but small ones.

            byte Tenths(int face, int to)
            {
                float x = Read(face, to, 0) - Read(face, 0, 0), y = Read(face, to, 1) - Read(face, 0, 1), z = Read(face, to, 2) - Read(face, 0, 2);
                return (byte)Math.Min(255, (int)(MathF.Sqrt(x * x + y * y + z * z) / 10));
            }

            // Marks the ground under everything one would bump into.
            void Block(int face)
            {
                int west = int.MaxValue, east = int.MinValue, south = int.MaxValue, north = int.MinValue, low = int.MaxValue, top = int.MinValue;
                for (int corner = 0; corner < 4; corner++)
                {
                    (west, east) = (Math.Min(west, Read(face, corner, 0)), Math.Max(east, Read(face, corner, 0)));
                    (south, north) = (Math.Min(south, Read(face, corner, 1)), Math.Max(north, Read(face, corner, 1)));
                    (low, top) = (Math.Min(low, Read(face, corner, 2)), Math.Max(top, Read(face, corner, 2)));
                }
                if (low > Head || top < Knee) return;
                int At(int centimeters, int most) => Math.Max(0, Math.Min(most - 1, (int)MathF.Floor(centimeters / (100 * Cell))));
                for (int row = At(south, _rows); row <= At(north, _rows); row++)
                {
                    for (int column = At(west, _across); column <= At(east, _across); column++) _solid[row * _across + column] = true;
                }
            }
        }

        private static sbyte Part(float value) => (sbyte)Math.Max(-127, Math.Min(127, (int)MathF.Round(value * 127)));

        /// <summary>True if one would bump into something here, in meters from its nearest left corner.</summary>
        internal bool IsSolid(float x, float y)
        {
            if (x < 0 || y < 0 || x >= Wide || y >= Deep) return false;
            int column = (int)(x / Cell), row = (int)(y / Cell);
            return column < _across && row < _rows && _solid[row * _across + column];
        }
    }

    /// <summary>All models of the city, from the file that walk/models/pack.py writes. Each is unpacked when a neighborhood needs it.</summary>
    public sealed class WalkModels
    {
        /// <summary>Numbers for each look: see walk/models/pack.py.</summary>
        public const int PartsOfALook = 12;

        private sealed class Place
        {
            public int At, Length, Faces;
            public float Wide, Deep, High;
            public WalkTree[] Trees = Array.Empty<WalkTree>();
            public WalkCar[] Cars = Array.Empty<WalkCar>();
            public Vector4[]? Paints;
        }

        private readonly byte[] _file;
        private readonly SortedDictionary<string, Place> _places = new SortedDictionary<string, Place>(StringComparer.Ordinal);
        private readonly Dictionary<string, WalkModel> _made = new Dictionary<string, WalkModel>();

        /// <summary><see cref="PartsOfALook"/> numbers for each look.</summary>
        public readonly float[] Looks;

        public IEnumerable<string> Names => _places.Keys;

        public WalkModels(byte[] file)
        {
            _file = file;
            using var reader = new BinaryReader(new MemoryStream(file, false), Encoding.ASCII);
            Looks = new float[reader.ReadByte() * PartsOfALook];
            for (int i = 0; i < Looks.Length; i++) Looks[i] = reader.ReadSingle();
            int count = reader.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                string name = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
                var place = new Place { At = reader.ReadInt32(), Length = reader.ReadInt32(), Faces = reader.ReadInt32(), Wide = reader.ReadSingle(), Deep = reader.ReadSingle(), High = reader.ReadSingle() };
                place.Trees = new WalkTree[reader.ReadByte()];
                for (int k = 0; k < place.Trees.Length; k++) place.Trees[k] = new WalkTree(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                place.Cars = new WalkCar[reader.ReadByte()];
                for (int k = 0; k < place.Cars.Length; k++) place.Cars[k] = new WalkCar(reader.ReadSingle(), reader.ReadSingle(), reader.ReadByte() == 1, reader.ReadByte());
                if (reader.ReadByte() == 1)
                {
                    place.Paints = new Vector4[3];
                    for (int k = 0; k < 3; k++) place.Paints[k] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), 1);
                }
                _places[name] = place;
            }
        }

        public bool Has(string name) => _places.ContainsKey(name);

        /// <summary>The model behind a picture of the map.</summary>
        public WalkModel Get(string name)
        {
            lock (_made)
            {
                if (_made.TryGetValue(name, out WalkModel? known)) return known;
                if (!_places.TryGetValue(name, out Place? place)) throw new KeyNotFoundException("There is no model of " + name + ".");
                var body = new byte[26 * place.Faces];
                using (var unpacked = new GZipStream(new MemoryStream(_file, place.At, place.Length, false), CompressionMode.Decompress))
                {
                    int at = 0;
                    while (at < body.Length)
                    {
                        int read = unpacked.Read(body, at, body.Length - at);
                        if (read == 0) throw new InvalidDataException("The model of " + name + " is not complete.");
                        at += read;
                    }
                }
                return _made[name] = new WalkModel(name, place.Wide, place.Deep, place.High, place.Trees, place.Cars, body, place.Faces) { Paints = place.Paints };
            }
        }

        /// <summary>Forgets every model that is not needed any more.</summary>
        public void Keep(ICollection<string> needed)
        {
            lock (_made)
            {
                foreach (string name in new List<string>(_made.Keys)) if (!needed.Contains(name)) _made.Remove(name);
            }
        }
    }
}
