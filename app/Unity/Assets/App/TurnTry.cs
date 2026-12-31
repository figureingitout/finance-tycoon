using System;
using System.Collections;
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
        private string _file = "";
        private int _errors;
        private float _full = 255;
        private MapView _map = null!;
        private Label _label = null!;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin() => DontDestroyOnLoad(new GameObject("try", typeof(TurnTry)));

        private void Log(string text) => File.AppendAllText(_file, Time.realtimeSinceStartup.ToString("0.000") + " " + text + "\n");
        private static object? Get(object of, string name) => of.GetType().GetField(name, All)!.GetValue(of);
        private static void Set(object of, string name, object? value) => of.GetType().GetField(name, All)!.SetValue(of, value);

        private void Awake()
        {
            _file = Path.Combine(Application.persistentDataPath, "try.txt");
            File.WriteAllText(_file, "");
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
        }

        private void Send<T>(TouchPhase phase, int finger, Vector2 at) where T : PointerEventBase<T>, new()
        {
            var touch = new Touch { fingerId = finger, phase = phase, position = _map.LocalToWorld(at), tapCount = 1, pressure = 1, maximumPossiblePressure = 1 };
            using T sent = PointerEventBase<T>.GetPooled(touch);
            sent.target = _map;
            _map.SendEvent(sent);
        }

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(3);
            foreach (float value in new[] { 254.5f, 255f, 255.4f, 255.5f, _full + 0.5f })
            {
                try { Log(value + " as a byte is " + (byte)value); }
                catch (OverflowException) { Log(value + " as a byte is an overflow"); }
            }
            GameApp app = FindFirstObjectByType<GameApp>();
            Log(SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + " " + SystemInfo.graphicsDeviceVersion + " " + Screen.width + "x" + Screen.height + " threaded " + SystemInfo.graphicsMultiThreaded);
            var session = (GameSession)Get(app, "_session")!;
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            Set(app, "_stale", true);
            yield return new WaitForSecondsRealtime(4);
            var screens = (AppScreens)Get(app, "_screens")!;
            var root = (VisualElement)Get(app, "_root")!;
            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.style.position = Position.Absolute;
            _label.style.top = 60;
            _label.style.left = 150;
            _label.style.color = Color.white;
            _label.style.backgroundColor = Color.red;
            _label.style.fontSize = 22;
            foreach (int town in new[] { 0, 112 })
            {
                screens.Show("townmap:" + town);
                Set(app, "_stale", true);
                yield return new WaitForSecondsRealtime(3);
                _map = root.Query<MapView>().ToList().First(map => map.layout.height > 300);
                if (_label.parent == null) root.Add(_label);
                float from = Time.realtimeSinceStartup;
                var ways = (TurningMap?[])Get(_map, "_ways")!;
                while (ways.Count(way => way != null) < 2 && Time.realtimeSinceStartup - from < 20) yield return null;
                Log("map " + _map.layout + ", " + ways.Count(way => way != null) + " ways after " + (Time.realtimeSinceStartup - from));
                foreach (int trial in town == 0 ? new[] { 6 } : new[] { 6, 7, 0 })
                {
                    foreach (float zoom in new[] { 0.65f, 1.2f })
                    {
                        _map.SetTrial(trial);
                        Set(_map, "_zoom", zoom);
                        yield return new WaitForSecondsRealtime(0.5f);
                        yield return Twist("t" + trial + " z" + zoom);
                    }
                }
            }
        }

        private IEnumerator Twist(string name)
        {
            Vector2 middle = _map.layout.size / 2 + new Vector2(20, 30);
            Vector2 At(float degrees, float side) => middle + new Vector2(Mathf.Cos(-degrees * Mathf.Deg2Rad), Mathf.Sin(-degrees * Mathf.Deg2Rad)) * 110 * side;
            (MapView.Nulls, MapView.Painted) = (0, 0);
            Send<PointerDownEvent>(TouchPhase.Began, 0, At(0, 1));
            Send<PointerDownEvent>(TouchPhase.Began, 1, At(0, -1));
            float from = Time.realtimeSinceStartup, worst = 0;
            int frames = 0, most = 0, least = int.MaxValue;
            while (Time.realtimeSinceStartup - from < 4)
            {
                yield return null;
                float degrees = 80 * Mathf.Sin((Time.realtimeSinceStartup - from) * Mathf.PI / 4) + 12 * Mathf.Sin((Time.realtimeSinceStartup - from) * 5);
                Send<PointerMoveEvent>(TouchPhase.Moved, 0, At(degrees, 1));
                Send<PointerMoveEvent>(TouchPhase.Moved, 1, At(degrees, -1));
                frames++;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                int count = ((TurningMap?)Get(_map, "_way"))?.Count ?? 0;
                if (count > 0) (most, least) = (Math.Max(most, count), Math.Min(least, count));
                _label.text = name + " " + degrees.ToString("0") + " " + count;
            }
            float last = 80 * Mathf.Sin(Mathf.PI);
            Send<PointerUpEvent>(TouchPhase.Ended, 0, At(last, 1));
            Send<PointerUpEvent>(TouchPhase.Ended, 1, At(last, -1));
            Log(name + ": " + frames + " frames in 4 s, slowest " + (worst * 1000).ToString("0") + " ms, " + least + " to " + most + " pieces, painted " + MapView.Painted + ", missing pictures " + MapView.Nulls + ", angle " + Get(_map, "_angle"));
            float wait = Time.realtimeSinceStartup;
            while ((bool)Get(_map, "_turns")! && Time.realtimeSinceStartup - wait < 4) yield return null;
            _label.text = name + " rests";
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }
}
