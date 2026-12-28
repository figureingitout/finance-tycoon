#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Tycoon.App
{
    /// <summary>What the iPhone knows about motion and vibration. The Apple side is in Plugins/iOS/TycoonPhone.mm.</summary>
    internal static class PhoneFeel
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int TycoonPhoneReducesMotion();
        [DllImport("__Internal")] private static extern void TycoonPhoneKnock();

        public static bool ReducesMotion => TycoonPhoneReducesMotion() == 1;
        public static void Knock() => TycoonPhoneKnock();
#else
        public static bool ReducesMotion => false;
        public static void Knock() { }
#endif
    }
}
