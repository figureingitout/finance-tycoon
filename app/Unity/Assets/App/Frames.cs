using UnityEngine;
using UnityEngine.Rendering;

namespace Tycoon.App
{
    /// <summary>
    /// How often the phone draws the screen. Mostly nothing on it moves for seconds, and drawing the same picture sixty times
    /// a second is what empties the battery. Whatever moves says so here. Touches and time are still looked at in every frame.
    /// </summary>
    internal static class Frames
    {
        /// <summary>At sixty frames a second: ten pictures a second while nothing moves, thirty for rain, snow and animals.</summary>
        private const int Quiet = 6, Half = 2;

        /// <summary>A page or a map still glides for a moment after the finger is up.</summary>
        public const float AfterTouch = 3;

        private static float _smoothUntil, _halfUntil;

        /// <summary>Something moves, starting with this frame.</summary>
        public static void Smooth(float seconds)
        {
            _smoothUntil = Mathf.Max(_smoothUntil, Time.unscaledTime + seconds);
            OnDemandRendering.renderFrameInterval = 1;
        }

        /// <summary>Something small moves, and half as many pictures are enough for it.</summary>
        public static void Falling() => _halfUntil = Time.unscaledTime + 0.25f;

        /// <summary>Call every frame.</summary>
        public static void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            // What holds a finger can keep its movements to itself, so the phone is asked too.
            if (Input.touchCount > 0) Smooth(AfterTouch);
#endif
            float now = Time.unscaledTime;
            int wanted = now < _smoothUntil ? 1 : now < _halfUntil ? Half : Quiet;
            if (OnDemandRendering.renderFrameInterval != wanted) OnDemandRendering.renderFrameInterval = wanted;
        }
    }
}
