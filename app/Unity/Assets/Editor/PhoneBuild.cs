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
                PreparePlugins();
                PreparePictures();
                PrepareSounds();
                CopyData();
                MakeScene();
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { Scene },
                    locationPathName = output,
                    target = BuildTarget.iOS,
                    options = BuildOptions.StrictMode,
                    extraScriptingDefines = Argument("-ownerMenu") == "true" ? new[] { "TYCOON_ADMIN_TOOLS" } : new string[0],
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
            PreparePictures();
            PrepareSounds();
            CopyData();
            MakeScene();
        }

        private static void ApplySettings(string bundleId, string version, string buildNumber)
        {
            PlayerSettings.companyName = "Justin Miller";
            PlayerSettings.productName = "Bricks and Tickers"; // Names files. The home screen shows "Bricks & Tickers", see iphone.yml.
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundleId);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.iOS.buildNumber = buildNumber;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.appleEnableAutomaticSigning = false;

            // The time, the signal and the battery stay visible, in white because the game is dark.
            PlayerSettings.statusBarHidden = false;
            PlayerSettings.iOS.statusBarStyle = iOSStatusBarStyle.LightContent;

            // The app itself keeps the phone upright, except for a full-screen chart.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Low);
        }

        private static void PreparePlugins()
        {
            PreparePlugin("Assets/Plugins/iOS/TycoonCloud.mm");
            PreparePlugin("Assets/Plugins/iOS/TycoonPhone.mm");
            PreparePlugin("Assets/Plugins/iOS/TycoonNotes.mm", "UserNotifications;");
            PreparePlugin("Assets/Plugins/iOS/TycoonWidget.mm", "Security;");
        }

        /// <param name="frameworks">Parts of iOS the plugin uses that Unity does not link by itself.</param>
        private static void PreparePlugin(string path, string frameworks = "")
        {
            if (!(AssetImporter.GetAtPath(path) is PluginImporter plugin)) throw new BuildFailedException(path + " is missing.");
            plugin.SetCompatibleWithAnyPlatform(false);
            plugin.SetCompatibleWithPlatform(BuildTarget.iOS, true);
            plugin.SetPlatformData(BuildTarget.iOS, "CompileFlags", "-fobjc-arc");
            plugin.SetPlatformData(BuildTarget.iOS, "FrameworkDependencies", frameworks);
            plugin.SaveAndReimport();
        }

        /// <summary>Unity would squeeze pictures into sizes that are powers of two, which blurs and bends them.</summary>
        private static void PreparePictures()
        {
            string[] pictures = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Art" });
            if (pictures.Length == 0) throw new BuildFailedException("The pictures are missing.");
            foreach (string id in pictures)
            {
                var picture = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(id));
                picture.textureType = TextureImporterType.GUI;
                picture.npotScale = TextureImporterNPOTScale.None;
                picture.maxTextureSize = 4096; // The skyscrapers are a little higher than 2048.
                picture.alphaIsTransparency = true;
                picture.mipmapEnabled = true; // Shown at several sizes, all smaller than the picture.
                picture.wrapMode = TextureWrapMode.Clamp;
                picture.textureCompression = TextureImporterCompression.CompressedHQ;
                if (picture.assetPath.StartsWith("Assets/Resources/Art/photo/", StringComparison.Ordinal))
                {
                    // There are some 250 street photos, shown about as large as they are. This makes each a quarter of the usual size.
                    picture.mipmapEnabled = false;
                    picture.alphaSource = TextureImporterAlphaSource.None;
                    Squeeze(picture, 2048, TextureImporterFormat.ASTC_8x8);
                }

                // Some 900 pictures of the city from its other sides, for the map that turns. Less than half of the usual size.
                else if (picture.assetPath.StartsWith("Assets/Resources/Art/city", StringComparison.Ordinal) && !picture.assetPath.StartsWith("Assets/Resources/Art/city/", StringComparison.Ordinal))
                    Squeeze(picture, 4096, TextureImporterFormat.ASTC_6x6);

                // Lights, snow and leaves lie over the buildings. They are soft, so they can be squeezed the most.
                else if (Array.Exists(new[] { "lights", "snow", "leaves" }, coat => picture.assetPath.StartsWith("Assets/Resources/Art/" + coat, StringComparison.Ordinal))) Squeeze(picture, 4096, TextureImporterFormat.ASTC_8x8);
                picture.SaveAndReimport();
            }
        }

        /// <summary>Short sounds wait ready in the memory, long ones are read while they play.</summary>
        private static void PrepareSounds()
        {
            string[] sounds = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Sound" });
            if (sounds.Length == 0) throw new BuildFailedException("The sounds are missing.");
            foreach (string id in sounds)
            {
                var sound = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(id));
                AudioImporterSampleSettings settings = sound.defaultSampleSettings;
                string name = Path.GetFileNameWithoutExtension(sound.assetPath);
                settings.loadType = name == "order" ? AudioClipLoadType.DecompressOnLoad : name.StartsWith("city", StringComparison.Ordinal) ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.5f;
                sound.defaultSampleSettings = settings;
                sound.SaveAndReimport();
            }
        }

        private static void Squeeze(TextureImporter picture, int most, TextureImporterFormat format)
        {
            TextureImporterPlatformSettings phone = picture.GetPlatformTextureSettings("iPhone");
            phone.overridden = true;
            phone.maxTextureSize = most;
            phone.format = format;
            phone.compressionQuality = 100;
            picture.SetPlatformTextureSettings(phone);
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
            File.Copy(Path.Combine(repository, "tests", "Tycoon.Tests", "golden", "modern-5-years.json"), Path.Combine(bundled, "self-test.json"));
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
