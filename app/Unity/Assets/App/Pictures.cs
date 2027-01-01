using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Screens;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>The pictures the pages show, and the models under those of the city. What a map may need soon can be loaded while the game goes on.</summary>
    public sealed class Pictures
    {
        /// <summary>The place of the pictures for scenes. They are large and rarely shown, so they stay small files in the app and leave the memory afterwards.</summary>
        private const string Scenes = "moment/";
        private readonly Dictionary<string, Texture2D> _all = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, ResourceRequest> _coming = new Dictionary<string, ResourceRequest>();
        private readonly HomePainter _painter = new HomePainter();
        private Task<SpriteShapes>? _shapes;

        /// <summary>Waits for a picture that is not here yet. One with colors in its name is painted first.</summary>
        public Texture Get(string name)
        {
            if (!HomeColors.IsPainted(name)) return Drawn(name);
            if (_painter.Find(name) is Texture ready) return ready;
            if (!(HomeColors.JobOf(name) is PaintJob job)) return Drawn(HomeColors.Bare(name));
            Texture2D picture = Drawn(job.Picture), mark = Drawn(job.Mark);
            if (picture == null || mark == null) return picture!;
            Texture painted = _painter.Paint(name, job, picture, mark);

            // Nothing else needs the mark.
            _all.Remove(job.Mark);
            Resources.UnloadAsset(mark);
            return painted;
        }

        /// <summary>False for a painted picture that is gone, so whoever shows it has to ask for it again.</summary>
        public bool Holds(string name) => !HomeColors.IsPainted(name) || _painter.Find(name) != null || HomeColors.JobOf(name) == null;

        private Texture2D Drawn(string name)
        {
            if (_all.TryGetValue(name, out Texture2D picture)) return picture;
            if (_coming.TryGetValue(name, out ResourceRequest request))
            {
                _coming.Remove(name);
                picture = (Texture2D)request.asset;
            }
            else picture = name.StartsWith(Scenes, StringComparison.Ordinal) ? Scene(name) : Resources.Load<Texture2D>("Art/" + name);
            _all[name] = picture;
            return picture;
        }

        public bool HasScenes { get; private set; }

        private Texture2D Scene(string name)
        {
            TextAsset file = Resources.Load<TextAsset>("Art/" + name + ".jpg");
            HasScenes = true;
            var picture = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            picture.LoadImage(file.bytes, true);
            Resources.UnloadAsset(file);
            return picture;
        }

        public void DropScenes()
        {
            HasScenes = false;
            var shown = new List<string>();
            foreach (string name in _all.Keys) if (name.StartsWith(Scenes, StringComparison.Ordinal)) shown.Add(name);
            foreach (string name in shown)
            {
                UnityEngine.Object.Destroy(_all[name]);
                _all.Remove(name);
            }
        }

        /// <summary>Loads a picture in the background, a little in every frame.</summary>
        public void Prepare(string name)
        {
            if (HomeColors.JobOf(name) is PaintJob job)
            {
                if (_painter.Find(name) != null) return;
                Prepare(job.Picture);
                Prepare(job.Mark);
                return;
            }
            if (_all.ContainsKey(name) || _coming.ContainsKey(name)) return;
            Application.backgroundLoadingPriority = ThreadPriority.Low;
            _coming[name] = Resources.LoadAsync<Texture2D>("Art/" + name);
        }

        /// <summary>True once everything that was prepared is here.</summary>
        public bool IsReady
        {
            get
            {
                foreach (ResourceRequest request in _coming.Values)
                {
                    if (!request.isDone) return false;
                }
                return true;
            }
        }

        /// <summary>Starts to read the models on another thread.</summary>
        public void PrepareShapes()
        {
            if (_shapes != null) return;
            byte[] file = Resources.Load<TextAsset>("Art/city-shapes").bytes, coats = Resources.Load<TextAsset>("Art/city-coats").bytes;
            _shapes = Task.Run(() => new SpriteShapes(file, coats));
        }

        public SpriteShapes Shapes
        {
            get
            {
                PrepareShapes();
                return _shapes!.Result;
            }
        }

        /// <summary>The city takes memory for each of its sides, 0 to 3, so those that are not needed go.</summary>
        public void KeepSides(Predicate<int> needed)
        {
            _painter.Drop(name => SideOf(name) is int side && side >= 0 && !needed(side));
            var others = new List<string>();
            foreach (string name in _all.Keys) if (SideOf(name) is int side && side >= 0 && !needed(side)) others.Add(name);
            foreach (string name in _coming.Keys) if (SideOf(name) is int side && side >= 0 && !needed(side) && _coming[name].isDone) others.Add(name);
            foreach (string name in others)
            {
                Texture2D picture = Drawn(name);
                if (picture != null) Resources.UnloadAsset(picture);
                _all.Remove(name);
            }
        }

        /// <summary>The side a picture shows, such as 2 for "city2/house-1" and "snow2/house-1". -1 for the city from the front, which also stands on other pages, and for streets, which look the same from every side.</summary>
        private static int SideOf(string name)
        {
            int end = name.IndexOf('/');
            if (end <= 0 || name[end - 1] < '0' || name[end - 1] > '3') return -1;
            return string.CompareOrdinal(name, end + 1, "street", 0, 6) == 0 || string.CompareOrdinal(name, end + 1, "front", 0, 5) == 0 ? -1 : name[end - 1] - '0';
        }
    }
}
