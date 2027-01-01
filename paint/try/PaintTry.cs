// Paints homes by itself and keeps pictures of it. Only .github/workflows/paint.yml puts it into the app, never a real build.
using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    public sealed class PaintTry : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private string _folder = "";
        private int _number, _errors;
        private GameApp _app = null!;
        private AppScreens _screens = null!;
        private VisualElement _root = null!;
#if UNITY_EDITOR
        private RenderTexture _target = null!;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin() => DontDestroyOnLoad(new GameObject("try", typeof(PaintTry)));

        private void Log(string text) => File.AppendAllText(Path.Combine(_folder, "try.txt"), Time.realtimeSinceStartup.ToString("0.00") + " " + text + "\n");
        private static object? Get(object of, string name) => of.GetType().GetField(name, All)!.GetValue(of);
        private static void Set(object of, string name, object? value) => of.GetType().GetField(name, All)!.SetValue(of, value);

        private void Awake()
        {
#if UNITY_EDITOR
            _folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Try"));
#else
            _folder = Application.persistentDataPath;
#endif
            File.WriteAllText(Path.Combine(_folder, "try.txt"), "");
            Application.logMessageReceived += (text, trace, kind) => { if (kind != LogType.Log && _errors++ < 12) Log(kind + ": " + text + "\n" + trace); };
            StartCoroutine(Guard(Play()));
        }

        private IEnumerator Guard(IEnumerator play)
        {
            while (true)
            {
                object? now;
                try
                {
                    if (!play.MoveNext()) break;
                    now = play.Current;
                }
                catch (Exception error)
                {
                    Log("FAILED " + error);
                    break;
                }
                yield return now;
            }
            Log("DONE");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);
#endif
        }

#if UNITY_EDITOR
        private static void Panels(string name, params object[] with) => typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility").GetMethod(name, All)!.Invoke(null, with);
#endif

        private IEnumerator Shoot(string name)
        {
            yield return null;
            string file = (_number++).ToString("00") + "-" + name;
            Log("picture " + file);
#if UNITY_EDITOR
            Panels("RepaintPanels", true);
            Panels("RenderOffscreenPanels");
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = _target;
            var picture = new Texture2D(_target.width, _target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            RenderTexture.active = before;
            MethodInfo encode = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")!.GetMethods().First(method => method.Name == "EncodeToJPG" && method.GetParameters().Length == 2);
            File.WriteAllBytes(Path.Combine(_folder, file + ".jpg"), (byte[])encode.Invoke(null, new object[] { picture, 82 })!);
            Destroy(picture);
#else
            // The script around the simulator takes the picture and says so.
            string done = Path.Combine(_folder, "shot.done");
            File.Delete(done);
            File.WriteAllText(Path.Combine(_folder, "shot.txt"), file);
            float from = Time.realtimeSinceStartup;
            while (!File.Exists(done) && Time.realtimeSinceStartup - from < 45) yield return null;
#endif
        }

        private IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private IEnumerator Open(string page, string label)
        {
            _screens.Show(page);
            Set(_app, "_stale", true);
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shoot(label);
        }

        private IEnumerator Measure(string name, float seconds)
        {
            int frames = 0;
            float from = Time.realtimeSinceStartup, worst = 0;
            while (Time.realtimeSinceStartup - from < seconds)
            {
                yield return null;
                frames++;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }
            Log(name + ": " + (frames / (Time.realtimeSinceStartup - from)).ToString("0.0") + " frames a second, slowest " + (worst * 1000).ToString("0") + " ms, memory " + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20) + " MB, painted " + Resources.FindObjectsOfTypeAll<RenderTexture>().Count(one => one.name.Contains("#")));
        }

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(2);
            _app = FindFirstObjectByType<GameApp>();
            Log(SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height + " " + QualitySettings.activeColorSpace);
            var session = (GameSession)Get(_app, "_session")!;
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            Set(_app, "_stale", true);
            yield return Frames(10);
            _screens = (AppScreens)Get(_app, "_screens")!;
            _root = (VisualElement)Get(_app, "_root")!;

            // The place with the most villas, mansions and estates. Every second home there is painted, and the player owns them all.
            var world = (GameWorld)typeof(LocalGameService).GetProperty("World", All)!.GetValue(session.Game);
            Estate estate = world.Estate;
            MapSettings map = estate.Map;
            bool Fits(Holding lot, params string[] ids) => lot.Building >= 0 && ids.Contains(map.Buildings[lot.Building].Id);
            List<Holding> In(int town) => estate.Lots.In(town).Select(lot => estate.Of(lot)).ToList();
            int best = Enumerable.Range(0, map.Neighborhoods.Count).OrderByDescending(town => In(town).Count(lot => Fits(lot, "villa", "mansion", "estate"))).First();
            int plain = Enumerable.Range(0, map.Neighborhoods.Count).OrderByDescending(town => In(town).Count(lot => Fits(lot, "house", "cottage", "townhouse"))).First();
            Holding? villa = null, house = null;
            foreach (int town in new[] { best, plain })
            {
                int number = 0;
                foreach (Holding found in In(town))
                {
                    if (!Fits(found, "villa", "mansion", "estate", "house", "cottage", "townhouse", "ranch_house")) continue;
                    var lot = (Holding)typeof(Estate).GetMethod("Keep", All)!.Invoke(estate, new object[] { found })!;
                    if (lot.Owner == null) lot.Owner = world.Player;
                    if (number++ % 2 == 0) lot.Paint = new HomePaint(1 + number % map.Paints.Walls.Count, 1 + number % map.Paints.Roofs.Count, 1 + number % map.Paints.Doors.Count);
                    if (lot.Style > 0) villa ??= lot;
                    if (Fits(lot, "house")) house ??= lot;
                }
                Log("town " + town + ": " + number + " homes");
            }
            object screens = Get(_screens, "_estate")!;
            foreach (int town in new[] { plain, best })
            {
                yield return Open("townmap:" + town, "map-" + town);
                yield return new WaitForSecondsRealtime(4);
                yield return Measure("resting", 3);
                for (int i = 0; i < 4; i++)
                {
                    Set(screens, "_turn", ((int)Get(screens, "_turn")! + 1) % 4);
                    Set(_app, "_stale", true);
                    yield return Measure("turning " + i, 2.5f);
                    yield return Shoot("turned-" + town + "-" + (i + 1));
                }
            }
            foreach (Holding lot in new[] { villa!, house! })
            {
                yield return Open("lot:" + lot.Lot, "page-" + lot.Lot);
                yield return Open("paint:" + lot.Lot, "paint-" + lot.Lot);
                for (int i = 1; i < 4; i++)
                {
                    Set(screens, "_paint", new HomePaint(5 * i, 3 * i, 4 * i));
                    Set(_app, "_stale", true);
                    yield return new WaitForSecondsRealtime(1);
                    yield return Shoot("choice-" + lot.Lot + "-" + i);
                }
            }

            // Someone who tries many colors: old ones must go, and the one on the page must stay.
            for (int i = 0; i < 90; i++)
            {
                Set(screens, "_paint", new HomePaint(1 + i % 20, 1 + i / 20, 1));
                Set(_app, "_stale", true);
                yield return new WaitForSecondsRealtime(0.3f);
            }
            yield return Measure("after 90 colors", 2);
            yield return Shoot("last");
        }
    }
}
// Fourth try, with the styles and better brick: 2026-12-31
// Tried once more on the version joined with 0.36.0.
