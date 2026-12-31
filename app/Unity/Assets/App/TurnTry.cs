#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    public sealed class TurnTry : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private string _folder = "";
        private RenderTexture _target = null!;
        private int _number;
        private MapView? _map;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            if (!Application.isBatchMode) return;
            var holder = new GameObject("try");
            DontDestroyOnLoad(holder);
            holder.AddComponent<TurnTry>();
        }

        private void Log(string text) => File.AppendAllText(Path.Combine(_folder, "log.txt"), Time.realtimeSinceStartup.ToString("0") + " " + text + "\n");

        private static object? Get(object of, string name) => of.GetType().GetField(name, All)!.GetValue(of);
        private static void Set(object of, string name, object? value) => of.GetType().GetField(name, All)!.SetValue(of, value);

        private void Awake()
        {
            _folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Try"));
            Application.logMessageReceived += (text, trace, kind) => { if (kind != LogType.Log) Log(kind + ": " + text + "\n" + trace); };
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
            UnityEditor.EditorApplication.Exit(0);
        }

        private static void Panels(string name, params object[] with) => typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility").GetMethod(name, All)!.Invoke(null, with);

        private void Shoot(string name)
        {
            Panels("RepaintPanels", true);
            Panels("RenderOffscreenPanels");
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = _target;
            var picture = new Texture2D(_target.width, _target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            RenderTexture.active = before;
            File.WriteAllBytes(Path.Combine(_folder, (_number++).ToString("000") + "-" + name + ".png"), (byte[])Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")!.GetMethod("EncodeToPNG")!.Invoke(null, new object[] { picture })!);
            Destroy(picture);
        }

        private void Send<T>(TouchPhase phase, int finger, Vector2 at) where T : PointerEventBase<T>, new()
        {
            var touch = new Touch { fingerId = finger, phase = phase, position = _map!.LocalToWorld(at), tapCount = 1, pressure = 1, maximumPossiblePressure = 1 };
            using T sent = PointerEventBase<T>.GetPooled(touch);
            sent.target = _map;
            _map.SendEvent(sent);
        }

        private string State() => "turn " + ((MapScene)Get(_map!, "_scene")!).Turn + " angle " + Get(_map!, "_angle") + " rest " + Get(_map!, "_rest") + " turns " + Get(_map!, "_turns") + " told " + Get(_map!, "_told")
            + " zoom " + Get(_map!, "_zoom") + " center " + Get(_map!, "_center") + " middle " + Get(_map!, "_middle");

        private IEnumerator Play()
        {
            for (int i = 0; i < 5; i++) yield return null;
            GameApp app = FindFirstObjectByType<GameApp>();
            _target = new RenderTexture(804, 1748, 24, RenderTextureFormat.ARGB32);
            ((PanelSettings)Get(app, "_panel")!).targetTexture = _target;
            Log("app " + app + " " + SystemInfo.graphicsDeviceType);
            for (int i = 0; i < 5; i++) yield return null;
            Shoot("start");
            var session = (GameSession)Get(app, "_session")!;
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            Set(app, "_stale", true);
            for (int i = 0; i < 20; i++) yield return null;
            Shoot("home");
            var screens = (AppScreens)Get(app, "_screens")!;
            screens.Show("townmap:0");
            Set(app, "_stale", true);
            for (int i = 0; i < 10; i++) yield return null;
            var root = (VisualElement)Get(app, "_root")!;
            _map = root.Query<MapView>().ToList().FirstOrDefault(map => map.layout.height > 300);
            Log("at " + Time.realtimeSinceStartup);
            Log("map " + _map + " " + _map?.layout);
            Shoot("map");
            float from = Time.realtimeSinceStartup;
            var ways = (TurningMap?[])Get(_map!, "_ways")!;
            while (ways.Count(way => way != null) < 2 && Time.realtimeSinceStartup - from < 60) yield return null;
            Log("ready after " + (Time.realtimeSinceStartup - from) + " s, " + ways.Count(way => way != null) + " ways");

            // Two fingers twist to the left, 3 degrees a frame, rest, and let go at 55 degrees.
            Vector2 middle = _map!.layout.size / 2 + new Vector2(20, 30);
            Vector2 At(float degrees, float side) => middle + new Vector2(Mathf.Cos(-degrees * Mathf.Deg2Rad), Mathf.Sin(-degrees * Mathf.Deg2Rad)) * 110 * side;
            Send<PointerDownEvent>(TouchPhase.Began, 0, At(20, 1));
            Send<PointerDownEvent>(TouchPhase.Began, 1, At(20, -1));
            yield return null;
            for (int degrees = 0; degrees <= 55; degrees += 6)
            {
                Send<PointerMoveEvent>(TouchPhase.Moved, 0, At(20 + degrees, 1));
                Send<PointerMoveEvent>(TouchPhase.Moved, 1, At(20 + degrees, -1));
                yield return null;
                if (degrees % 18 == 0) Shoot("twist-" + degrees);
                Log("twist " + degrees + " " + State());
            }
            yield return new WaitForSecondsRealtime(0.2f);
            Send<PointerUpEvent>(TouchPhase.Ended, 0, At(75, 1));
            Send<PointerUpEvent>(TouchPhase.Ended, 1, At(75, -1));
            for (int i = 0; i < 22; i++)
            {
                yield return null;
                if (i > 5 && i < 16 || i == 21) Shoot("glide-" + i);
                Log("glide " + i + " " + State());
            }
            Log("page turn " + Get(Get(screens, "_estate") ?? screens, "_turn"));

            // How long one moment takes to work out and to draw, on this slow machine.
            var watch = Stopwatch.StartNew();

            // The round button, to the right.
            var scene = (MapScene)Get(_map, "_scene")!;
            ((Action<PageButton>)Get(_map, "_tapped")!)(scene.TurnRight!);
            for (int i = 0; i < 24; i++)
            {
                yield return null;
                if (i % 6 == 0) Shoot("button-" + i);
                Log("button " + i + " " + State());
            }
            Log("24 frames with pictures " + watch.ElapsedMilliseconds + " ms");

            // More than half way around in one go, with a pinch, then a quick look at a building.
            Send<PointerDownEvent>(TouchPhase.Began, 0, At(0, 1));
            Send<PointerDownEvent>(TouchPhase.Began, 1, At(0, -1));
            yield return null;
            for (int degrees = 0; degrees <= 200; degrees += 10)
            {
                Send<PointerMoveEvent>(TouchPhase.Moved, 0, At(-degrees, 1 + degrees / 250f));
                Send<PointerMoveEvent>(TouchPhase.Moved, 1, At(-degrees, -1 - degrees / 250f));
                yield return null;
                if (degrees % 40 == 0) Shoot("around-" + degrees);
                Log("around " + degrees + " " + State());
            }
            Send<PointerUpEvent>(TouchPhase.Ended, 1, At(-200, -1.8f));
            Send<PointerUpEvent>(TouchPhase.Ended, 0, At(-200, 1.8f));
            for (int i = 0; i < 25; i++) yield return null;
            Log("after around " + State());
            Shoot("around-done");
            Send<PointerDownEvent>(TouchPhase.Began, 0, middle);
            Send<PointerUpEvent>(TouchPhase.Ended, 0, middle);
            for (int i = 0; i < 15; i++) yield return null;
            Log("after tap " + State());
            Shoot("tapped");

            // Without movement.
            ((DeviceSettings)Get(app, "_settings")!).Movement = false;
            Set(app, "_stale", true);
            for (int i = 0; i < 5; i++) yield return null;
            scene = (MapScene)Get(_map, "_scene")!;
            ((Action<PageButton>)Get(_map, "_tapped")!)(scene.TurnLeft!);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                if (i % 3 == 0) Shoot("calm-" + i);
                Log("calm " + i + " " + State() + " " + Get(_map, "_calm"));
            }
            Log("DONE");
        }
    }
}
#endif
