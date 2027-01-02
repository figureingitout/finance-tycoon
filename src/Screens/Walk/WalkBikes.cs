using System.IO;
using System.Numerics;
using System.Text;

namespace Tycoon.Screens
{
    /// <summary>How big a motorcycle or a car is, and where its rider sits. In meters from its middle on the ground.</summary>
    public readonly struct WalkBike
    {
        /// <summary>Half its length, half its width and its height. Side is where the rider sits, to the right of the middle: with a sidecar that is not the middle.</summary>
        public readonly float LongHalf, WideHalf, High, Side;

        /// <summary>The top of the seat, a grip of the handlebar and a peg for a foot: how far ahead, how far to each side of the rider, and how high.</summary>
        public readonly float SeatAhead, SeatHigh, GripAhead, GripAside, GripHigh, PegAhead, PegAside, PegHigh;

        private WalkBike(float longHalf, float wideHalf, float high, float side, float seatAhead, float seatHigh, float gripAhead, float gripAside, float gripHigh, float pegAhead, float pegAside, float pegHigh)
        {
            (LongHalf, WideHalf, High, Side, SeatAhead, SeatHigh) = (longHalf, wideHalf, high, side, seatAhead, seatHigh);
            (GripAhead, GripAside, GripHigh, PegAhead, PegAside, PegHigh) = (gripAhead, gripAside, gripHigh, pegAhead, pegAside, pegHigh);
        }

        public static WalkBike Of(WalkRideKind kind) => All[kind < WalkRideKind.Motorcycle ? WalkBikes.Count - (int)WalkRideKind.Motorcycle + 1 + (int)kind : kind - WalkRideKind.Motorcycle];

        /// <summary>In the order of the kinds, but the first four cars come last. walk/models/rides.py prints all but the first.</summary>
        private static readonly WalkBike[] All =
        {
            new WalkBike(1.05f, 0.4f, 1.1f, 0, -0.34f, 0.79f, 0.298f, 0.337f, 1.027f, 0.015f, 0.205f, 0.188f),
            new WalkBike(1.039f, 0.351f, 1.250f, 0.001f, -0.310f, 0.820f, 0.309f, 0.300f, 1.020f, 0.170f, 0.110f, 0.345f), // scooter
            new WalkBike(1.263f, 0.482f, 1.287f, 0.000f, -0.503f, 0.720f, 0.157f, 0.380f, 1.080f, 0.117f, 0.270f, 0.230f), // cruisebike
            new WalkBike(1.022f, 0.360f, 1.111f, 0.000f, -0.443f, 0.870f, 0.267f, 0.270f, 0.905f, -0.383f, 0.200f, 0.410f), // sportbike
            new WalkBike(1.097f, 0.881f, 1.001f, -0.464f, -0.340f, 0.810f, 0.230f, 0.390f, 0.960f, 0.040f, 0.170f, 0.200f), // sidecar
            new WalkBike(1.330f, 0.287f, 1.085f, 0.000f, -0.490f, 0.850f, 0.390f, 0.200f, 0.860f, -0.360f, 0.160f, 0.300f), // recordbike
            new WalkBike(1.190f, 0.339f, 0.966f, 0.000f, -0.480f, 0.840f, 0.300f, 0.310f, 0.930f, -0.470f, 0.210f, 0.310f), // oneoff
            new WalkBike(1.340f, 0.499f, 1.318f, 0.003f, -0.487f, 0.730f, 0.153f, 0.410f, 1.100f, 0.143f, 0.270f, 0.230f), // goldbike
            new WalkBike(1.333f, 1.069f, 1.014f, 0.000f, -0.407f, 0.710f, 0.203f, 0.300f, 0.880f, -0.327f, 0.260f, 0.260f), // flybike
            new WalkBike(1.892f, 0.621f, 1.360f, 0.000f, -0.129f, 0.790f, 0.602f, 0.270f, 0.800f, -0.288f, 0.250f, 0.350f), // rocketbike
            new WalkBike(1.280f, 0.417f, 1.550f, -0.046f, -0.372f, 0.850f, 0.368f, 0.330f, 1.055f, 0.058f, 0.270f, 0.380f), // moonbike
            new WalkBike(1.490f, 0.333f, 1.009f, 0.000f, -0.520f, 0.860f, 0.370f, 0.300f, 0.935f, -0.430f, 0.200f, 0.320f), // starbike
            new WalkBike(2.490f, 1.130f, 2.102f, -0.400f, 0.010f, 0.950f, 0.460f, 0.160f, 1.200f, 0.860f, 0.110f, 0.600f), // offroader
            new WalkBike(2.175f, 1.087f, 1.240f, -0.360f, -0.520f, 0.580f, 0.100f, 0.160f, 0.960f, 0.360f, 0.110f, 0.320f), // convertible
            new WalkBike(2.465f, 1.097f, 1.280f, -0.340f, -0.275f, 0.360f, 0.225f, 0.160f, 0.700f, 0.775f, 0.110f, 0.200f), // hypercar
            new WalkBike(1.966f, 0.940f, 1.126f, 0.000f, -0.614f, 0.600f, -0.174f, 0.160f, 1.020f, 0.136f, 0.110f, 0.360f), // racer
            new WalkBike(2.609f, 0.955f, 1.500f, -0.320f, -0.709f, 0.620f, -0.259f, 0.160f, 1.000f, 0.141f, 0.110f, 0.400f), // coachbuilt
            new WalkBike(2.258f, 1.065f, 1.150f, -0.340f, -0.120f, 0.420f, 0.280f, 0.160f, 0.750f, 0.880f, 0.110f, 0.200f), // supercar
            new WalkBike(2.103f, 0.927f, 1.260f, -0.340f, -0.134f, 0.460f, 0.266f, 0.160f, 0.800f, 0.766f, 0.110f, 0.250f), // sports
            new WalkBike(2.623f, 0.959f, 1.530f, -0.360f, 0.115f, 0.680f, 0.515f, 0.160f, 1.000f, 0.965f, 0.110f, 0.350f), // sedan
            new WalkBike(2.098f, 0.894f, 1.210f, -0.330f, -0.430f, 0.500f, 0.020f, 0.160f, 0.850f, 0.520f, 0.110f, 0.300f), // classic
        };
    }

    /// <summary>The shapes of the player's motorcycles and of some cars, packed by walk/models/rides.py.</summary>
    public sealed class WalkBikes
    {
        /// <summary>How many there are, after the plain one that WalkShapes.cs makes.</summary>
        public const int Count = (int)WalkRideKind.Coachbuilt;

        private readonly WalkShape[] _all = new WalkShape[Count];

        public WalkBikes(byte[] file)
        {
            using var reader = new BinaryReader(new MemoryStream(file, false), Encoding.ASCII);
            if (reader.ReadUInt32() != 0x324b4c57 || reader.ReadByte() != Count) throw new InvalidDataException("These are not the motorcycles of this version.");
            for (int i = 0; i < Count; i++)
            {
                WalkShape shape = _all[i] = new WalkShape();
                int corners = reader.ReadInt32(), order = reader.ReadInt32();
                for (int k = 0; k < corners; k++)
                {
                    var place = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) / 10_000;
                    var normal = new Vector3(reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte()) / 127;
                    var color = new Vector4(reader.ReadByte() / 255f, reader.ReadByte() / 255f, reader.ReadByte() / 255f, 0);
                    int what = reader.ReadByte();
                    color.W = what == 0 && color.X + color.Y + color.Z > .5f ? WalkShape.Smooth : what;
                    shape.Add(place, normal, color, default);
                }
                for (int k = 0; k < order; k++) shape.Triangles.Add(reader.ReadUInt16());
            }
        }

        public WalkShape this[WalkRideKind kind] => _all[kind < WalkRideKind.Motorcycle ? Count - (int)WalkRideKind.Motorcycle + (int)kind : kind - WalkRideKind.Motorcycle - 1];
    }
}
