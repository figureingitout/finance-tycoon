#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>
    /// What the game asks of an Android phone, as PhoneFeel, PhoneAlerts and the Files app do on the iPhone. The Android side
    /// is in Plugins/Android/BricksPhone.androidlib. Asking it takes longer than asking an iPhone, so what can change by
    /// itself is only looked at a few times a second.
    /// </summary>
    internal sealed class AndroidPhone : IPhoneNotes, IPhoneFiles
    {
        private const float SecondsBetweenLooks = 0.25f;
        private static readonly AndroidJavaClass Java = new AndroidJavaClass("com.figureingitout.bricks.Phone");
        private static float[] _edges = new float[5];
        private static float _lookAt, _askAt;
        private static bool _reducesMotion;
        private static string _opened = "";
        private static NotePermission _mayNotify;

        /// <summary>Call once, before anything else here.</summary>
        public static void Start()
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            Java.CallStatic("start", activity);
        }

        // ---- The screen ---------------------------------------------------------------------------------------------

        private static float[] Edges
        {
            get
            {
                // The keyboard slides in, and the page follows it.
                if (Time.unscaledTime < _lookAt && !TouchScreenKeyboard.visible) return _edges;
                _lookAt = Time.unscaledTime + SecondsBetweenLooks;
                _edges = Java.CallStatic<float[]>("edges");
                _reducesMotion = Java.CallStatic<bool>("reducesMotion");
                return _edges;
            }
        }

        /// <summary>The part of the screen that neither the clock, the camera nor Android's own buttons cover, in pixels from the lower left.</summary>
        public static Rect Safe
        {
            get
            {
                float[] edges = Edges;
                return Rect.MinMaxRect(Mathf.Round(edges[0] * Screen.width), Mathf.Round(edges[3] * Screen.height), Mathf.Round((1 - edges[2]) * Screen.width), Mathf.Round((1 - edges[1]) * Screen.height));
            }
        }

        public static float KeyboardPart => Edges[4];
        public static bool ReducesMotion => _reducesMotion;
        public static void Knock() => Java.CallStatic("knock");

        /// <summary>Around the work that is done when the game is left. Without it, Android may stop a slow phone in the middle of it.</summary>
        public static void BeginFinish() => Java.CallStatic("beginFinish");
        public static void EndFinish() => Java.CallStatic("endFinish");
        public static void Leave() => Java.CallStatic("leave");

        // ---- Files --------------------------------------------------------------------------------------------------

        public static void Share(byte[] picture, string words)
        {
            var bytes = new sbyte[picture.Length]; // Java's bytes have a sign.
            Buffer.BlockCopy(picture, 0, bytes, 0, bytes.Length);
            Java.CallStatic("share", bytes, AndroidWords.For(words));
        }

        public bool HandOver(string path) => Java.CallStatic<bool>("handOver", path);

        public void Pick()
        {
            Directory.CreateDirectory(Application.persistentDataPath);
            Java.CallStatic("pick", Application.persistentDataPath);
        }

        // ---- Notifications --------------------------------------------------------------------------------------------

        private static void Look()
        {
            if (Time.unscaledTime < _askAt) return;
            _askAt = Time.unscaledTime + SecondsBetweenLooks;
            _mayNotify = (NotePermission)Java.CallStatic<int>("mayNotify");
            string opened = Java.CallStatic<string>("takeOpened");
            if (opened.Length > 0) _opened = opened;
        }

        public NotePermission Permission
        {
            get
            {
                Look();
                return _mayNotify;
            }
        }

        public void Ask() => Java.CallStatic("ask");
        public void OpenSettings() => Java.CallStatic("openSettings");
        public void Clear() => Java.CallStatic("clearNotes");

        public void Plan(IReadOnlyList<PhoneNote> notes)
        {
            if (notes.Count == 0) Clear();
            else
                Java.CallStatic("planNotes", notes.Select(note => note.At).ToArray(), notes.Select(note => AndroidWords.For(note.Title)).ToArray(), notes.Select(note => AndroidWords.For(note.Text)).ToArray(),
                    notes.Select(note => note.Opens).ToArray(), notes.Select(note => note.Quiet).ToArray());
        }

        /// <summary>What the notification that the player tapped opens, once. Empty if none was tapped.</summary>
        public static string TakeOpened()
        {
            Look();
            string opened = _opened;
            _opened = "";
            return opened;
        }
    }
}
#endif
