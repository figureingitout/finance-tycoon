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
                for (int row = 0; row < Now.Town.Rows; row++) for (int column = 0; column < Now.Town.Columns; column++) foreach (WalkThing thing in Now.Town.Things(column, row))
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

        /// <summary>Presses a button of the page that is open, like a thumb would.</summary>
        private IEnumerator Press(string label)
        {
            System.Threading.Tasks.Task<AppFrame> built = _screens.BuildAsync();
            while (!built.IsCompleted) yield return null;
            Page page = built.Result.Sheet ?? built.Result.Page;
            PageButton? button = page.AllButtons().FirstOrDefault(one => one.Label == label);
            if (button == null) { Log("NO BUTTON " + label + " among " + string.Join(", ", page.AllButtons().Select(one => one.Label))); yield break; }
            System.Threading.Tasks.Task<string> run = button.Run();
            while (!run.IsCompleted) yield return null;
            if (run.Result.Length > 0) Log(label + ": " + run.Result);
            Set(_app, "_stale", true);
            yield return Frames(3);
        }

        /// <summary>Waits for the rooms behind a door, looks around in them and measures how fast they are.</summary>
        private IEnumerator LookAround(string name, float from)
        {
            while (!(bool)Get(_view, "_isReady")! && Time.realtimeSinceStartup - from < 60) yield return null;
            Log(name + ": the street was ready after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s");
            while (Now.Inside == null && Time.realtimeSinceStartup - from < 60) yield return null;
            Log("inside " + name + " after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s, " + (Now.Inside == null ? "NOTHING" : Now.Inside.Home.Plan.Trade + " " + Now.Inside.Home.Wide + "x" + Now.Inside.Home.Deep));
            if (Now.Inside == null) yield break;
            yield return new WaitForSecondsRealtime(1);
            foreach (string sight in new[] { "Eyes", "Behind", "Above" })
            {
                yield return Sight(sight);
                yield return Shoot(name + "-" + sight.ToLowerInvariant());
            }
            yield return Sight("Eyes");
            yield return Measure("in " + name, 4);
            Cost("in " + name);
        }

        /// <summary>To each casino: the front of it, its rooms, a table, and out again.</summary>
        private IEnumerator Casinos(GameSession session)
        {
            CasinosView all = session.Game!.GetCasinosAsync().AsTask().Result;
            foreach (CasinoView place in all.Places.Where(one => one.Lot >= 0))
            {
                int town = place.Lot / 256;
                yield return Open("walk:" + town);
                LotQuote lot = ((WalkScene)Get(_view, "_scene")!).Town.Casinos.First(one => one.Number == place.Lot);
                ((Action<PageButton>)Get(_view, "_tapped")!)(((WalkScene)Get(_view, "_scene")!).Tap(lot));
                yield return Sight("Eyes");
                (float x, float y, float angle) = WalkTown.InFrontOf(lot);
                (Now.Player.X, Now.Player.Y, Now.Player.Angle) = (x, y, angle);
                foreach (string field in new[] { "_look", "_lookGoal" }) Set(Now, field, angle);
                foreach (string field in new[] { "_tilt", "_tiltGoal" }) Set(Now, field, 0.3f);
                yield return Frames(20);
                yield return Shoot(place.Id + "-front");
                Cost(place.Id + " from the street");
                yield return Press("Go in");
                yield return LookAround(place.Id, Time.realtimeSinceStartup);
                if (Now.Inside == null) continue;
                foreach (string game in new[] { "Blackjack", "Slots" })
                {
                    WalkTable? table = Now.Inside.Home.Tables.Cast<WalkTable?>().FirstOrDefault(one => one!.Value.Game.ToString() == game);
                    if (table == null) { Log("no " + game + " here"); continue; }
                    Now.GoTo(table.Value);
                    for (int i = 0; i < 3000 && Now.IsOnTheWay; i++) Now.Step(1 / 30f);
                    for (int i = 0; i < 90; i++) Now.Step(1 / 30f);
                    yield return new WaitForSecondsRealtime(1.5f);
                    yield return Shoot(place.Id + "-" + game.ToLowerInvariant());
                    Log("stands at " + Now.Table?.Game + ", the page says " + ((WalkScene)Get(_view, "_scene")!).Stands);
                }
                yield return Press("Go out");
                yield return new WaitForSecondsRealtime(2);
                _view = _root.Query<WalkView>().ToList().First();
                Log(Now.Inside == null ? "outside again" : "STILL INSIDE");
            }

            // The button on the casino's own page.
            _screens.Show("casino:brass_magpie");
            Set(_app, "_stale", true);
            yield return Frames(4);
            yield return Shoot("casino-page");
            float from = Time.realtimeSinceStartup;
            yield return Press("Walk in");
            _view = _root.Query<WalkView>().ToList().First();
            while (!(bool)Get(_view, "_isReady")! && Time.realtimeSinceStartup - from < 60) yield return null;
            while (Now.Inside == null && Time.realtimeSinceStartup - from < 60) yield return null;
            Log("from the page inside after " + (Time.realtimeSinceStartup - from).ToString("0.00") + " s");
            yield return Press("Go out");
        }

        /// <summary>From the page of each dealer to its windows, and in.</summary>
        private IEnumerator Dealers()
        {
            foreach (string id in new[] { "cardealer", "bikedealer", "jeweler" })
            {
                _screens.Show("dealer:" + id);
                Set(_app, "_stale", true);
                yield return Frames(4);
                yield return Shoot(id + "-page");
                yield return Press("Walk there");
                _view = _root.Query<WalkView>().ToList().First();
                float from = Time.realtimeSinceStartup;
                while (!(bool)Get(_view, "_isReady")! && Time.realtimeSinceStartup - from < 60) yield return null;
                yield return Sight("Eyes");
                yield return Frames(10);
                yield return Shoot(id + "-front");
                Cost(id + " from the street");
                yield return Press("Go in");
                yield return LookAround(id, Time.realtimeSinceStartup);
                yield return Press("Go out");
                yield return new WaitForSecondsRealtime(1);
                _view = _root.Query<WalkView>().ToList().First();
            }
        }

        /// <summary>Ranch country and a beach: the views, a herd from nearby, a walk, a drive, and the house of a ranch.</summary>
        private IEnumerator Country()
        {
            foreach (int town in new[] { 480, 493, 501, 98 })
            {
                yield return Open("walk:" + town);
                foreach (string sight in new[] { "Eyes", "Above", "Behind" })
                {
                    yield return Sight(sight);
                    yield return Frames(20);
                    yield return Shoot(town + "-" + sight.ToLowerInvariant());
                }
                Now.PushAhead = 0.8f;
                yield return Measure("walking in " + town, 6);
                Cost("walking in " + town);
                Now.PushAhead = 0;
                yield return Shoot(town + "-walked");
                if (Now.Town.Range == null)
                {
                    Now.GoTo(Now.Player.X, -60);
                    for (int i = 0; i < 6000 && Now.IsOnTheWay; i++) Now.Step(1 / 30f);
                    yield return Shoot(town + "-sand");
                    yield return Measure("on the sand", 4);
                    Cost("on the sand");
                    continue;
                }
                Log(Now.Herds!.Animals.Count + " animals");
                WalkHerds.Animal one = Now.Herds.Animals.Where(animal => animal.Ground < 0.1f).OrderByDescending(animal => Now.Herds.Animals.Count(other => Mathf.Abs(other.X - animal.X) + Mathf.Abs(other.Y - animal.Y) < 14)).First();
                float turned = one.Angle + 1.1f;
                (Now.Player.X, Now.Player.Y, Now.Player.Angle) = (one.X + Mathf.Cos(turned) * 9, one.Y + Mathf.Sin(turned) * 9, turned + Mathf.PI);
                foreach (string field in new[] { "_look", "_lookGoal" }) Set(Now, field, turned + Mathf.PI);
                foreach (string sight in new[] { "Eyes", "Behind" })
                {
                    yield return Sight(sight);
                    yield return Frames(20);
                    yield return Shoot(town + "-herd-" + sight.ToLowerInvariant());
                }
                yield return Measure("next to a herd in " + town, 5);
                Cost("next to a herd in " + town);
            }

            // Into the house of a ranch, and then a drive.
            yield return Open("walk:480");
            var tapped = (Action<PageButton>)Get(_view, "_tapped")!;
            LotQuote ranch = ((WalkScene)Get(_view, "_scene")!).Town.Lots.First(lot => lot.Building.Length > 0 && WalkHomePlan.Has(lot));
            tapped(((WalkScene)Get(_view, "_scene")!).Tap(ranch));
            yield return Frames(4);
            Now.GoTo(ranch);
            for (int i = 0; i < 9000 && Now.IsOnTheWay; i++) Now.Step(1 / 30f);
            for (int i = 0; i < 90; i++) Now.Step(1 / 30f);
            Log("the plate over the gate says " + string.Join(", ", ((WalkScene)Get(_view, "_scene")!).Signs.Where(sign => sign.Light).Select(sign => sign.Text)));
            yield return Shoot("ranch-card");
            Set(Get(_screens, "_estate")!, "_inside", ranch.Number);
            Set(_app, "_stale", true);
            yield return LookAround("ranch", Time.realtimeSinceStartup);
            yield return Press("Go out");
            yield return new WaitForSecondsRealtime(2);
            _view = _root.Query<WalkView>().ToList().First();
            Log(Now.Inside == null ? "outside again" : "STILL INSIDE");
            yield return Shoot("ranch-outside");
            var street = (WalkScene)Get(_view, "_scene")!;
            tapped(street.Take(street.Owned[0]));
            yield return Frames(3);
            for (int i = 0; i < 9000 && Now.Riding == null; i++) Now.Step(1 / 30f);
            if (Now.Riding == null) Log("NEVER GOT IN");
            yield return Sight("Behind");
            Now.PushAhead = 1;
            yield return Measure("driving in ranch country", 6);
            Cost("driving in ranch country");
            yield return Shoot("ranch-drive");
            Now.PushAhead = 0;
            var notes = _app.GetType().GetField("_reports", All)!.GetValue(_app) as ReportBook;
            string report = notes == null ? "" : (string)typeof(ReportBook).GetMethod("SoFar", All)!.Invoke(notes, new object?[] { ((GameSession)Get(_app, "_session")!).Game })!;
            int from = report.IndexOf("ON WALKS", StringComparison.Ordinal), rest = report.IndexOf("FRAMES", StringComparison.Ordinal);
            Log("report of " + report.Length + " letters: " + (from < 0 ? "NOTHING" : report.Substring(from, Mathf.Min(900, report.Length - from))) + (rest < 0 ? "" : report.Substring(rest, Mathf.Min(900, report.Length - rest))));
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
            var world = (Tycoon.Sim.World.GameWorld)session.Game!.GetType().GetProperty("World", All)!.GetValue(session.Game)!;
            object? Of(string name) => world.GetType().GetProperty(name, All)?.GetValue(world) ?? world.GetType().GetField(name, All)?.GetValue(world); // The app does not know these types.
            object money = Activator.CreateInstance(typeof(Tycoon.Sim.World.TransferMoney), All, null, new[] { Of("MoneyIssuer"), Of("PlayerCash"), Tycoon.Sim.Core.Money.FromUnits(3_000_000_000) }, null)!;
            world.GetType().GetMethods(All).First(one => one.Name == "Submit" && one.GetParameters().Length == 3).Invoke(world, new[] { Of("CentralBank"), 1L, money });
            foreach (string thing in new[] { "classic", "convertible", "sedan", "cruisebike", "supercar" }) Log(thing + ": " + session.Game.SubmitAsync(new Tycoon.Sim.World.BuyThing(thing)).AsTask().Result.Message); // The last one comes first.
            _screens.Show("townmap:0");
            Set(_app, "_stale", true);
            yield return Frames(8);
            yield return Shoot("map");
            float play = Application.isEditor ? 1 : 6;
            foreach (int town in Application.isEditor ? new[] { 480 } : new[] { 5 })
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
            foreach (int which in new[] { 0 })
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
                if (Now.Riding == null) Log("NEVER GOT IN " + which);
                yield return Press("Get out");
                yield return Frames(3);
                for (int i = 0; i < 200; i++) Now.Step(1 / 30f);
                yield return Shoot("out-" + which);
            }
            if (Application.isEditor) yield break;

            yield return Country();
            yield return Open("walk:0");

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
