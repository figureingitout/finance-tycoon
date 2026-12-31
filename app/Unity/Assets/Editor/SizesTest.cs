using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Tycoon.App.Editor
{
    internal sealed class SizesPost : AssetPostprocessor
    {
        private void OnPostprocessTexture(Texture2D picture)
        {
            if (!assetPath.StartsWith("Assets/Try/post", StringComparison.Ordinal)) return;
            Debug.Log("SIZES before " + assetPath + " " + picture.format + " mips " + picture.mipmapCount);
            var watch = Stopwatch.StartNew();
            EditorUtility.CompressTexture(picture, assetPath.StartsWith("Assets/Try/post8", StringComparison.Ordinal) ? TextureFormat.ASTC_8x8 : TextureFormat.ASTC_6x6, 100);
            Debug.Log("SIZES after " + assetPath + " " + picture.format + " mips " + picture.mipmapCount + " ms " + watch.ElapsedMilliseconds);
        }
    }

    public static class SizesTest
    {
        public static void Run()
        {
            try
            {
                Debug.Log("SIZES target " + EditorUserBuildSettings.activeBuildTarget + " graphics " + SystemInfo.graphicsDeviceType);
                foreach (string id in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Try" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(id);
                    bool post = path.Contains("/post");
                    var picture = (TextureImporter)AssetImporter.GetAtPath(path);
                    picture.textureType = path.Contains("/type") ? TextureImporterType.Default : TextureImporterType.GUI;
                    picture.npotScale = TextureImporterNPOTScale.None;
                    picture.maxTextureSize = 4096;
                    picture.alphaIsTransparency = true;
                    picture.mipmapEnabled = true;
                    picture.wrapMode = TextureWrapMode.Clamp;
                    picture.textureCompression = post ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                    if (!post)
                    {
                        TextureImporterPlatformSettings phone = picture.GetPlatformTextureSettings("iPhone");
                        phone.overridden = true;
                        phone.maxTextureSize = 4096;
                        phone.format = TextureImporterFormat.ASTC_6x6;
                        phone.compressionQuality = 100;
                        picture.SetPlatformTextureSettings(phone);
                    }

                    picture.SaveAndReimport();
                    Tell(path);
                }

                var files = new[] { "Assets/Try/post/skyscraper_tall-1.png", "Assets/Try/post/home-studio.png", "Assets/Try/post8/skyscraper_tall-0.png" };
                foreach (string path in files) Compare(path);
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static void Tell(string path)
        {
            var one = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Debug.Log("SIZES " + path + " " + one.width + "x" + one.height + " " + one.format + " mips " + one.mipmapCount + " memory " + UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(one) + " file " + new FileInfo(AssetDatabase.GetTextMetaFilePathFromAssetPath(path)).Length + " readable " + one.isReadable);
        }

        private static void Compare(string path)
        {
            try
            {
                var original = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                original.LoadImage(File.ReadAllBytes(path));
                var squeezed = new Texture2D(original.width, original.height, TextureFormat.RGBA32, true);
                squeezed.SetPixels32(original.GetPixels32());
                squeezed.Apply(true);
                EditorUtility.CompressTexture(squeezed, TextureFormat.ASTC_6x6, 100);
                Debug.Log("SIZES loose " + path + " " + squeezed.format + " mips " + squeezed.mipmapCount + " bytes " + squeezed.GetRawTextureData().Length);
                for (int mip = 0; mip < Math.Min(5, squeezed.mipmapCount); mip++)
                {
                    Color32[] a = original.GetPixels32(mip), b = squeezed.GetPixels32(mip);
                    double sum = 0;
                    for (int i = 0; i < a.Length; i++)
                    {
                        double x = (a[i].r * a[i].a - b[i].r * b[i].a) / 255.0, y = (a[i].g * a[i].a - b[i].g * b[i].a) / 255.0, z = (a[i].b * a[i].a - b[i].b * b[i].a) / 255.0;
                        sum += x * x + y * y + z * z;
                    }

                    Debug.Log("SIZES loose " + path + " mip " + mip + " pixels " + a.Length + " psnr " + 10 * Math.Log10(255.0 * 255.0 / Math.Max(1e-9, sum / (3.0 * a.Length))));
                }
            }
            catch (Exception error)
            {
                Debug.Log("SIZES compare failed " + path + " " + error.Message);
            }
        }
    }
}
