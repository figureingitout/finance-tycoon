using System;
using System.Collections.Generic;
using System.Text;

namespace Tycoon.Screens
{
    /// <summary>
    /// A simple model behind every picture of the city, made by art/shapes.py: roofs and lawns, the walls between them, and trees. The
    /// pictures lie over it while the map turns. All in meters from the lot's nearest left corner, as it lies when nothing is turned.
    /// </summary>
    public sealed class SpriteShapes
    {
        /// <summary>A flat piece of four corners, clockwise from the top left as somebody in front of it sees them.</summary>
        internal struct Face
        {
            public float X0, Y0, Z0, X1, Y1, Z1, X2, Y2, Z2, X3, Y3, Z3;

            /// <summary>One bit for each side of the map whose picture shows it.</summary>
            public byte Seen;
        }

        internal struct Tree
        {
            public float X, Y, Z, Radius;
            public byte Seen;

            /// <summary>The top it stands on, or -1.</summary>
            public int Top;
        }

        internal sealed class Model
        {
            /// <summary>For each top its walls and then itself.</summary>
            public Face[][] Tops = new Face[0][];

            /// <summary>For each side of the map: the tops from the furthest to the nearest.</summary>
            public byte[][] Orders = new byte[4][];
            public Tree[] Trees = new Tree[0];
        }

        private readonly SortedDictionary<string, Model> _all = new SortedDictionary<string, Model>(StringComparer.Ordinal);

        /// <param name="file">What art/shapes_to_file.py wrote.</param>
        public SpriteShapes(byte[] file)
        {
            int at = 0;
            float Meters()
            {
                at += 2;
                return unchecked((short)(file[at - 2] | file[at - 1] << 8)) / 100f;
            }
            while (at < file.Length)
            {
                int length = file[at++];
                string name = Encoding.ASCII.GetString(file, at, length);
                at += length;
                var model = new Model { Tops = new Face[file[at++]][] };
                var ground = new (float X0, float Y0, float X1, float Y1)[model.Tops.Length];
                for (int i = 0; i < model.Tops.Length; i++)
                {
                    float x0 = Meters(), y0 = Meters(), x1 = Meters(), y1 = Meters(), z = Meters(), right = Meters() - z, back = Meters() - z;
                    ground[i] = (x0, y0, x1, y1);
                    byte seen = file[at++];
                    var faces = new Face[file[at++] + 1];
                    float High(float x, float y) => z + right * (x - x0) / (x1 - x0) + back * (y - y0) / (y1 - y0);
                    for (int wall = 0; wall < faces.Length - 1; wall++)
                    {
                        int side = file[at++];
                        byte wallSeen = file[at++];
                        float from = Meters(), to = Meters(), footFrom = Meters(), footTo = Meters(), edge = side == 0 ? x1 : side == 1 ? y1 : side == 2 ? x0 : y0;
                        if (side == 1 || side == 2) (from, to, footFrom, footTo) = (to, from, footTo, footFrom);
                        (float leftX, float leftY, float rightX, float rightY) = side % 2 == 0 ? (edge, from, edge, to) : (from, edge, to, edge);
                        faces[wall] = new Face
                        {
                            X0 = leftX, Y0 = leftY, Z0 = High(leftX, leftY), X1 = rightX, Y1 = rightY, Z1 = High(rightX, rightY),
                            X2 = rightX, Y2 = rightY, Z2 = footTo, X3 = leftX, Y3 = leftY, Z3 = footFrom, Seen = wallSeen,
                        };
                    }
                    faces[faces.Length - 1] = new Face
                    {
                        X0 = x0, Y0 = y1, Z0 = High(x0, y1), X1 = x1, Y1 = y1, Z1 = High(x1, y1), X2 = x1, Y2 = y0, Z2 = High(x1, y0), X3 = x0, Y3 = y0, Z3 = z, Seen = seen,
                    };
                    model.Tops[i] = faces;
                }
                for (int side = 0; side < 4; side++)
                {
                    model.Orders[side] = new byte[model.Tops.Length];
                    Array.Copy(file, at, model.Orders[side], 0, model.Tops.Length);
                    at += model.Tops.Length;
                }
                model.Trees = new Tree[file[at++]];
                for (int i = 0; i < model.Trees.Length; i++)
                {
                    float x = Meters(), y = Meters();
                    model.Trees[i] = new Tree { X = x, Y = y, Z = Meters(), Radius = Meters(), Seen = file[at++], Top = Array.FindIndex(ground, one => x >= one.X0 && x < one.X1 && y >= one.Y0 && y < one.Y1) };
                }
                _all[name] = model;
            }
        }

        public int Count => _all.Count;

        /// <param name="picture">As in a map: city/house-0, or city1/house-0 for the next side. They share a model.</param>
        internal Model? Of(string picture) => _all.TryGetValue(picture.Substring(picture.IndexOf('/') + 1), out Model? model) ? model : null;
    }
}
