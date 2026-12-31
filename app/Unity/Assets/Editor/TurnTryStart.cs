using System.IO;
using UnityEditor;
using UnityEngine;

namespace Tycoon.App.Editor
{
    public static class TurnTryStart
    {
        public static void Run()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Try"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "start.txt"), SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + " " + SystemInfo.graphicsDeviceVersion + "\n");
            try
            {
                PhoneBuild.Prepare();
                File.AppendAllText(Path.Combine(folder, "start.txt"), "prepared\n");
                EditorApplication.EnterPlaymode();
            }
            catch (System.Exception error)
            {
                File.AppendAllText(Path.Combine(folder, "start.txt"), error + "\n");
                EditorApplication.Exit(1);
            }
        }
    }
}
