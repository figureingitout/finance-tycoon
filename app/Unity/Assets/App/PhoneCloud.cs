#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Tycoon.Service;

namespace Tycoon.App
{
    /// <summary>The game's iCloud folder. The Apple side is in Plugins/iOS/TycoonCloud.mm.</summary>
    internal sealed class PhoneCloud : ICloudFolder
    {
        [DllImport("__Internal")] private static extern void TycoonCloudStart();
        [DllImport("__Internal")] private static extern int TycoonCloudReady();
        [DllImport("__Internal")] private static extern int TycoonCloudChanges();
        [DllImport("__Internal")] private static extern IntPtr TycoonCloudNames();
        [DllImport("__Internal")] private static extern int TycoonCloudRead([MarshalAs(UnmanagedType.LPUTF8Str)] string name, out IntPtr bytes);
        [DllImport("__Internal")] private static extern int TycoonCloudWrite([MarshalAs(UnmanagedType.LPUTF8Str)] string name, byte[] bytes, int length);
        [DllImport("__Internal")] private static extern int TycoonCloudDelete([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport("__Internal")] private static extern void TycoonCloudFree(IntPtr memory);

        public PhoneCloud() => TycoonCloudStart();

        public bool IsReady => TycoonCloudReady() == 1;
        public int Changes => TycoonCloudChanges();

        public IReadOnlyList<string> Names()
        {
            IntPtr text = TycoonCloudNames();
            try
            {
                return (Marshal.PtrToStringUTF8(text) ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            }
            finally
            {
                TycoonCloudFree(text);
            }
        }

        public byte[]? Read(string name)
        {
            int length = TycoonCloudRead(name, out IntPtr memory);
            if (length < 0) return null;
            try
            {
                var bytes = new byte[length];
                Marshal.Copy(memory, bytes, 0, length);
                return bytes;
            }
            finally
            {
                TycoonCloudFree(memory);
            }
        }

        public void Write(string name, byte[] bytes)
        {
            if (TycoonCloudWrite(name, bytes, bytes.Length) != 1) throw new IOException("The run could not be copied to iCloud. It is still saved on this device.");
        }

        public void Delete(string name)
        {
            if (TycoonCloudDelete(name) != 1) throw new IOException("The iCloud copy could not be deleted.");
        }
    }
}
#endif
