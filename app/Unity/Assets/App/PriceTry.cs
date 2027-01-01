using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    public sealed class PriceTry : MonoBehaviour
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private string _file = "";
        private int _errors;
        private GameApp _app = null!;
        private VisualElement _root = null!;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin() => DontDestroyOnLoad(new GameObject("try", typeof(PriceTry)));

        private void Log(string text) => File.AppendAllText(_file, DateTime.UtcNow.ToString("HH:mm:ss.f") + " " + text + "\n");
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
            var stack = new System.Collections.Generic.Stack<IEnumerator>();
            stack.Push(play);
            while (stack.Count > 0)
            {
                object? now;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }
                    now = stack.Peek().Current;
                }
                catch (Exception error)
                {
                    Log("FAILED " + error);
                    break;
                }
                if (now is IEnumerator inner) stack.Push(inner);
                else yield return now;
            }
            Log("DONE");
        }

        private void Send<T>(TouchPhase phase, VisualElement target) where T : PointerEventBase<T>, new()
        {
            var touch = new Touch { fingerId = 0, phase = phase, position = target.worldBound.center, tapCount = 1, pressure = 1, maximumPossiblePressure = 1 };
            using T sent = PointerEventBase<T>.GetPooled(touch);
            sent.target = target;
            target.SendEvent(sent);
        }

        private IEnumerator Tap(VisualElement target, string name)
        {
            VisualElement hit = _root.panel.Pick(target.worldBound.center);
            Log("tap " + name + " at " + target.worldBound + ", which hits " + (hit == null ? "nothing" : hit.GetType().Name + (hit == target || target.Contains(hit) || hit.Contains(target) ? " (right)" : " (WRONG)")));
            target = hit ?? target;
            Send<PointerDownEvent>(TouchPhase.Began, target);
            yield return new WaitForSecondsRealtime(0.1f);
            Send<PointerUpEvent>(TouchPhase.Ended, target);
            yield return new WaitForSecondsRealtime(1.5f);
        }

        private Label Words(string text) => _root.Query<Label>().ToList().Last(label => label.text == text && label.worldBound.height > 0);
        private TextField Box(int index) => _root.Query<TextField>().ToList()[index];

        private void Tell(string when)
        {
            string text = when + ": keyboard " + TouchScreenKeyboard.visible + " " + TouchScreenKeyboard.area.height + " part " + PhoneFeel.KeyboardPart;
            foreach (TextField box in _root.Query<TextField>().ToList())
            {
                Rect seen = box.GetFirstAncestorOfType<ScrollView>()?.contentViewport.worldBound ?? default, at = box.worldBound;
                text += "; box '" + box.value + "' " + at.yMin.ToString("0") + "-" + at.yMax.ToString("0") + " in " + seen.yMin.ToString("0") + "-" + seen.yMax.ToString("0") + (at.yMin >= seen.yMin && at.yMax <= seen.yMax ? " SEEN" : " HIDDEN") + (_root.focusController.focusedElement == box ? " typing" : "");
            }
            Log(text);
        }

        private IEnumerator Type(TextField box, string text)
        {
            TouchScreenKeyboard keyboard = box.textEdition.touchScreenKeyboard;
            Log("keyboard of the box: " + (keyboard == null ? "none" : keyboard.status + " '" + keyboard.text + "'"));
            if (keyboard != null) keyboard.text = text;
            else box.value = text;
            yield return new WaitForSecondsRealtime(1.5f);
        }

        /// <summary>Marks a whole number, types one digit, and draws before Unity has looked at the keyboard.</summary>
        private IEnumerator Replace(bool guarded)
        {
            typeof(GameApp).GetField("_keepMarksShort", All)!.SetValue(null, guarded);
            _root = (VisualElement)Get(_app, "_root")!;
            _errors = 0;
            Log("---- replace, " + (guarded ? "guarded" : "NOT guarded"));
            yield return Tap(Box(1), "price");
            TextField box = Box(1);
            TouchScreenKeyboard keyboard = box.textEdition.touchScreenKeyboard;
            box.textSelection.SelectAll();
            yield return null;
            Log("keyboard " + (keyboard == null ? "none" : "'" + keyboard.text + "'") + ", marked " + box.textSelection.cursorIndex + " to " + box.textSelection.selectIndex);
            if (keyboard == null) yield break;
            keyboard.text = "7";
            TextElement words = box.Q<TextElement>(className: TextField.inputUssClassName + "--single-line") ?? box.Query<TextElement>().Last();
            foreach (TextElement part in box.Query<TextElement>().ToList()) part.MarkDirtyRepaint();
            yield return new WaitForEndOfFrame();
            Log("drawn: errors " + _errors + ", marked " + box.textSelection.cursorIndex + " to " + box.textSelection.selectIndex);
            yield return new WaitForSecondsRealtime(2.5f);
            _root = (VisualElement)Get(_app, "_root")!;
            int before = _errors;
            yield return new WaitForSecondsRealtime(1);
            Log("errors " + _errors + ", in the last second " + (_errors - before) + "; box '" + Box(1).value + "'");
            _root.focusController?.focusedElement?.Blur();
            yield return new WaitForSecondsRealtime(1);
        }

        private void Move<T>(TouchPhase phase, VisualElement target, Vector2 at) where T : PointerEventBase<T>, new()
        {
            var touch = new Touch { fingerId = 0, phase = phase, position = at, tapCount = 1, pressure = 1, maximumPossiblePressure = 1 };
            using T sent = PointerEventBase<T>.GetPooled(touch);
            sent.target = target;
            target.SendEvent(sent);
        }

        private IEnumerator Drag(Vector2 by, float holds, string name)
        {
            _root = (VisualElement)Get(_app, "_root")!;
            ChartView chart = _root.Q<ChartView>();
            Vector2 from = chart.worldBound.center;
            VisualElement hit = _root.panel.Pick(from);
            Log("drag " + name + " by " + by + " on " + chart.worldBound + ", which hits " + (hit == chart ? "the chart" : hit?.GetType().Name));
            Move<PointerDownEvent>(TouchPhase.Began, hit, from);
            yield return new WaitForSecondsRealtime(holds);
            for (int i = 1; i <= 20; i++)
            {
                Move<PointerMoveEvent>(TouchPhase.Moved, hit, from + by * i / 20);
                yield return null;
            }
            Where("before letting go");
            yield return new WaitForSecondsRealtime(4);
            Move<PointerUpEvent>(TouchPhase.Ended, hit, from + by);
            yield return new WaitForSecondsRealtime(1);
            Where("after letting go");
        }

        private void Where(string when)
        {
            ChartView? chart = _root.Q<ChartView>();
            ScrollView? page = chart?.GetFirstAncestorOfType<ScrollView>();
            string title = _root.Query<Label>().ToList().First(label => label.worldBound.height > 0 && label.resolvedStyle.fontSize > 18).text;
            Log(when + ": " + title + "; slid " + (chart == null ? "no chart" : (Get(chart, "_slide") as ChartSlide)?.By + ", reads " + Get(chart, "_reads") + " at " + Get(chart, "_at")) + "; page at " + page?.scrollOffset.y
                + "; small price " + string.Join(" ", _root.Query<VisualElement>().ToList().Where(part => part.style.opacity.value == 0 && part.style.opacity.keyword == StyleKeyword.Undefined && part is not ScrollView).Select(part => part is Label label ? "hides '" + label.text + "'" : "hides " + string.Join(" ", part.Query<Label>().ToList().Select(label => label.text)))));
        }

        private IEnumerator Charts(object nav, string id)
        {
            _errors = 0;
            void Go(string place) { nav.GetType().GetMethod("Go", All)!.Invoke(nav, new object[] { place }); Set(_app, "_stale", true); }
            Log("---- charts");
            Go("company:" + id);
            yield return new WaitForSecondsRealtime(3);
            _root = (VisualElement)Get(_app, "_root")!;
            Where("company");
            yield return Drag(new Vector2(-150, 4), 0.02f, "left");
            yield return Drag(new Vector2(260, 4), 0.02f, "right");
            yield return Drag(new Vector2(-150, 4), 0.02f, "left");
            yield return Drag(new Vector2(60, 0), 0.5f, "after holding");
            yield return Drag(new Vector2(3, -220), 0.02f, "up, which scrolls the page");
            _root.Q<ChartView>().GetFirstAncestorOfType<ScrollView>().scrollOffset = new Vector2(0, 260);
            yield return new WaitForSecondsRealtime(4);
            Where("scrolled down");
            _root.Q<ChartView>().GetFirstAncestorOfType<ScrollView>().scrollOffset = Vector2.zero;
            yield return new WaitForSecondsRealtime(1);
            Where("scrolled back");
            Go("chart:" + id);
            yield return new WaitForSecondsRealtime(4);
            Where("large chart");
            yield return Drag(new Vector2(-150, 4), 0.02f, "left");
            Go("desk:" + id);
            yield return new WaitForSecondsRealtime(4);
            Where("desk");
            yield return Drag(new Vector2(60, 4), 0.02f, "right");
            yield return Tap(_root.Q<ChartView>(), "the chart on the desk");
            _root = (VisualElement)Get(_app, "_root")!;
            Where("after the tap");
            Log("errors " + _errors);
        }

        private IEnumerator LookOut(LocalGameService game)
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            while (true)
            {
                SimTrace.Movers(game, null, seen, Log);
                yield return null;
            }
        }

        private IEnumerator Play()
        {
            yield return new WaitForSecondsRealtime(3);
            _app = FindFirstObjectByType<GameApp>();
            Log(Screen.width + "x" + Screen.height + " " + Screen.safeArea);
            var session = (GameSession)Get(_app, "_session")!;
            MathTrace.Run(Log);
            Log("self-test: " + typeof(GameApp).GetMethod("SelfTest", All)!.Invoke(_app, null));
            foreach (bool watched in new[] { false, true })
            foreach (int frame in new[] { 200, 17 }) SimTrace.Day(session.Pack, watched, frame, Log);
            session.Start(1, new RunRules { Start = "graduate", PlayerName = "Alex Reed", StartingCash = Money.FromUnits(50_000) });
            LocalGameService game = session.Game!;
            StartCoroutine(LookOut(game));
            Log("broker: " + game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000))).Result.Message);
            string id = "";
            foreach (QuoteView quote in game.GetMarketAsync().Result.Quotes)
            {
                if (quote.Price > 100_000 && quote.Price < 400_000 && quote.Halt.Length == 0)
                {
                    id = quote.Id;
                    break;
                }
            }
            Log(id + ": " + game.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 5, 0, false)).Result.Message);
            Set(_app, "_stale", true);
            yield return new WaitForSecondsRealtime(3);
            _root = (VisualElement)Get(_app, "_root")!;
            var screens = Get(_app, "_screens")!;
            object kit = Get(screens, "_kit")!, nav = kit.GetType().GetProperty("Nav", All)!.GetValue(kit)!;
            nav.GetType().GetMethod("Open", All)!.Invoke(nav, new object[] { "order:" + id + ":sell" });
            Set(_app, "_stale", true);
            yield return new WaitForSecondsRealtime(2);
            Tell("sell page");
            yield return Tap(Box(0), "how many");
            Tell("typing how many");
            yield return Type(Box(0), "5");
            Tell("5 typed");
            yield return Tap(Words("At my price"), "At my price");
            Tell("at my price");
            yield return new WaitForSecondsRealtime(1);
            yield return Tap(Box(1), "price");
            yield return new WaitForSecondsRealtime(1.5f);
            Tell("typing the price");
            yield return Type(Box(1), "44.44");
            Tell("44.44 typed");
            yield return new WaitForSecondsRealtime(4);
            Tell("4 seconds later");
            foreach (string start in new[] { "+ ", "- " })
            {
                Label chip = _root.Query<Label>().ToList().Last(label => label.text.StartsWith(start, StringComparison.Ordinal) && label.worldBound.height > 0);
                yield return Tap(chip, chip.text);
                Tell("after " + chip.text);
            }
            yield return Tap(Words("2% above"), "2% above");
            Tell("after 2% above");
            yield return new WaitForSecondsRealtime(1);
            yield return Replace(false);
            yield return Replace(true);
            yield return Replace(false);
            Tell("after the fault");
            yield return Tap(Words("Last price"), "Last price");
            Tell("after Last price");
            yield return Replace(true);
            yield return Tap(Words("Half"), "Half");
            Tell("after Half");
            yield return Charts(nav, id);
            yield return new WaitForSecondsRealtime(3);
        }
    }
}
