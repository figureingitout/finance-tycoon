using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Tycoon.App.Editor
{
    /// <summary>Makes the iPhone project. All settings live here in code, so there is nothing to click in the editor.</summary>
    public static class PhoneBuild
    {
        private const string Scene = "Assets/Main.unity";

        /// <summary>Called by the build workflow. Exits with an error code if anything fails.</summary>
        public static void Run()
        {
            try
            {
                string output = Argument("-customBuildPath");
                ApplySettings(Argument("-bundleId"), Argument("-buildVersion"), Argument("-buildNumber"));
                PreparePlugin();
                CopyData();
                MakeScene();
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { Scene },
                    locationPathName = output,
                    target = BuildTarget.iOS,
                    options = BuildOptions.StrictMode,
                });
                Debug.Log("Build " + report.summary.result + " with " + report.summary.totalErrors + " errors.");
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Prepares the project to run with the Play button.</summary>
        [MenuItem("Tycoon/Prepare for Play")]
        public static void Prepare()
        {
            CopyData();
            MakeScene();
        }

        private static void ApplySettings(string bundleId, string version, string buildNumber)
        {
            PlayerSettings.companyName = "Justin Miller";
            PlayerSettings.productName = "Finance Tycoon";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundleId);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.iOS.buildNumber = buildNumber;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.appleEnableAutomaticSigning = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Low);
        }

        private static void PreparePlugin()
        {
            const string path = "Assets/Plugins/iOS/TycoonCloud.mm";
            if (!(AssetImporter.GetAtPath(path) is PluginImporter plugin)) throw new BuildFailedException(path + " is missing.");
            plugin.SetCompatibleWithAnyPlatform(false);
            plugin.SetCompatibleWithPlatform(BuildTarget.iOS, true);
            plugin.SetPlatformData(BuildTarget.iOS, "CompileFlags", "-fobjc-arc");
            plugin.SaveAndReimport();
        }

        /// <summary>Copies the era packs and the self-test replay into the app. The originals stay outside Unity.</summary>
        private static void CopyData()
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            string bundled = Application.streamingAssetsPath;
            if (Directory.Exists(bundled)) Directory.Delete(bundled, true);
            string content = Path.Combine(repository, "content");
            foreach (string file in Directory.GetFiles(content, "*.json", SearchOption.AllDirectories))
            {
                string target = Path.Combine(bundled, "content", Path.GetRelativePath(content, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            File.Copy(Path.Combine(repository, "tests", "Tycoon.Tests", "golden", "modern-20-years.json"), Path.Combine(bundled, "self-test.json"));
            AssetDatabase.Refresh();
        }

        private static void MakeScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, Scene)) throw new BuildFailedException("The scene could not be saved.");
        }

        private static string Argument(string name)
        {
            string[] all = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(all, name);
            if (at < 0 || at + 1 >= all.Length || all[at + 1].Length == 0) throw new BuildFailedException("The build needs " + name + ".");
            return all[at + 1];
        }
    }
}
