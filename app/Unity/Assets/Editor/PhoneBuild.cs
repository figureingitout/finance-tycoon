using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Tycoon.App.Editor
{
    /// <summary>Makes the iPhone project or the Android app, whichever Unity was started for. All settings live here in code, so there is nothing to click in the editor.</summary>
    public static class PhoneBuild
    {
        private const string Scene = "Assets/Main.unity";

        /// <summary>Called by the build workflow. Exits with an error code if anything fails.</summary>
        public static void Run()
        {
            try
            {
                string output = Argument("-customBuildPath");
                ApplySettings(Argument("-buildVersion"));
                if (ForAndroid) ApplyAndroidSettings(Argument("-bundleId"), int.Parse(Argument("-buildNumber")));
                else
                {
                    ApplyAppleSettings(Argument("-bundleId"), Argument("-buildNumber"));
                    PreparePlugins();
                }
                PreparePictures();
                PrepareSounds();
                CopyData();
                MakeScene();
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { Scene },
                    locationPathName = output,
                    target = ForAndroid ? BuildTarget.Android : BuildTarget.iOS,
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

        private static bool ForAndroid => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;

        /// <summary>Prepares the project to run with the Play button.</summary>
        [MenuItem("Tycoon/Prepare for Play")]
        public static void Prepare()
        {
            PreparePictures();
            PrepareSounds();
            CopyData();
            MakeScene();
        }

        private static void ApplySettings(string version)
        {
            PlayerSettings.companyName = "Justin Miller";
            PlayerSettings.productName = "Bricks and Tickers"; // Names files. The home screen shows "Bricks & Tickers", see iphone.yml.
            PlayerSettings.bundleVersion = version;

            // The app itself keeps the phone upright, except for a full-screen chart.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SetManagedStrippingLevel(ForAndroid ? NamedBuildTarget.Android : NamedBuildTarget.iOS, ManagedStrippingLevel.Low);
        }

        private static void ApplyAppleSettings(string bundleId, string buildNumber)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundleId);
            PlayerSettings.iOS.buildNumber = buildNumber;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.appleEnableAutomaticSigning = false;

            // The time, the signal and the battery stay visible, in white because the game is dark.
            PlayerSettings.statusBarHidden = false;
            PlayerSettings.iOS.statusBarStyle = iOSStatusBarStyle.LightContent;
        }

        private static void ApplyAndroidSettings(string bundleId, int buildNumber)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, bundleId);
            PlayerSettings.Android.bundleVersionCode = buildNumber; // Android only replaces an app by one with a higher number.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29; // Android 10, the first on which an app can put a file into Downloads without asking.
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

            // The game draws on the whole screen. Phone.java then shows the clock and the battery over it, and says what they cover.
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.Android.predictiveBackSupport = false; // With it, Unity would not hear of the back button.
            PlayerSettings.Android.optimizedFramePacing = false; // The game itself decides how often the screen is drawn, see Frames.
            EditorUserBuildSettings.buildAppBundle = false;

            // Signed with the same key every time, or Android refuses to update the app. Without a key Unity makes one up, for trials only.
            string key = Argument("-keyFile"), password = Argument("-keyPassword");
            PlayerSettings.Android.useCustomKeystore = key != "none";
            if (key == "none") return;
            PlayerSettings.Android.keystoreName = Path.GetFullPath(Path.Combine(Application.dataPath, "..", key));
            PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasPass = password;
            PlayerSettings.Android.keyaliasName = "bricks";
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
                picture.maxTextureSize = 8192; // The skyscrapers are a little higher than 4096.
                picture.alphaIsTransparency = true;
                picture.mipmapEnabled = true; // Shown at several sizes, all smaller than the picture.
                picture.wrapMode = TextureWrapMode.Clamp;
                picture.textureCompression = TextureImporterCompression.Uncompressed; // SoftEdges makes them smaller. Unity itself would not.
                if (picture.assetPath.StartsWith("Assets/Resources/Art/photo/", StringComparison.Ordinal))
                {
                    // There are some 250 street photos, shown about as large as they are. This makes each a quarter of the usual size.
                    picture.mipmapEnabled = false;
                    picture.alphaSource = TextureImporterAlphaSource.None;
                    TextureImporterPlatformSettings phone = picture.GetPlatformTextureSettings(ForAndroid ? "Android" : "iPhone");
                    phone.overridden = true;
                    phone.maxTextureSize = 2048;
                    phone.format = TextureImporterFormat.ASTC_8x8;
                    phone.compressionQuality = 100;
                    picture.SetPlatformTextureSettings(phone);
                }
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

    /// <summary>Gives the Android app its name and its icon, which Unity only takes as settings made by hand.</summary>
    internal sealed class AndroidLooks : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string unityLibrary)
        {
            string launcher = Path.Combine(unityLibrary, "..", "launcher", "src", "main"), manifest = Path.Combine(launcher, "AndroidManifest.xml");
            string text = File.ReadAllText(manifest);
            foreach ((string name, string value) in new[] { ("label", "@string/bricks_name"), ("icon", "@mipmap/bricks_icon") })
            {
                var place = new Regex("android:" + name + "=\"[^\"]*\"");
                if (!place.IsMatch(text)) throw new BuildFailedException("The app's " + name + " is not in " + manifest + ":\n" + text);
                text = place.Replace(text, "android:" + name + "=\"" + value + "\"");
            }
            File.WriteAllText(manifest, Regex.Replace(text, "android:roundIcon=\"[^\"]*\"", ""));

            string made = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "android", "res"));
            foreach (string file in Directory.GetFiles(made, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(launcher, "res", Path.GetRelativePath(made, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, true);
            }
        }
    }
}
