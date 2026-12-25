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
using Tycoon.SpeedTest;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Plain test screens for milestone (b): runs and saves, everyday life, taxes, the economy and a self-test.
    /// It starts itself, so the scene stays empty.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        private const float DesignWidth = 390;
        private const string TapHint = "Tap an action to begin.";

        private readonly List<(VisualElement Element, Func<string> Words, Action? Tap)> _fixed = new List<(VisualElement, Func<string>, Action?)>();
        private CancellationTokenSource _reading = new CancellationTokenSource();
        private GameSession _session = null!;
        private GamePages _pages = null!;
        private CandleSeries _sample = null!;
        private VisualElement _root = null!, _clockRow = null!, _tabRow = null!, _economy = null!;
        private PageView _page = null!;
        private ChartView _chart = null!;
        private Label _date = null!, _message = null!;
        private readonly List<(Button Button, PageTab Tab)> _tabs = new List<(Button, PageTab)>();
        private LocalGameService? _shown;
        private PageTab _tab;
        private ChartRange? _range;
        private float _text = 13;
        private float _milliseconds;
        private GameDate _drawnDate;
        private Rect _safeArea;
        private bool _busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch() => DontDestroyOnLoad(new GameObject("Game", typeof(GameApp)));

        private static string DataFolder => Path.Combine(Application.streamingAssetsPath, "content", "eras", "modern");

        /// <summary>The app's private folder. Unity's own data folder is the one the player sees in the Files app.</summary>
        private static string PrivateFolder => Application.platform == RuntimePlatform.IPhonePlayer
            ? Path.Combine(Path.GetDirectoryName(Application.persistentDataPath)!, "Library", "Application Support")
            : Path.Combine(Application.persistentDataPath, "Private");

        // A short code made from Apple's per-app ID. Saves can be shared, so the ID itself stays out of them.
        private static string DeviceName => Hash128.Compute("tycoon " + SystemInfo.deviceUniqueIdentifier).ToString().Substring(0, 12);

        private void Start()
        {
            Application.targetFrameRate = 60;
            BuildPanel();
            try
            {
                EraPack pack = EraPack.Load(new FolderPackFiles(DataFolder));
                _session = new GameSession(pack, new SaveStore(Path.Combine(PrivateFolder, "saves")), DeviceName,
                    () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Application.persistentDataPath);
                _pages = new GamePages(_session, () => (ulong)DateTime.UtcNow.Ticks);
                _sample = SampleMarket.Create(1, pack.Settings.Start, 500);
                BuildScreen();
                Refresh();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _root.Clear();
                _root.Add(Ui.NewLabel("The game could not start.\n" + error.Message, Ink.Text, _text));
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            _reading.Cancel();
            AssistiveSupport.activeHierarchy = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!enabled || _session == null) return;
            if (paused)
            {
                _session.Save();
                return;
            }
            _session.ComeBack();
            Redraw();
        }

        private void OnApplicationQuit()
        {
            if (enabled && _session != null) _session.Save();
        }

        private void Update()
        {
            if (Screen.safeArea != _safeArea) ApplySafeArea();
            _milliseconds += Time.unscaledDeltaTime * 1000;
            int whole = (int)_milliseconds;
            _milliseconds -= whole;
            if (_session.Update(whole) > 0) Refresh();
        }

        // ---- Building ---------------------------------------------------------------------------------------

        private void BuildPanel()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Theme");
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = Scale;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = settings;
            _root = document.rootVisualElement;
            _root.style.flexGrow = 1;
            _root.style.backgroundColor = (Color)Palette.Of(Ink.Background);
            _root.style.unityFontDefinition = FontDefinition.FromFont(Resources.Load<Font>("Fonts/Inter"));
            _text = 13 * Mathf.Clamp(AccessibilitySettings.fontScale, 1f, 1.6f);
            ApplySafeArea();
        }

        private static float Scale => Mathf.Min(Screen.width, Screen.height) / DesignWidth;

        private void ApplySafeArea()
        {
            _safeArea = Screen.safeArea;
            _root.style.paddingLeft = _safeArea.xMin / Scale;
            _root.style.paddingRight = (Screen.width - _safeArea.xMax) / Scale;
            _root.style.paddingTop = (Screen.height - _safeArea.yMax) / Scale;
            _root.style.paddingBottom = _safeArea.yMin / Scale;
        }

        private void BuildScreen()
        {
            _date = Ui.NewLabel("", Ink.Text, _text * 1.3f);
            _date.style.marginLeft = _date.style.marginRight = 13;
            _root.Add(_date);
            _fixed.Add((_date, () => _date.text, null));

            _clockRow = Ui.Row(
                Fixed("Pause", "Pause", () => SetSpeed(GameSpeed.Paused)),
                Fixed("1x", "Normal speed", () => SetSpeed(GameSpeed.Normal)),
                Fixed("5x", "Five times speed", () => SetSpeed(GameSpeed.Fast)),
                Fixed("Next quarter", "Skip to the next quarter", SkipQuarter));
            _root.Add(_clockRow);

            _message = Ui.NewLabel(TapHint, Ink.LineA, _text);
            _message.style.marginLeft = _message.style.marginRight = 13;
            _message.style.minHeight = _text * 2.8f;
            _root.Add(_message);
            _fixed.Add((_message, () => _message.text, null));

            _page = new PageView(_text, button => Run(button.Run));
            _root.Add(_page);

            _economy = new VisualElement();
            _economy.style.flexGrow = 1;
            _economy.Add(Ui.Row(
                Fixed("Economy", "Economy chart", () => ShowChart(null)),
                Fixed("1D", "Sample prices, one day", () => ShowChart(ChartRange.Day)),
                Fixed("1W", "Sample prices, one week", () => ShowChart(ChartRange.Week)),
                Fixed("1M", "Sample prices, one month", () => ShowChart(ChartRange.Month)),
                Fixed("1Y", "Sample prices, one year", () => ShowChart(ChartRange.Year))));
            _chart = new ChartView();
            _economy.Add(_chart);
            _root.Add(_economy);
            _fixed.Add((_chart, () => _chart.Summary, null));

            _tabRow = Ui.Row();
            foreach (PageTab tab in new[] { PageTab.Life, PageTab.Work, PageTab.Study, PageTab.Living, PageTab.Taxes, PageTab.Economy, PageTab.News, PageTab.More })
            {
                PageTab target = tab;
                Button button = Fixed(tab.ToString(), tab + " tab", () => ShowTab(target));
                button.style.flexBasis = Length.Percent(22);
                _tabs.Add((button, tab));
                _tabRow.Add(button);
            }
            _root.Add(_tabRow);
            VisualElement selfTest = Ui.Row(Fixed("Run self-test", "Run self-test", SelfTest), Fixed("Speed test", "Run the goods speed test", SpeedTest));
            _root.Add(selfTest);
            Label note = Ui.NewLabel("Test build. All companies are fictional. Not financial advice.", Ink.QuietText, _text);
            note.style.marginLeft = note.style.marginRight = 13;
            _root.Add(note);
            _fixed.Add((note, () => note.text, null));
            _root.RegisterCallback<GeometryChangedEvent>(_ => DescribeForVoiceOver(true));
        }

        /// <summary>Makes a button that is always on the screen, not part of a page.</summary>
        private Button Fixed(string text, string spoken, Action action)
        {
            Button button = Ui.NewButton(text, _text, action);
            _fixed.Add((button, () => spoken, action));
            return button;
        }

        // ---- Actions ----------------------------------------------------------------------------------------

        private void SetSpeed(GameSpeed speed)
        {
            if (_session.Game != null) _session.Game.Speed = speed;
            Redraw();
        }

        private void SkipQuarter()
        {
            _session.Game?.SkipToNextQuarter();
            Redraw();
        }

        private void ShowTab(PageTab tab)
        {
            _tab = tab;
            _page.scrollOffset = Vector2.zero;
            Redraw();
        }

        private void ShowChart(ChartRange? range)
        {
            _range = range;
            Redraw();
        }

        private async void Run(Func<Task<string>> action)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                string message = await action();
                _message.text = message;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _message.text = "Something went wrong: " + error.Message;
            }
            finally
            {
                _busy = false;
            }
            Redraw();
        }

        /// <summary>
        /// Replays a 20-year game recorded on another computer, then saves, damages and recovers a game. A match
        /// proves this phone calculates the same and keeps saves safe.
        /// </summary>
        private void SelfTest()
        {
            try
            {
                string saved = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "self-test.json"));
                var timer = System.Diagnostics.Stopwatch.StartNew();
                ReplayOutcome outcome = Replay.FromJson(saved).Run(_session.Pack.Settings);
                long replaying = timer.ElapsedMilliseconds;
                string saves = SaveCheck.Run(_session.Pack, Path.Combine(Application.temporaryCachePath, "save-check"));
                _message.text = (outcome.Matched ? "Self-test passed" : "Self-test FAILED. " + outcome.Message) + " in " + replaying + " ms, "
                    + outcome.FinalHash.ToString("x16") + "\n" + saves;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _message.text = "Self-test FAILED\n" + error.Message;
            }
            DescribeForVoiceOver(false);
        }

        /// <summary>Throwaway: times about as much work as the planned 40-goods economy, one game quarter at a time.</summary>
        private void SpeedTest()
        {
            var lines = new System.Text.StringBuilder("Speed test, one quarter each, " + SystemInfo.deviceModel);
            foreach (int shipments in new[] { 5_000, 20_000, 50_000 })
            {
                GoodsSpeedTest.Result best = GoodsSpeedTest.Quarter(1, shipments);
                long slowest = best.TotalMs;
                for (int i = 0; i < 4; i++)
                {
                    GoodsSpeedTest.Result next = GoodsSpeedTest.Quarter(1, shipments);
                    slowest = Math.Max(slowest, next.TotalMs);
                    if (next.TotalMs < best.TotalMs) best = next;
                }
                lines.Append("\n" + shipments.ToString("#,##0") + " shipments: " + best.TotalMs + " to " + slowest + " ms (goods " + best.GoodsMs
                    + ", loads " + best.ShipmentsMs + ", stocks " + best.StocksMs + ") " + best.Hash.ToString("x16").Substring(0, 6));
            }
            _message.text = lines.ToString();
            DescribeForVoiceOver(false);
        }

        // ---- Showing ----------------------------------------------------------------------------------------

        private void Redraw()
        {
            _drawnDate = default;
            Refresh();
        }

        // On this device every answer is ready at once, so this never overlaps itself.
        private async void Refresh()
        {
            try
            {
                LocalGameService? game = _session.Game;
                if (game != _shown) Follow(game);
                bool chart = game != null && _tab == PageTab.Economy;
                _clockRow.style.display = _tabRow.style.display = game == null ? DisplayStyle.None : DisplayStyle.Flex;
                _page.style.display = chart ? DisplayStyle.None : DisplayStyle.Flex;
                _economy.style.display = chart ? DisplayStyle.Flex : DisplayStyle.None;
                if (game == null)
                {
                    _date.text = "Finance tycoon";
                }
                else
                {
                    ClockView clock = await game.GetClockAsync();
                    string speed = game.Speed == GameSpeed.Paused ? "Paused" : (int)game.Speed + "x";
                    PlayerView player = await game.GetPlayerAsync();
                    _date.text = clock.Date + "  " + clock.Hour.ToString("00") + ":00  " + speed + "  " + player.Cash;
                    if (clock.Date == _drawnDate) return;
                    _drawnDate = clock.Date;
                }
                foreach ((Button button, PageTab tab) in _tabs) button.style.color = (Color)Palette.Of(tab == _tab ? Ink.LineA : Ink.Text);

                bool changed = false;
                if (!chart)
                {
                    changed = _page.Show(await _pages.BuildAsync(_tab));
                }
                else if (_range is ChartRange range)
                {
                    _chart.Show((width, height) => ChartScreens.Price("SAMPLE DATA", _sample, range, width, height, _text));
                }
                else
                {
                    _chart.Show((width, height) => ChartScreens.EconomyAsync(game!, width, height, _text).GetAwaiter().GetResult());
                }
                DescribeForVoiceOver(changed);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _message.text = "Something went wrong: " + error.Message;
            }
        }

        /// <summary>Starts listening to a newly opened run.</summary>
        private void Follow(LocalGameService? game)
        {
            _shown = game;
            _reading.Cancel();
            _reading = new CancellationTokenSource();
            _pages.ClearNews();
            _tab = PageTab.Life;
            _page.scrollOffset = Vector2.zero;
            if (game != null) _ = ReadNews(game.SubscribeAsync(_reading.Token));
        }

        private async Task ReadNews(IAsyncEnumerable<GameEvent> events)
        {
            try
            {
                await foreach (GameEvent item in events)
                {
                    string? headline = NewsText.Headline(item);
                    if (headline == null) continue;
                    _pages.AddNews(headline);
                    _message.text = headline;
                }
            }
            catch (OperationCanceledException)
            {
                // Another run was opened, or the app is closing.
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        // ---- VoiceOver --------------------------------------------------------------------------------------

        private readonly List<AccessibilityNode> _nodes = new List<AccessibilityNode>();

        /// <param name="rebuild">True when blocks came or went. Otherwise only the words change, so the listener keeps their place.</param>
        private void DescribeForVoiceOver(bool rebuild)
        {
            if (!AssistiveSupport.isScreenReaderEnabled) return;
            var all = new List<(VisualElement Element, string Words, Action? Tap)>();
            foreach ((VisualElement element, Func<string> words, Action? tap) in _fixed)
            {
                if (IsShown(element)) all.Add((element, words(), tap));
                if (element == _message && IsShown(_page)) all.AddRange(_page.Spoken());
            }
            if (!rebuild && AssistiveSupport.activeHierarchy != null && _nodes.Count == all.Count)
            {
                for (int i = 0; i < all.Count; i++) _nodes[i].label = all[i].Words;
                return;
            }
            var hierarchy = new AccessibilityHierarchy();
            _nodes.Clear();
            foreach ((VisualElement element, string words, Action? tap) in all) _nodes.Add(Describe(hierarchy, element, words, tap));
            AssistiveSupport.activeHierarchy = hierarchy;
        }

        private static bool IsShown(VisualElement element)
        {
            for (VisualElement? at = element; at != null; at = at.parent)
            {
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            }
            return true;
        }

        private AccessibilityNode Describe(AccessibilityHierarchy hierarchy, VisualElement element, string words, Action? tap)
        {
            AccessibilityNode node = hierarchy.AddNode(words);
            node.role = tap != null ? AccessibilityRole.Button : element is ChartView ? AccessibilityRole.Image : AccessibilityRole.StaticText;
            node.frameGetter = () =>
            {
                Rect box = element.worldBound;
                return new Rect(box.x * Scale, box.y * Scale, box.width * Scale, box.height * Scale);
            };
            if (tap != null)
            {
                node.invoked += () =>
                {
                    tap();
                    return true;
                };
            }
            if (_page.contentContainer.Contains(element))
            {
                node.focusChanged += (_, focused) =>
                {
                    if (focused) _page.ScrollTo(element);
                };
            }
            return node;
        }
    }
}
