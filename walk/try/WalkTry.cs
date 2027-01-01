// Plays a walk by itself and keeps pictures of it. Only .github/workflows/walk.yml puts it into the app, never a real build.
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
    public sealed class WalkTry : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private string _folder = "";
        private int _number, _errors;
        private GameApp _app = null!;
        private AppScreens _screens = null!;
        private VisualElement _root = null!;
        private WalkView _view = null!;
#if UNITY_EDITOR
        private RenderTexture _target = null!;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin() => DontDestroyOnLoad(new GameObject("try", typeof(WalkTry)));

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

        private void Send<T>(TouchPhase phase, int finger, Vector2 at) where T : PointerEventBase<T>, new()
        {
            var touch = new Touch { fingerId = finger, phase = phase, position = _view.LocalToWorld(at), tapCount = 1, pressure = 1, maximumPossiblePressure = 1 };
            using T sent = PointerEventBase<T>.GetPooled(touch);
            sent.target = _view;
            _view.SendEvent(sent);
        }

        private void Tap(Vector2 at)
        {
            Send<PointerDownEvent>(TouchPhase.Began, 0, at);
            Send<PointerUpEvent>(TouchPhase.Ended, 0, at);
        }

        private IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private Walk Now => (Walk)Get(_view, "_walk")!;

        private IEnumerator Open(string page)
        {
            _screens.Show(page);
            Set(_app, "_stale", true);
            yield return Frames(4);
            _view = _root.Query<WalkView>().ToList().First();
            float from = Time.realtimeSinceStartup;
            while (!(bool)Get(_view, "_isReady")! && Time.realtimeSinceStartup - from < 90) yield return null;
            Log(page + " ready after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s, " + _view.layout + ", " + _view.scaledPixelsPerPoint + " dots a point");
        }

        private IEnumerator Sight(string label)
        {
            _view = _root.Query<WalkView>().ToList().First();
            var scene = (WalkScene)Get(_view, "_scene")!;
            Set(Get(_screens, "_estate")!, "_sight", Enum.Parse(typeof(WalkSight), label));
            Set(_app, "_stale", true);
            yield return Frames(2);
        }

        private IEnumerator Measure(string name, float seconds)
        {
            int frames = 0;
            float from = Time.realtimeSinceStartup, worst = 0, when = 0;
            while (Time.realtimeSinceStartup - from < seconds)
            {
                yield return null;
                frames++;
                if (Time.unscaledDeltaTime > worst) (worst, when) = (Time.unscaledDeltaTime, Time.realtimeSinceStartup - from);
            }
            var picture = ((WalkPainter)Get(_view, "_painter")!).Picture!;
            Log(name + ": " + (frames / (Time.realtimeSinceStartup - from)).ToString("0.0") + " frames a second, slowest " + (worst * 1000).ToString("0") + " ms after " + when.ToString("0.0") + " s, " + picture.width + "x" + picture.height + ", memory " + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20) + " MB, at " + Now.Player.X.ToString("0.0") + ", " + Now.Player.Y.ToString("0.0"));
        }

        /// <summary>The screen never shows more than 60 pictures a second. This finds out how long one really takes.</summary>
        private void Cost(string name)
        {
            var painter = (WalkPainter)Get(_view, "_painter")!;
            var dot = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            float Paint(int times)
            {
                float from = Time.realtimeSinceStartup;
                for (int i = 0; i < times; i++) painter.Draw(Now, null);
                RenderTexture.active = painter.Picture;
                dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); // Waits until all of it is painted.
                RenderTexture.active = null;
                return (Time.realtimeSinceStartup - from) * 1000;
            }
            Paint(30);
            float few = Paint(5), many = Paint(45);
            Log(name + ": one picture takes " + ((many - few) / 40).ToString("0.00") + " ms");
            Destroy(dot);
        }

        /// <summary>Stands in the way of one of each kind of person, and looks at them.</summary>
        private IEnumerator Faces()
        {
            yield return Sight("Eyes");
            for (int i = 0; i < WalkPeople.Kinds; i++)
            {
                WalkCrowd.Person one = Now.Crowd.People[i];
                float angle = one.Angle + Mathf.PI;
                (Now.Player.X, Now.Player.Y, Now.Player.Angle) = (one.X + Mathf.Cos(one.Angle) * 3.2f, one.Y + Mathf.Sin(one.Angle) * 3.2f, angle);
                Set(Now, "_look", angle);
                Set(Now, "_lookGoal", angle);
                yield return Shoot("person-" + i);
            }
            yield return Measure("among people", 4);
            Cost("among people");
        }

        /// <summary>Goes into a home, two shops and an office, and out again.</summary>
        private IEnumerator Rooms()
        {
            var tapped = (Action<PageButton>)Get(_view, "_tapped")!;
            var town = ((WalkScene)Get(_view, "_scene")!).Town;
            var all = town.Lots.Where(WalkHomePlan.Has).ToList();
            foreach (LotQuote lot in all.Where(one => one.ForSale && one.Space == "homes").Take(1).Concat(all.Where(one => one.Space == "shops").Take(2)).Concat(all.Where(one => one.Space == "offices").Take(1)))
            {
                tapped(((WalkScene)Get(_view, "_scene")!).Tap(lot));
                yield return Frames(4);
                Set(Get(_screens, "_estate")!, "_inside", lot.Number);
                Set(_app, "_stale", true);
                float from = Time.realtimeSinceStartup;
                while (Now.Inside == null && Time.realtimeSinceStartup - from < 30) yield return null;
                Log("inside " + WalkHomePlan.Of(lot).Trade + " " + lot.Address + " after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s, " + (Now.Inside == null ? "nothing" : Now.Inside.Home.Wide + "x" + Now.Inside.Home.Deep));
                yield return new WaitForSecondsRealtime(1);
                foreach (string sight in new[] { "Behind", "Eyes", "Above" })
                {
                    yield return Sight(sight);
                    yield return Shoot("inside-" + sight.ToLowerInvariant());
                }
                yield return Sight("Behind");
                Now.PushAhead = 0.7f;
                yield return Measure("inside", 4);
                Cost("inside");
                Now.PushAhead = 0;
                yield return Shoot("inside-walked");
                Set(Get(_screens, "_estate")!, "_inside", -1);
                Set(_app, "_stale", true);
                yield return new WaitForSecondsRealtime(2);
                Log(Now.Inside == null ? "outside again" : "STILL INSIDE");
                yield return Shoot("outside-again");
            }
        }

        /// <summary>Puts a home style on a lot of its size, painted, and looks at it from across the street.</summary>
        private IEnumerator Styles()
        {
            yield return Open("walk:0");
            var models = (WalkModels)Get(_view, "_models")!;
            var painter = (WalkPainter)Get(_view, "_painter")!;
            foreach (string picture in new[] { "villa_tuscan-0", "villa_beach-0#d8c9a4,,7a2f2a", "mansion_victorian-0", "estate_castle-0", "house-1#2f4f3a,,c8a23c" })
            {
                WalkModel model = models.Get(picture.Split('#')[0]);
                int size = model.Deep > 20 ? 4 : model.Wide > 20 ? 2 : 1;
                LotQuote? lot = ((WalkScene)Get(_view, "_scene")!).Town.Lots.Find(one => one.Building.Length > 0 && one.Size == size);
                if (lot == null) { Log("no lot for " + picture); continue; }
                for (int row = 0; row < Now.Town.Rows; row++) for (int column = 0; column < WalkTown.Columns; column++) foreach (WalkThing thing in Now.Town.Things(column, row))
                {
                    if (thing.Lot?.Number != lot.Number) continue;
                    typeof(WalkThing).GetField("Model", All)!.SetValue(thing, model);
                    typeof(WalkThing).GetField("Paints", All)!.SetValue(thing, typeof(WalkThing).GetMethod("PaintsOf", All)!.Invoke(null, new object[] { picture, model }));
                    typeof(WalkTown).GetMethod("Furnish", All)!.Invoke(null, new object[] { thing });
                }
                painter.Prepare(Now.Town, 9999);
                yield return Sight("Eyes");
                Now.GoTo(lot);
                for (int i = 0; i < 9000 && Now.IsOnTheWay; i++) Now.Step(1 / 30f);
                for (int i = 0; i < 150; i++) Now.Step(1 / 30f);
                yield return Shoot("style-" + picture.Split('-')[0]);
            }
            yield return Measure("among styles", 4);
            Cost("among styles");
        }

        /// <summary>Goes into dealers. The game has none yet, so a shop is furnished as one.</summary>
        private IEnumerator Dealers()
        {
            var tapped = (Action<PageButton>)Get(_view, "_tapped")!;
            var town = ((WalkScene)Get(_view, "_scene")!).Town;
            int at = 0;
            foreach (LotQuote lot in town.Lots.Where(one => WalkHomePlan.Has(one) && one.Space == "shops").Take(2).ToList())
            {
                WalkHomePlan shop = WalkHomePlan.Of(lot), dealer = new WalkHomePlan(2, 0, lot.Number, true, at++ == 0 ? WalkTrade.Cars : WalkTrade.Bikes);
                string key = shop.Class + "," + shop.Bedrooms + "," + shop.Seed + "," + shop.IsHouse + "," + shop.Trade;
                double light = 0;
                float from = Time.realtimeSinceStartup;
                System.Threading.Tasks.Task<(WalkHome Home, WalkGlow Glow)> work = System.Threading.Tasks.Task.Run(() =>
                {
                    var home = new WalkHome(dealer);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var glow = new WalkGlow(home);
                    light = clock.Elapsed.TotalSeconds;
                    return (home, glow);
                });
                typeof(WalkView).GetField("_furnished", All)!.SetValue(_view, ((string Key, System.Threading.Tasks.Task<(WalkHome Home, WalkGlow Glow)> Work)?)(key, work));
                tapped(((WalkScene)Get(_view, "_scene")!).Tap(lot));
                yield return Frames(4);
                Set(Get(_screens, "_estate")!, "_inside", lot.Number);
                Set(_app, "_stale", true);
                while (Now.Inside == null && Time.realtimeSinceStartup - from < 30) yield return null;
                Log("inside " + dealer.Trade + " after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s, " + (Now.Inside == null ? "nothing" : Now.Inside.Home.Plan.Trade + " with " + Now.Inside.Rides.Count + " rides") + ", the light took " + light.ToString("0.00") + " s");
                yield return new WaitForSecondsRealtime(1);
                foreach (string sight in new[] { "Behind", "Eyes" })
                {
                    yield return Sight(sight);
                    yield return Shoot("dealer-" + sight.ToLowerInvariant());
                }
                yield return Measure("in a dealer", 4);
                Cost("in a dealer");
                Set(Get(_screens, "_estate")!, "_inside", -1);
                Set(_app, "_stale", true);
                yield return new WaitForSecondsRealtime(2);
                Log(Now.Inside == null ? "outside again" : "STILL INSIDE");
            }
        }

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(2);
            _app = FindFirstObjectByType<GameApp>();
#if UNITY_EDITOR
            typeof(WalkView).GetField("_sharp", All)!.SetValue(null, 1.2f); // This machine has no graphics chip and paints every dot itself.
            _target = new RenderTexture(804, 1748, 24, RenderTextureFormat.ARGB32);
            ((PanelSettings)Get(_app, "_panel")!).targetTexture = _target;
#endif
            Log(SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height + " " + QualitySettings.activeColorSpace);
            var session = (GameSession)Get(_app, "_session")!;
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
            Set(_app, "_stale", true);
            yield return Frames(10);
            _screens = (AppScreens)Get(_app, "_screens")!;
            _root = (VisualElement)Get(_app, "_root")!;
            Set(Get(_screens, "_estate")!, "_owned", new System.Collections.Generic.List<WalkOwned>
            {
                new WalkOwned("a", "Your supercar", WalkRideKind.Supercar, 0xb3401a), new WalkOwned("b", "Your motorcycle", WalkRideKind.Motorcycle, 0x2f4f3a), new WalkOwned("c", "Your sedan", WalkRideKind.Sedan, 0x1d3a5f), new WalkOwned("d", "Your classic", WalkRideKind.Classic, 0x8c1220),
            });
            _screens.Show("townmap:0");
            Set(_app, "_stale", true);
            yield return Frames(8);
            yield return Shoot("map");
            float play = Application.isEditor ? 1 : 6;
            foreach (int town in Application.isEditor ? new[] { 0 } : new[] { 5, 112 })
            {
                yield return Open("walk:" + town);
                foreach (string sight in Application.isEditor ? new[] { "Behind", "Above" } : new[] { "Behind", "Eyes", "Above" })
                {
                    yield return Sight(sight);
                    yield return Shoot(town + "-" + sight.ToLowerInvariant());
                }
                if (Application.isEditor) continue; // One picture takes a minute there.
                yield return Sight("Behind");

                // The thumb walks ahead, another finger looks to the left.
                Vector2 size = _view.layout.size, thumb = new Vector2(size.x * 0.2f, size.y * 0.7f), other = new Vector2(size.x * 0.7f, size.y * 0.5f);
                Send<PointerDownEvent>(TouchPhase.Began, 0, thumb);
                Send<PointerMoveEvent>(TouchPhase.Moved, 0, thumb + new Vector2(3, -50));
                yield return Measure("walking", play);
                Cost("walking");
                Send<PointerDownEvent>(TouchPhase.Began, 1, other);
                for (int i = 1; i <= (Application.isEditor ? 3 : 20); i++)
                {
                    Send<PointerMoveEvent>(TouchPhase.Moved, 1, other + new Vector2(i * (Application.isEditor ? 40 : 6), 0));
                    yield return null;
                }
                yield return Shoot(town + "-thumbs");
                Send<PointerUpEvent>(TouchPhase.Ended, 1, other + new Vector2(120, 0));
                Send<PointerUpEvent>(TouchPhase.Ended, 0, thumb);
            }

            // Gets in, drives, and gets out again.
            yield return Open("walk:0");
            foreach (int which in Application.isEditor ? new[] { 0 } : new[] { 0, 1 })
            {
                var street = (WalkScene)Get(_view, "_scene")!;
                ((Action<PageButton>)Get(_view, "_tapped")!)(street.Take(street.Owned[which]));
                yield return Frames(3);
                for (int i = 0; i < 3000 && Now.Riding == null; i++) Now.Step(1 / 30f);
                for (int i = 0; i < 90; i++) Now.Step(1 / 30f);
                yield return Shoot("in-" + which);
                (Now.PushAhead, Now.PushRight) = (1, 0);
                if (Application.isEditor) for (int i = 0; i < 150; i++) Now.Step(1 / 30f);
                else
                {
                    Cost("before driving");
                    yield return Frames(3); // The time it took to find that out does not count as driving.
                    yield return Measure("driving", 5);
                    Log("at speed " + Now.Riding?.Speed);
                    Cost("driving");
                }
                yield return Shoot("drives-" + which);
                (Now.PushAhead, Now.PushRight) = (0.8f, 0.6f);
                for (int i = 0; i < 24; i++) Now.Step(1 / 30f);
                yield return Shoot("turns-" + which);
                Log("drove at " + Now.Riding?.Speed + ", leans " + Now.Riding?.Lean);
                (Now.PushAhead, Now.PushRight) = (0, 0);
                if (Application.isEditor) break;
                yield return Sight("Eyes");
                yield return Shoot("driver-" + which);
                yield return Sight("Above");
                yield return Shoot("drives-above-" + which);
                yield return Sight("Behind");
                ((Action<PageButton>)Get(_view, "_tapped")!)(((WalkScene)Get(_view, "_scene")!).GetOut!);
                yield return Frames(3);
                for (int i = 0; i < 200; i++) Now.Step(1 / 30f);
                yield return Shoot("out-" + which);
            }
            if (Application.isEditor) yield break;

            yield return Styles();
            yield return Open("walk:0");
            yield return Faces();
            yield return Dealers();

            // To a house for sale, and a tap on it.
            var scene = (WalkScene)Get(_view, "_scene")!;
            LotQuote house = scene.Town.Lots.First(lot => lot.ForSale && lot.Building.Length > 0);
            ((Action<PageButton>)Get(_view, "_tapped")!)(scene.Tap(house));
            yield return Frames(4);
            yield return Shoot("card");
            Now.GoTo(house);
            for (int i = 0; i < 3000 && Now.IsOnTheWay; i++) Now.Step(1 / 30f);
            for (int i = 0; i < 200; i++) Now.Step(1 / 30f);
            yield return Frames(4);
            yield return Shoot("house");
            yield return Sight("Eyes");
            yield return Shoot("house-eyes");
            yield return Rooms();
            ((Action<PageButton>)Get(_view, "_tapped")!)(((WalkScene)Get(_view, "_scene")!).Leave!);
            yield return Frames(4);
            Tap(_view.layout.size * new Vector2(0.5f, 0.4f));
            yield return Frames(4);
            Log("tapped: " + (((WalkScene)Get(_view, "_scene")!).Picked?.Address ?? "nothing") + ", the house is " + house.Address);
        }
    }
}
