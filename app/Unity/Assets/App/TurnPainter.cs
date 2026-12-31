using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tycoon.App
{
    /// <summary>
    /// Draws a map that turns into a picture of its own, afresh for every frame. The usual way to draw on a page is not made for thousands of
    /// pieces that all change in every frame: on a real iPhone most of them got lost and the buildings flashed.
    /// </summary>
    public sealed class TurnPainter : IDisposable
    {
        /// <summary>How many pictures one drawing step can use.</summary>
        private const int Slots = 8;

        [StructLayout(LayoutKind.Sequential)]
        private struct Corner
        {
            public float X, Y, Z;
            public Color32 Tint;
            public float U, V, Slot;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
        };

        private const MeshUpdateFlags Unchecked = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        private static readonly int[] Names = Array.ConvertAll(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, slot => Shader.PropertyToID("_Picture" + slot));

        private readonly Mesh _mesh = new Mesh { name = "Turning map", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        private readonly Material _material = new Material(Resources.Load<Shader>("TurningMap")) { hideFlags = HideFlags.HideAndDontSave };
        private readonly CommandBuffer _commands = new CommandBuffer { name = "Turning map" };
        private readonly List<MaterialPropertyBlock> _steps = new List<MaterialPropertyBlock>();
        private readonly List<SubMeshDescriptor> _parts = new List<SubMeshDescriptor>();
        private readonly Texture2D?[] _slots = new Texture2D?[Slots];
        private Texture2D?[] _found = new Texture2D?[0];
        private Color32[] _tints = new Color32[0];
        private Corner[] _corners = new Corner[0];
        private int _room;

        /// <summary>What the map looks like now. Its colors are already multiplied by how much of the page they cover.</summary>
        public RenderTexture? Picture { get; private set; }

        /// <summary>True if there is a new picture, which the page has to show from now on.</summary>
        public bool Fit(int width, int height)
        {
            if (Picture != null && Picture.width == width && Picture.height == height) return false;
            Free();
            Picture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "Turning map", hideFlags = HideFlags.HideAndDontSave, useMipMap = false, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Picture.Create();
            return true;
        }

        /// <summary>The color of a picture, and false if it cannot be seen now.</summary>
        public delegate bool Coloring(MapSprite sprite, out Color32 tint);

        /// <summary>Draws one moment.</summary>
        /// <param name="wide">What the picture shows, in points of the scene. The place the map turns around is in its middle.</param>
        public void Draw(TurningMap map, Pictures pictures, Coloring coloring, float wide, float high)
        {
            int count = map.Count;
            Reserve(count);
            if (_found.Length < map.Pictures.Count) (_found, _tints) = (new Texture2D?[map.Pictures.Count], new Color32[map.Pictures.Count]);
            Array.Clear(_found, 0, _found.Length);
            _parts.Clear();

            TurnedPiece[] pieces = map.Pieces;
            int used = 0, from = 0, at = 0, before = -1, slot = 0;
            for (int i = 0; i < count; i++)
            {
                ref TurnedPiece piece = ref pieces[i];
                if (piece.Picture != before)
                {
                    Texture2D? picture = _found[piece.Picture];
                    if (picture == null)
                    {
                        MapSprite sprite = map.Pictures[piece.Picture];
                        if (!coloring(sprite, out _tints[piece.Picture])) continue;
                        picture = pictures.Get(sprite.Name);
                        if (picture == null) continue;
                        _found[piece.Picture] = picture;
                    }
                    slot = 0;
                    while (slot < used && _slots[slot] != picture) slot++;
                    if (slot == Slots)
                    {
                        EndPart(from, at, used);
                        (from, used, slot) = (at, 0, 0);
                    }
                    if (slot == used) _slots[used++] = picture;
                    before = piece.Picture;
                }
                Color32 tint = _tints[piece.Picture];
                tint.a = Palette.Level(tint.a * piece.Strength);
                int corner = 4 * at++;
                _corners[corner] = new Corner { X = piece.X0, Y = piece.Y0, Tint = tint, U = piece.U0, V = 1 - piece.V0, Slot = slot };
                _corners[corner + 1] = new Corner { X = piece.X1, Y = piece.Y1, Tint = tint, U = piece.U1, V = 1 - piece.V1, Slot = slot };
                _corners[corner + 2] = new Corner { X = piece.X2, Y = piece.Y2, Tint = tint, U = piece.U2, V = 1 - piece.V2, Slot = slot };
                _corners[corner + 3] = new Corner { X = piece.X3, Y = piece.Y3, Tint = tint, U = piece.U3, V = 1 - piece.V3, Slot = slot };
            }
            EndPart(from, at, used);

            _mesh.SetVertexBufferData(_corners, 0, 0, 4 * at, 0, Unchecked);
            _mesh.SetSubMeshes(_parts, Unchecked);
            _commands.Clear();
            _commands.SetRenderTarget(Picture);
            _commands.ClearRenderTarget(false, true, Color.clear);
            _commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-wide / 2, wide / 2, high / 2, -high / 2, -1, 1));
            for (int i = 0; i < _parts.Count; i++) _commands.DrawMesh(_mesh, Matrix4x4.identity, _material, i, 0, _steps[i]);
            Graphics.ExecuteCommandBuffer(_commands);
        }

        private void EndPart(int from, int to, int used)
        {
            if (from == to) return;
            if (_steps.Count == _parts.Count) _steps.Add(new MaterialPropertyBlock());
            for (int i = 0; i < used; i++) _steps[_parts.Count].SetTexture(Names[i], _slots[i]);
            _parts.Add(new SubMeshDescriptor(6 * from, 6 * (to - from)) { firstVertex = 4 * from, vertexCount = 4 * (to - from) });
        }

        /// <summary>Four corners make two triangles, so the order of the corners stays the same however many pieces there are.</summary>
        private void Reserve(int count)
        {
            if (count <= _room) return;
            _room = Mathf.NextPowerOfTwo(Math.Max(count, 8192));
            _corners = new Corner[4 * _room];
            var order = new int[6 * _room];
            for (int i = 0, corner = 0; i < order.Length; i += 6, corner += 4)
            {
                (order[i], order[i + 1], order[i + 2]) = (corner, corner + 1, corner + 2);
                (order[i + 3], order[i + 4], order[i + 5]) = (corner + 2, corner + 3, corner);
            }
            _mesh.Clear();
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(4 * _room, Layout);
            _mesh.SetIndexBufferParams(order.Length, IndexFormat.UInt32);
            _mesh.SetIndexBufferData(order, 0, 0, order.Length, Unchecked);
        }

        private void Free()
        {
            if (Picture == null) return;
            Picture.Release();
            UnityEngine.Object.Destroy(Picture);
            Picture = null;
        }

        public void Dispose()
        {
            Free();
            _commands.Dispose();
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }
    }
}
