// Opens ranch country by itself and keeps pictures of it. Only .github/workflows/ranch-try.yml puts it into the app, never a real build.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    public sealed class RanchTry : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private string _folder = "";
        private int _number, _errors;
        private GameApp _app = null!;
        private AppScreens _screens = null!;
        private VisualElement _root = null!;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin() => DontDestroyOnLoad(new GameObject("try", typeof(RanchTry)));

        private void Log(string text) => File.AppendAllText(Path.Combine(_folder, "try.txt"), Time.realtimeSinceStartup.ToString("0.00") + " " + text + "\n");
        private static object? Get(object of, string name) => of.GetType().GetField(name, All)!.GetValue(of);
        private static void Set(object of, string name, object? value) => of.GetType().GetField(name, All)!.SetValue(of, value);

        private void Awake()
        {
            _folder = Application.persistentDataPath;
            File.WriteAllText(Path.Combine(_folder, "try.txt"), "");
            Application.logMessageReceived += (text, trace, kind) => { if (kind != LogType.Log && _errors++ < 12) Log(kind + ": " + text + "\n" + trace); };
            StartCoroutine(Guard(Play()));
        }

        /// <summary>Runs all steps, also those inside of steps, so that a mistake anywhere ends up in the file.</summary>
        private IEnumerator Guard(IEnumerator play)
        {
            var steps = new Stack<IEnumerator>();
            steps.Push(play);
            while (steps.Count > 0)
            {
                object? now = null;
                try
                {
                    if (!steps.Peek().MoveNext()) { steps.Pop(); continue; }
                    now = steps.Peek().Current;
                }
                catch (Exception error)
                {
                    Log("FAILED " + error);
                    break;
                }
                if (now is IEnumerator inner && !(now is CustomYieldInstruction)) steps.Push(inner);
                else yield return now;
            }
            Log("DONE");
        }

        private IEnumerator Shoot(string name)
        {
            yield return null;
            string file = (_number++).ToString("00") + "-" + name, done = Path.Combine(_folder, "shot.done");
            Log("picture " + file);
            File.Delete(done);
            File.WriteAllText(Path.Combine(_folder, "shot.txt"), file);
            float from = Time.realtimeSinceStartup;
            while (!File.Exists(done) && Time.realtimeSinceStartup - from < 45) yield return null;
        }

        private IEnumerator Open(string page)
        {
            _screens.Show(page);
            Set(_app, "_stale", true);
            yield return new WaitForSecondsRealtime(3);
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
            RoamingView? roaming = _root.Query<RoamingView>().ToList().FirstOrDefault(view => Get(view, "_movers") != null);
            int animals = roaming == null ? 0 : ((List<MapMover>)Get(roaming, "_now")!).Count;
            string looks = roaming == null ? "" : string.Join(" ", ((List<MapMover>)Get(roaming, "_now")!).Select(mover => mover.Sheet).Distinct());
            Log(name + ": " + (frames / (Time.realtimeSinceStartup - from)).ToString("0.0") + " frames a second, slowest " + (worst * 1000).ToString("0") + " ms, " + animals + " animals " + looks + ", memory " + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20) + " MB");
        }

        private static T Wait<T>(ValueTask<T> task) => task.GetAwaiter().GetResult();

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(2);
            _app = FindFirstObjectByType<GameApp>();
            Log(SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height);
            var session = (GameSession)Get(_app, "_session")!;
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            Set(_app, "_stale", true);
            yield return new WaitForSecondsRealtime(3);
            SameNumbers.Write(session.Pack, Log);
            _screens = (AppScreens)Get(_app, "_screens")!;
            _root = (VisualElement)Get(_app, "_root")!;
            LocalGameService game = session.Game!;
            CountryView country = Wait(game.GetCountryAsync());
            foreach (string state in new[] { "TX", "KY", "AZ", "MT" })
            {
                CityQuote? city = country.Cities.Find(item => item.StateId == state);
                if (city == null) continue;
                int outside = Wait(game.GetCityAsync(city.Index))!.Outside!.Index;
                yield return Open("townmap:" + outside);
                for (int i = 0; i < 3; i++)
                {
                    yield return Shoot(state + "-map-" + i);
                    yield return new WaitForSecondsRealtime(1.5f);
                }
                yield return Measure(state + " map", 5);
                if (state != "TX") continue;
                yield return Open("town:" + outside);
                yield return Shoot("TX-town");
                yield return Measure("TX town", 4);
                yield return Open("city:" + city.Index);
                yield return Shoot("TX-city");
                yield return Measure("a city, nothing roams", 4);
                yield return Open("ranches");
                yield return Shoot("ranches");
            }
            Log("self-test: " + typeof(GameApp).GetMethod("SelfTest", All)!.Invoke(_app, null));
        }
    }
}
