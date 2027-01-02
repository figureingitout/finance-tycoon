using System;
using System.IO;
using System.Numerics;
using System.Text;

namespace Tycoon.Screens
{
    /// <summary>The bodies of the people on the sidewalks, made by walk/models/people.py. Every corner follows two joints, so that knees, elbows and shoulders bend without a seam.</summary>
    public sealed class WalkPeople
    {
        /// <summary>Somebody in a suit, in a long coat with long hair, with a bag on the back, in a sweater, and in a winter coat with a scarf.</summary>
        public const int Kinds = 5;

        /// <summary>How many numbers each corner has.</summary>
        public const int Numbers = 14;

        /// <summary>One body, ready for the graphics chip.</summary>
        public sealed class Body
        {
            /// <summary>For each corner: place, normal, light, share of the first joint, tint, nothing, both joints as first + 16 x second, color, and two times nothing.</summary>
            public readonly float[] Corners;
            public readonly int[] Order;

            internal Body(float[] corners, int[] order)
            {
                Corners = corners;
                Order = order;
            }

            public int Count => Corners.Length / Numbers;
        }

        /// <summary>With every detail, and for those who are farther away.</summary>
        public readonly Body[] Near = new Body[Kinds], Far = new Body[Kinds];

        /// <summary>Where the joints of each kind are while it stands still with its arms a little away from its body. See <see cref="WalkJoint"/>.</summary>
        public readonly Vector3[][] Joints = new Vector3[Kinds][];

        public WalkPeople(byte[] file)
        {
            using var reader = new BinaryReader(new MemoryStream(file, false), Encoding.ASCII);
            if (reader.ReadUInt32() != 0x314b4c57 || reader.ReadByte() != Kinds || reader.ReadByte() != 2) throw new InvalidDataException("These are not the people of this version.");
            for (int kind = 0; kind < Kinds; kind++)
            {
                Joints[kind] = new Vector3[WalkCrowd.Joints];
                for (int i = 0; i < WalkCrowd.Joints; i++) Joints[kind][i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                Near[kind] = Read(reader);
                Far[kind] = Read(reader);
            }
        }

        private static Body Read(BinaryReader reader)
        {
            var corners = new float[reader.ReadInt32() * Numbers];
            var order = new int[reader.ReadInt32()];
            for (int at = 0; at < corners.Length; at += Numbers)
            {
                for (int k = 0; k < 3; k++) corners[at + k] = reader.ReadInt16() / 10_000f;
                for (int k = 3; k < 6; k++) corners[at + k] = reader.ReadSByte() / 127f;
                int color = reader.ReadByte(), first = reader.ReadByte(), second = reader.ReadByte();
                corners[at + 7] = reader.ReadByte() / 255f;
                corners[at + 6] = reader.ReadByte() / 255f;
                corners[at + 8] = reader.ReadByte() / 255f;
                reader.ReadByte();
                corners[at + 10] = first + 16 * second;
                corners[at + 11] = color;
            }
            for (int i = 0; i < order.Length; i++) order[i] = reader.ReadUInt16();
            return new Body(corners, order);
        }
    }
}
