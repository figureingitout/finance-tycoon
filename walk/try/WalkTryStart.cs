// Starts walk/try/WalkTry.cs in the editor. See .github/workflows/walk.yml.
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Tycoon.App.Editor
{
    public static class WalkTryStart
    {
        public static void Run()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Try"));
            Directory.CreateDirectory(folder);
            try
            {
                PhoneBuild.Prepare();
                foreach (string name in new[] { "WalkCity", "WalkThings" })
                {
                    var shader = Resources.Load<Shader>(name);
                    foreach (UnityEditor.Rendering.ShaderMessage message in ShaderUtil.GetShaderMessages(shader)) File.AppendAllText(Path.Combine(folder, "shaders.txt"), name + " " + message.severity + " line " + message.line + ": " + message.message + " " + message.platform + "\n");
                }
                EditorApplication.EnterPlaymode();
            }
            catch (System.Exception error)
            {
                File.AppendAllText(Path.Combine(folder, "shaders.txt"), error + "\n");
                EditorApplication.Exit(1);
            }
        }
    }
}
