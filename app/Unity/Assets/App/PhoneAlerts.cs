#if UNITY_IOS && !UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Tycoon.Screens;

namespace Tycoon.App
{
    /// <summary>The iPhone's notifications. The Apple side is in Plugins/iOS/TycoonNotes.mm.</summary>
    internal sealed class PhoneAlerts : IPhoneNotes
    {
        [DllImport("__Internal")] private static extern int TycoonNotesPermission();
        [DllImport("__Internal")] private static extern void TycoonNotesAsk();
        [DllImport("__Internal")] private static extern void TycoonNotesOpenSettings();
        [DllImport("__Internal")] private static extern void TycoonNotesClear();
        [DllImport("__Internal")] private static extern void TycoonNotesAdd(double at, [MarshalAs(UnmanagedType.LPUTF8Str)] string title, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, [MarshalAs(UnmanagedType.LPUTF8Str)] string opens, int quiet);
        [DllImport("__Internal")] private static extern string? TycoonNotesTakeOpened();

        public NotePermission Permission => (NotePermission)TycoonNotesPermission();
        public void Ask() => TycoonNotesAsk();
        public void OpenSettings() => TycoonNotesOpenSettings();
        public void Clear() => TycoonNotesClear();

        public void Plan(IReadOnlyList<PhoneNote> notes)
        {
            TycoonNotesClear();
            foreach (PhoneNote note in notes) TycoonNotesAdd(note.At, note.Title, note.Text, note.Opens, note.Quiet ? 1 : 0);
        }

        /// <summary>What the notification that the player tapped opens, once. Empty if none was tapped.</summary>
        public static string TakeOpened() => TycoonNotesTakeOpened() ?? "";
    }

    /// <summary>Asks the iPhone how old the player is, only where the law says so. See app/ios/AgeCheck.swift.</summary>
    internal static class PhoneAge
    {
        [DllImport("__Internal")] private static extern void TycoonPhoneAskAge();
        [DllImport("__Internal")] private static extern int TycoonPhoneAge();

        public static void Ask() => TycoonPhoneAskAge();

        /// <summary>True if the player is under 13, or if the law asks for an age and none was given.</summary>
        public static bool IsChild => TycoonPhoneAge() == 2;
    }

    /// <summary>The widget on the home screen. The Apple side is in Plugins/iOS/TycoonWidget.mm and app/ios/Widget.</summary>
    internal sealed class PhoneWidget : IPhoneWidget
    {
        [DllImport("__Internal")] private static extern void TycoonWidgetShow([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
        [DllImport("__Internal")] private static extern void TycoonWidgetClear();

        public void Show(string data) => TycoonWidgetShow(data);
        public void Clear() => TycoonWidgetClear();
    }
}
#endif
