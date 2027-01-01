#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Tycoon.App
{
    /// <summary>What the iPhone knows about motion, vibration and its keyboard. The Apple side is in Plugins/iOS/TycoonPhone.mm.</summary>
    internal static class PhoneFeel
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int TycoonPhoneReducesMotion();
        [DllImport("__Internal")] private static extern void TycoonPhoneKnock();
        [DllImport("__Internal")] private static extern float TycoonPhoneKeyboardPart();

        public static bool ReducesMotion => TycoonPhoneReducesMotion() == 1;
        public static void Knock() => TycoonPhoneKnock();

        /// <summary>How much of the screen's height the keyboard covers, from 0 to 1.</summary>
        public static float KeyboardPart => TycoonPhoneKeyboardPart();
#else
        public static bool ReducesMotion => false;
        public static void Knock() { }
        public static float KeyboardPart => 0;
#endif
    }
}
