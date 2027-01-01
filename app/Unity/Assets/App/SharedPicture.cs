using System;
using Tycoon.Screens.Layout;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Draws views on a picture of their own instead of the screen. So it is as sharp on every phone, and no
    /// button, message or rounded corner of the phone is on it.
    /// </summary>
    internal sealed class SharedPicture : MonoBehaviour
    {
        /// <summary>Pixels per point: a poster of 396 points becomes 1188 pixels wide.</summary>
        private const int Scale = 3;

        /// <summary>Unity lays the views out in the first frame and draws letters it has not used before in the next ones.</summary>
        private const int FramesToWait = 6;

        private PanelSettings _panel = null!;
        private RenderTexture _paper = null!;
        private Action<byte[]> _ready = null!;
        private int _frames;

        /// <param name="ready">Gets the picture as a PNG, a few frames later.</param>
        public static void Make(View view, float width, float height, Action<byte[]> ready)
        {
            if (FindAnyObjectByType<SharedPicture>() != null) return;
            var place = new GameObject("Shared picture");
            place.SetActive(false);
            var picture = place.AddComponent<SharedPicture>();
            picture._ready = ready;

            // Round corners and what is cut off at them need the 24 bits.
            picture._paper = new RenderTexture(Mathf.RoundToInt(width * Scale), Mathf.RoundToInt(height * Scale), 24, RenderTextureFormat.ARGB32);
            PanelSettings panel = picture._panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Theme");
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = Scale;
            panel.targetTexture = picture._paper;
            panel.clearColor = true;
            panel.clearDepthStencil = true;
            var document = place.AddComponent<UIDocument>();
            document.panelSettings = panel;
            place.SetActive(true);
            var drawer = new ViewDrawer(_ => { }, () => { });
            drawer.Show(view);
            document.rootVisualElement.Add(drawer.Root);
        }

        private void LateUpdate()
        {
            App.Frames.Smooth(0.1f);
            if (++_frames <= FramesToWait) return;
            RenderTexture before = RenderTexture.active;
            var picture = new Texture2D(_paper.width, _paper.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = _paper;
                picture.ReadPixels(new Rect(0, 0, _paper.width, _paper.height), 0, 0);
                picture.Apply();
                _ready(picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = before;
                Destroy(picture);
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            _panel.targetTexture = null;
            _paper.Release();
            Destroy(_paper);
            Destroy(_panel);
        }
    }
}
