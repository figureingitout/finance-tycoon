using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// The milestone (a) test screen: the clock, the economy, a sample price chart and a self-test. It starts
    /// itself, so the scene stays empty.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        private const float DesignWidth = 390;
        private const int HeadlinesShown = 4;

        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private readonly List<string> _headlines = new List<string>();
        private readonly List<Button> _buttons = new List<Button>();
        private LocalGameService _game = null!;
        private EraPack _pack = null!;
        private CandleSeries _sample = null!;
        private VisualElement _root = null!;
        private ChartView _chart = null!;
        private Label _date = null!;
        private Label _news = null!;
        private AccessibilityNode? _dateNode, _chartNode, _newsNode;
        private ChartRange? _range;
        private float _text = 13;
        private float _milliseconds;
        private GameDate _drawnDate;
        private Rect _safeArea;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch() => DontDestroyOnLoad(new GameObject("Game", typeof(GameApp)));

        private static string DataFolder => Path.Combine(Application.streamingAssetsPath, "content", "eras", "modern");

        private void Start()
        {
            Application.targetFrameRate = 60;
            BuildPanel();
            try
            {
                _pack = EraPack.Load(new FolderPackFiles(DataFolder));
                _game = new LocalGameService((ulong)DateTime.UtcNow.Ticks, _pack);
                _sample = SampleMarket.Create(1, _pack.Settings.Start, 500);
                BuildScreen();
                _ = ReadNews();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _root.Clear();
                _root.Add(NewLabel("The game could not start.\n" + error.Message, Ink.Text));
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            _closing.Cancel();
            AssistiveSupport.activeHierarchy = null;
        }

        private void Update()
        {
            if (Screen.safeArea != _safeArea) ApplySafeArea();
            _milliseconds += Time.unscaledDeltaTime * 1000;
            int whole = (int)_milliseconds;
            _milliseconds -= whole;
            if (_game.Update(whole) > 0) Refresh();
        }

        private void BuildPanel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Theme");
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = Mathf.Min(Screen.width, Screen.height) / DesignWidth;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = settings;
            _root = document.rootVisualElement;
            _root.style.flexGrow = 1;
            _root.style.backgroundColor = (Color)Palette.Of(Ink.Background);
            _root.style.unityFontDefinition = FontDefinition.FromFont( Resources.Load<Font>("Fonts/Inter"));
            _text = 13 * Mathf.Clamp(AccessibilitySettings.fontScale, 1f, 1.6f);
            ApplySafeArea();
        }

        private void ApplySafeArea()
        {
            _safeArea = Screen.safeArea;
            float scale = Mathf.Min(Screen.width, Screen.height) / DesignWidth;
            _root.style.paddingLeft = _safeArea.xMin / scale;
            _root.style.paddingRight = (Screen.width - _safeArea.xMax) / scale;
            _root.style.paddingTop = (Screen.height - _safeArea.yMax) / scale;
            _root.style.paddingBottom = _safeArea.yMin / scale;
        }

        private void BuildScreen()
        {
            _date = NewLabel("", Ink.Text);
            _date.style.fontSize = _text * 1.3f;
            _root.Add(_date);
            _root.Add(Row(
                NewButton("Pause", () => SetSpeed(GameSpeed.Paused)),
                NewButton("1x", () => SetSpeed(GameSpeed.Normal), "Normal speed"),
                NewButton("5x", () => SetSpeed(GameSpeed.Fast), "Five times speed"),
                NewButton("Next quarter", SkipQuarter)));
            _root.Add(Row(
                NewButton("Economy", () => ShowChart(null)),
                NewButton("1D", () => ShowChart(ChartRange.Day), "Sample prices, one day"),
                NewButton("1W", () => ShowChart(ChartRange.Week), "Sample prices, one week"),
                NewButton("1M", () => ShowChart(ChartRange.Month), "Sample prices, one month"),
                NewButton("1Y", () => ShowChart(ChartRange.Year), "Sample prices, one year")));
            _chart = new ChartView();
            _root.Add(_chart);
            _news = NewLabel("News appears here.", Ink.QuietText);
            _root.Add(_news);
            _root.Add(Row(NewButton("Run self-test", SelfTest)));
            _root.Add(NewLabel("Test build. All companies are fictional. Not financial advice.", Ink.QuietText));
            _chart.RegisterCallback<GeometryChangedEvent>(_ => DescribeForVoiceOver());
            ShowChart(null);
        }

        private void SetSpeed(GameSpeed speed)
        {
            _game.Speed = speed;
            Refresh();
        }

        private void SkipQuarter()
        {
            _game.SkipToNextQuarter();
            Refresh();
        }

        private void ShowChart(ChartRange? range)
        {
            _range = range;
            _drawnDate = default;
            Refresh();
        }

        // On this device every answer is ready at once, so this never overlaps itself.
        private async void Refresh()
        {
            try
            {
                ClockView clock = await _game.GetClockAsync();
                string speed = _game.Speed == GameSpeed.Paused ? "Paused" : (int)_game.Speed + "x";
                _date.text = clock.Date + "  " + clock.Hour.ToString("00") + ":00  " + speed;
                if (clock.Date == _drawnDate) return;
                _drawnDate = clock.Date;
                if (_range is ChartRange range)
                {
                    _chart.Show((width, height) => ChartScreens.Price("SAMPLE DATA", _sample, range, width, height, _text));
                }
                else
                {
                    _chart.Show((width, height) => ChartScreens.EconomyAsync(_game, width, height, _text).GetAwaiter().GetResult());
                }
                DescribeForVoiceOver();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        private async Task ReadNews()
        {
            try
            {
                await foreach (GameEvent item in _game.SubscribeAsync(_closing.Token))
                {
                    string? headline = NewsText.Headline(item);
                    if (headline == null) continue;
                    _headlines.Insert(0, headline);
                    if (_headlines.Count > HeadlinesShown) _headlines.RemoveAt(HeadlinesShown);
                    _news.text = string.Join("\n", _headlines);
                }
            }
            catch (OperationCanceledException)
            {
                // The app is closing.
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        /// <summary>Replays a 20-year game recorded on another computer. A match proves this phone calculates the same.</summary>
        private void SelfTest()
        {
            try
            {
                string saved = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "self-test.json"));
                var timer = System.Diagnostics.Stopwatch.StartNew();
                ReplayOutcome outcome = Replay.FromJson(saved).Run(_pack.Settings);
                _news.text = (outcome.Matched ? "Self-test passed" : "Self-test FAILED") + " in " + timer.ElapsedMilliseconds + " ms\n"
                    + outcome.Message + "\n" + outcome.FinalHash.ToString("x16");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _news.text = "Self-test FAILED\n" + error.Message;
            }
            DescribeForVoiceOver();
        }

        private void DescribeForVoiceOver()
        {
            if (!AssistiveSupport.isScreenReaderEnabled) return;

            // Built once and then only reworded, because replacing it would lose the listener's place.
            if (_dateNode == null || _chartNode == null || _newsNode == null)
            {
                var hierarchy = new AccessibilityHierarchy();
                _dateNode = Describe(hierarchy, _date, AccessibilityRole.StaticText);
                foreach (Button button in _buttons)
                {
                    AccessibilityNode node = Describe(hierarchy, button, AccessibilityRole.Button);
                    node.label = button.tooltip;
                    var action = (Action)button.userData;
                    node.invoked += () =>
                    {
                        action();
                        return true;
                    };
                }
                _chartNode = Describe(hierarchy, _chart, AccessibilityRole.Image);
                _newsNode = Describe(hierarchy, _news, AccessibilityRole.StaticText);
                AssistiveSupport.activeHierarchy = hierarchy;
            }
            _dateNode.label = _date.text;
            _chartNode.label = _chart.Summary;
            _newsNode.label = _news.text;
        }

        private static AccessibilityNode Describe(AccessibilityHierarchy hierarchy, VisualElement element, AccessibilityRole role)
        {
            AccessibilityNode node = hierarchy.AddNode("");
            node.role = role;
            float scale = Mathf.Min(Screen.width, Screen.height) / DesignWidth;
            node.frameGetter = () =>
            {
                Rect box = element.worldBound;
                return new Rect(box.x * scale, box.y * scale, box.width * scale, box.height * scale);
            };
            return node;
        }

        private static VisualElement Row(params VisualElement[] items)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.flexShrink = 0;
            row.style.paddingLeft = row.style.paddingRight = 8;
            foreach (VisualElement item in items) row.Add(item);
            return row;
        }

        private Button NewButton(string text, Action action, string? spoken = null)
        {
            var button = new Button(action) { text = text, tooltip = spoken ?? text, userData = action };
            button.style.minHeight = 44; // Apple's smallest comfortable touch size
            button.style.minWidth = 44;
            button.style.flexGrow = 1;
            button.style.fontSize = _text;
            button.style.color = (Color)Palette.Of(Ink.Text);
            button.style.backgroundColor = (Color)Palette.Surface;
            button.style.borderTopLeftRadius = button.style.borderTopRightRadius = 12;
            button.style.borderBottomLeftRadius = button.style.borderBottomRightRadius = 12;
            button.style.borderTopWidth = button.style.borderBottomWidth = button.style.borderLeftWidth = button.style.borderRightWidth = 0;
            _buttons.Add(button);
            return button;
        }

        private Label NewLabel(string text, Ink ink)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 0;
            label.style.fontSize = _text;
            label.style.color = (Color)Palette.Of(ink);
            label.style.paddingLeft = label.style.paddingRight = 13;
            label.style.paddingTop = label.style.paddingBottom = 4;
            return label;
        }
    }
}
