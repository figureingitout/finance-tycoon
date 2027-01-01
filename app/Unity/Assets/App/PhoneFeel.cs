#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>What the phone knows about motion, vibration, its keyboard and the edges of its screen, and its sheet for sharing. The Apple side is in Plugins/iOS/TycoonPhone.mm, and Android has AndroidPhone.</summary>
    internal static class PhoneFeel
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int TycoonPhoneReducesMotion();
        [DllImport("__Internal")] private static extern void TycoonPhoneKnock();
        [DllImport("__Internal")] private static extern void TycoonPhoneShare(byte[] picture, int length, [MarshalAs(UnmanagedType.LPUTF8Str)] string words);
        [DllImport("__Internal")] private static extern float TycoonPhoneKeyboardPart();

        public static bool ReducesMotion => TycoonPhoneReducesMotion() == 1;
        public static void Knock() => TycoonPhoneKnock();
        public static void Share(byte[] picture, string words) => TycoonPhoneShare(picture, picture.Length, words);

        /// <summary>How much of the screen's height the keyboard covers, from 0 to 1.</summary>
        public static float KeyboardPart => TycoonPhoneKeyboardPart();
#elif UNITY_ANDROID && !UNITY_EDITOR
        public static bool ReducesMotion => AndroidPhone.ReducesMotion;
        public static void Knock() => AndroidPhone.Knock();
        public static void Share(byte[] picture, string words) => AndroidPhone.Share(picture, words);
        public static float KeyboardPart => AndroidPhone.KeyboardPart;
#else
        public static bool ReducesMotion => false;
        public static void Knock() { }
        public static void Share(byte[] picture, string words) { }
        public static float KeyboardPart => 0;
#endif

        /// <summary>The part of the screen that nothing of the phone covers, in pixels from the lower left.</summary>
#if UNITY_ANDROID && !UNITY_EDITOR
        public static Rect Safe => AndroidPhone.Safe;
        public const bool IsAndroid = true;
#else
        public static Rect Safe => Screen.safeArea;
        public const bool IsAndroid = false;
#endif
    }
}
