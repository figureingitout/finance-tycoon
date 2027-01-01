using System;
using System.Collections.Generic;
using Tycoon.Screens;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>Paints pictures of homes in the player's colors, on the graphics chip. Each becomes a picture of its own, so a map can draw it like any other.</summary>
    internal sealed class HomePainter
    {
        /// <summary>Somebody who tries many colors leaves many pictures behind. Above this number, those that nobody asked for in a while go.</summary>
        private const int Most = 64;
        private const float Forgotten = 300;

        private static readonly int Mark = Shader.PropertyToID("_Mark");
        private static readonly int[] Before = Array.ConvertAll(new[] { 0, 1, 2 }, part => Shader.PropertyToID("_Old" + part)), After = Array.ConvertAll(new[] { 0, 1, 2 }, part => Shader.PropertyToID("_New" + part));

        private sealed class Painted
        {
            public RenderTexture Picture = null!;
            public float Asked;
        }

        private readonly Dictionary<string, Painted> _all = new Dictionary<string, Painted>();
        private Material? _brush;

        /// <summary>The finished picture, or null if it still has to be painted. The phone may forget such pictures while the app rests.</summary>
        public Texture? Find(string name)
        {
            if (!_all.TryGetValue(name, out Painted painted)) return null;
            if (!painted.Picture.IsCreated())
            {
                Drop(name);
                return null;
            }
            painted.Asked = Time.unscaledTime;
            return painted.Picture;
        }

        public Texture Paint(string name, PaintJob job, Texture2D picture, Texture2D mark)
        {
            if (_all.Count >= Most) Forget();
            _brush ??= new Material(Resources.Load<Shader>("PaintedHome")) { hideFlags = HideFlags.HideAndDontSave };
            _brush.SetTexture(Mark, mark);
            for (int part = 0; part < 3; part++)
            {
                _brush.SetVector(Before[part], Linear(job.Old[part], 1));
                _brush.SetVector(After[part], job.New[part] is (float, float, float) color ? Linear(color, 1) : Vector4.zero);
            }
            bool small = picture.mipmapCount > 1;
            var made = new RenderTexture(picture.width, picture.height, 0, RenderTextureFormat.ARGB32)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave, useMipMap = small, autoGenerateMips = small, filterMode = picture.filterMode, wrapMode = TextureWrapMode.Clamp,
            };
            made.Create();
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(picture, made, _brush);
            RenderTexture.active = before;
            _all[name] = new Painted { Picture = made, Asked = Time.unscaledTime };
            return made;
        }

        /// <summary>The shader counts in light, not in the numbers of a screen. A vector reaches it as it is.</summary>
        private static Vector4 Linear((float R, float G, float B) color, float strength) =>
            new Vector4(Mathf.GammaToLinearSpace(color.R), Mathf.GammaToLinearSpace(color.G), Mathf.GammaToLinearSpace(color.B), strength);

        private void Forget()
        {
            foreach (string name in new List<string>(_all.Keys)) if (Time.unscaledTime - _all[name].Asked > Forgotten) Drop(name);
        }

        public void Drop(Predicate<string> which)
        {
            foreach (string name in new List<string>(_all.Keys)) if (which(name)) Drop(name);
        }

        private void Drop(string name)
        {
            RenderTexture picture = _all[name].Picture;
            picture.Release();
            UnityEngine.Object.Destroy(picture);
            _all.Remove(name);
        }
    }
}
