using System.IO;
using Tycoon.Content;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.IO.Compression;
#endif

namespace Tycoon.App
{
    /// <summary>
    /// The files that come with the app. On the iPhone they lie in a folder. On Android they are never unpacked: the whole
    /// app is one zip file, and they are read out of it.
    /// </summary>
    internal sealed class Bundled : IPackFiles
    {
        private readonly string _folder;

        /// <param name="folder">Such as "content/guide".</param>
        public Bundled(string folder) { _folder = folder; }

        string? IPackFiles.Read(string name) => Read(_folder + "/" + name);

        /// <summary>Returns null if the file does not exist.</summary>
        public static string? Read(string name)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // A new one each time: a page reads few files, and only while the app starts.
            using ZipArchive app = ZipFile.OpenRead(Application.dataPath);
            ZipArchiveEntry? entry = app.GetEntry("assets/" + name);
            if (entry == null) return null;
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
#else
            string path = Path.Combine(Application.streamingAssetsPath, name);
            return File.Exists(path) ? File.ReadAllText(path) : null;
#endif
        }
    }
}
