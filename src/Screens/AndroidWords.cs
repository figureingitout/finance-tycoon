using System;

namespace Tycoon.Screens
{
    /// <summary>
    /// The pages are written for the iPhone. On an Android phone the app passes every text through here just before it is
    /// shown, so nobody who writes a page has to think of two phones.
    /// </summary>
    public static class AndroidWords
    {
        /// <summary>From special to general, because each works on what the ones before left.</summary>
        private static readonly (string Apple, string Android)[] Changes =
        {
            ("Copies and iCloud", "Copies"), ("copies and iCloud", "copies"),
            (" With iCloud Drive, your games are also copied to your own iCloud, where only you can see them.", ""),
            ("Your runs follow you between devices through iCloud.", "On iPhones, your runs follow you between devices."),
            ("The silent switch of your iPhone turns them off too.", "They are as loud as music and videos on your phone."),
            ("Add a run from the Files app", "Add a run from a file"),
            ("Save a copy to Files", "Save a copy to Downloads"), ("Save to Files", "Save to Downloads"),
            ("put it back into the game's folder in the Files app", "pick the file on this page"),
            ("to the Files app", "to the Downloads folder"),
            ("An iPhone", "A phone"), ("an iPhone", "a phone"), ("iPhone", "phone"),
        };

        public static string For(string text)
        {
            if (text.IndexOf("iPhone", StringComparison.Ordinal) < 0 && text.IndexOf("iCloud", StringComparison.Ordinal) < 0 && text.IndexOf("Files", StringComparison.Ordinal) < 0) return text;
            foreach ((string apple, string android) in Changes) text = text.Replace(apple, android);
            return text;
        }
    }
}
