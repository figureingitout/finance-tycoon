using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// The app on the phone. It passes time, taps and the phone's settings to <see cref="AppScreens"/> and draws what comes
    /// back. What the screens say and do is not decided here. It starts itself, so the scene stays empty.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        private const float DesignWidth = 390;
        private const float SecondsBetweenDrawings = 0.25f;

        /// <summary>Long enough for the phone to lay out something new and draw letters it has not used before.</summary>
        private const float ShowsAtOnce = 0.05f;
        private const float ShortestToast = 2.5f, SecondsPerLetter = 0.05f, SecondsBetweenReportSaves = 120, SecondsBetweenRequests = 600;

        /// <summary>
        /// A game needs about 70 MB, and saving or opening one needs a few hundred more for a moment. Unity lets what is no
        /// longer needed pile up for long, which an iPhone with little memory does not forgive.
        /// </summary>
        private const long MostLeftLying = 400L << 20;
        private const float SecondsBetweenLooks = 2, SecondsBetweenCleaning = 30;

        private GameSession _session = null!;
        private AppScreens _screens = null!;
        private DeviceSettings _settings = null!;
        private FeedbackBox _feedback = null!;
        private ReportBook? _reports;
        private readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        private float _keepReportsAt, _battery;
        private bool _wasAway = true;
        private IPhoneNotes? _notes;
        private NotePermission _mayNotify;
        private ViewDrawer _drawer = null!;
        private PanelSettings _panel = null!;
        private VisualElement _root = null!;
        private AppFrame? _frame;
        private string _toast = "";
        private PageButton? _toastOpens;
        private TradeResult? _result;
        private PhoneSound _sound = null!;
        private long _moment;
        private float _toastUntil, _drawAgainAt, _milliseconds;
        private float _nextNewPanel, _askAgainAt, _lookAtMemoryAt;
        private bool _busy, _drawing, _stale, _gameMoved, _canTurn, _timeFailed, _panelFailed;
        private (int Width, int Height, Rect Safe, float Text, bool Bold, float Keyboard) _phone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch() => DontDestroyOnLoad(new GameObject("Game", typeof(GameApp)));

        private static string ContentFolder => Path.Combine(Application.streamingAssetsPath, "content");

        /// <summary>The app's private folder. Unity's own data folder is the one the player sees in the Files app.</summary>
        private static string PrivateFolder => Application.platform == RuntimePlatform.IPhonePlayer
            ? Path.Combine(Path.GetDirectoryName(Application.persistentDataPath)!, "Library", "Application Support")
            : Path.Combine(Application.persistentDataPath, "Private");

        private static string SettingsFile => Path.Combine(PrivateFolder, "settings.txt");

        private static string ReportsFile => Path.Combine(PrivateFolder, "reports.txt");

        // A short code made from Apple's per-app ID. Saves can be shared, so the ID itself stays out of them.
        private static string DeviceName => Hash128.Compute("tycoon " + SystemInfo.deviceUniqueIdentifier).ToString().Substring(0, 12);

        private static ICloudFolder? NewCloud()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new PhoneCloud();
#else
            return null;
#endif
        }

        private static IPhoneNotes? NewNotes()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new PhoneAlerts();
#else
            return null;
#endif
        }

        private static IPhoneWidget? NewWidget()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return new PhoneWidget();
#else
            return null;
#endif
        }

        /// <summary>The owner's menu, in test builds only. Without this symbol its code is not even in the app.</summary>
        private static ExtraScreens? NewExtra()
        {
#if TYCOON_ADMIN_TOOLS
            return new AdminTools.OwnerScreens(Path.Combine(PrivateFolder, "copies"));
#else
            return null;
#endif
        }

        /// <summary>What the game notices about itself. A test build sends it, and a build for players only after a yes.</summary>
        private static ReportBook NewReports()
        {
            string kept = "";
            try
            {
                if (File.Exists(ReportsFile)) kept = File.ReadAllText(ReportsFile);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogException(error);
            }
            ReportBook reports = ReportBook.Read(kept, () =>
            {
                DateTime now = DateTime.Now;
                return Sim.Core.GameDate.Of(now.Year, now.Month, now.Day);
            }, Application.version);
#if !TYCOON_ADMIN_TOOLS
            reports.ForPlayers = true;
#endif
            return reports;
        }

        private void Start()
        {
            Application.logMessageReceived += (text, _, __) => _panelFailed |= text.Contains("Begin can only be called when there is no target set");
            _reports = NewReports();
            if (_reports != null)
            {
                Application.logMessageReceived += Noticed;
                Application.lowMemory += () => _reports.Count("told by the phone that memory is low");
            }
            if (NumberCheck.Problem() is string wrong && wrong.Length > 0) Debug.LogError(wrong);
            Application.targetFrameRate = 60;
            Turn(false);
            BuildPanel();
            _sound = new PhoneSound(gameObject);
            _notes = NewNotes();
            try
            {
                EraPack pack = EraPack.Load(new FolderPackFiles(Path.Combine(ContentFolder, "eras", "modern")));
                GuideBook guide = GuideBook.Load(new FolderPackFiles(Path.Combine(ContentFolder, "guide")));
                _settings = ReadSettings();
                Palette.Choice = _settings.Colors;
                _session = new GameSession(pack, new SaveStore(Path.Combine(PrivateFolder, "saves")), DeviceName,
                    () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Application.persistentDataPath, NewCloud());
                _feedback = new FeedbackBox(Path.Combine(PrivateFolder, "feedback.json"), new PhoneMail(), () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Application.version, SystemInfo.deviceModel + ", " + SystemInfo.operatingSystem);
                _screens = new AppScreens(_session, _settings, guide, new AppTools
                {
                    NewSeed = () => (ulong)DateTime.UtcNow.Ticks, SelfTest = SelfTest, Version = Application.version, Extra = NewExtra(), Feedback = _feedback, Reports = _reports, Notes = _notes, Widget = NewWidget(), OpenLink = Application.OpenURL, Share = (poster, words) => SharedPicture.Make(PageLayout.Shared(poster), PageLayout.PosterWidth, PageLayout.PosterHeight, picture => PhoneFeel.Share(picture, words)),
                });
                _screens.ComeBack();
                NoticeOpened();
#if UNITY_IOS && !UNITY_EDITOR
                PhoneAge.Ask();
#endif
                _drawer = new ViewDrawer(Tapped, () => _stale = true);
                _root.Add(_drawer.Root);
                _phone = LookAtPhone();
                Draw();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                _root.Clear();
                var label = new Label("The game could not start.\n" + error.Message) { enableRichText = false };
                label.style.color = (Color)Palette.Of(Ink.Text);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.marginTop = 80;
                label.style.marginLeft = label.style.marginRight = 20;
                _root.Add(label);
                enabled = false;
            }
        }

        private void OnDestroy() => AssistiveSupport.activeHierarchy = null;

        private void OnApplicationPause(bool paused)
        {
            if (!enabled || _session == null) return;
            if (paused) Leave();
            else
            {
                _screens.ComeBack();
                NoticeOpened();
                _feedback.TrySoon();
                _stale = true;
            }
        }

        private void OnApplicationQuit()
        {
            if (enabled && _session != null) Leave();
        }

        // On this device every answer is ready at once, so this is done before the phone puts the app to sleep.
        private async void Leave()
        {
            _watch.Restart();
            try
            {
                await _screens.LeaveAsync(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
            catch (Exception error)
            {
                Debug.LogException(error); // The run itself is saved first.
            }
            SaveSettings();
            if (_reports == null) return;
            _reports.Time("saving when the app is left", _watch.Elapsed.TotalMilliseconds, 1000);

            // An app that leaves little lying around is closed less often by the phone while another one is used.
            CleanUp("cleaning up memory when the app is left");
            float used = _battery - SystemInfo.batteryLevel;
            if (_battery > 0 && SystemInfo.batteryLevel >= 0 && used > 0) _reports.Count("battery used, in hundredths", Mathf.RoundToInt(used * 100));
            SaveReports();
        }

        // ---- What the game notices about itself -----------------------------------------------------------

        /// <summary>Whether the maker of the game asked for a report. Looked at whenever the app opens, and now and then while it is open.</summary>
        private async void LookForRequest()
        {
            _askAgainAt = Time.unscaledTime + SecondsBetweenRequests;
            try
            {
                _reports!.Asked(await PhoneMail.NewestRequestAsync());
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        private void NoticeOpened()
        {
            if (_reports == null) return;
            _askAgainAt = 0;
            _wasAway = true;
            _battery = SystemInfo.batteryStatus == BatteryStatus.Discharging ? SystemInfo.batteryLevel : 0;
            _reports.Opened();
            SaveReports();
        }

        private void Noticed(string text, string where, LogType kind)
        {
            if (kind == LogType.Log || kind == LogType.Warning) return;
            _reports!.Broke(_screens == null ? "start" : _screens.Open, text + "\n" + where);
            _keepReportsAt = 0; // Soon, in case the app closes.
        }

        /// <summary>Once in each frame.</summary>
        private void Notice()
        {
            if (_reports == null) return;

            // The first frame after a while away lasted as long as the player was gone.
            if (!_wasAway) _reports.Frame(MapView.TurnedOn >= Time.frameCount - 1 ? "map while it turns" : WalkView.WalkedOn >= Time.frameCount - 1 ? WalkView.Doing : _screens.Open, Time.unscaledDeltaTime * 1000);
            _wasAway = false;
            if (_reports.Update(_feedback, _reports.MaySend(_settings), _session.Game, Time.unscaledTime)) _keepReportsAt = 0;
            if (!_reports.ForPlayers && _settings.Reports && Time.unscaledTime >= _askAgainAt) LookForRequest();
            if (Time.unscaledTime < _keepReportsAt) return;
            _keepReportsAt = Time.unscaledTime + SecondsBetweenReportSaves;
            _reports.Most("most memory, MB", UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20);
            _reports.Most("most memory for the game itself, MB", GC.GetTotalMemory(false) >> 20);
            SaveReports();
        }

        private void LookAtMemory()
        {
            _lookAtMemoryAt = Time.unscaledTime + SecondsBetweenLooks;
            if (GC.GetTotalMemory(false) < MostLeftLying) return;
            _lookAtMemoryAt = Time.unscaledTime + SecondsBetweenCleaning;
            CleanUp("cleaning up memory while playing");
        }

        private void CleanUp(string when)
        {
            _watch.Restart();
            _reports?.Most("most memory for the game itself, MB", GC.GetTotalMemory(false) >> 20);
            GC.Collect();
            _reports?.Time(when, _watch.Elapsed.TotalMilliseconds, 100);
            _reports?.Most("most memory for the game itself after cleaning up, MB", GC.GetTotalMemory(false) >> 20);
        }

        private void SaveReports()
        {
            if (_reports == null) return;
            try
            {
                Directory.CreateDirectory(PrivateFolder);
                File.WriteAllText(ReportsFile, _reports.Write());
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                // Only the report misses something.
            }
        }

        /// <summary>Opens what a tapped notification is about, and notices when the player allows notifications or shares an age.</summary>
        private void LookAtNotes()
        {
            if (_notes == null) return;
            if (_notes.Permission != _mayNotify)
            {
                _mayNotify = _notes.Permission;
                _stale = true;
            }
#if UNITY_IOS && !UNITY_EDITOR
            if (PhoneAge.IsChild != _feedback.IsClosed)
            {
                _feedback.IsClosed = !_feedback.IsClosed;
                _stale = true;
            }
            string opened = PhoneAlerts.TakeOpened();
            if (opened.Length == 0) return;
            Say(_screens.OpenNote(opened));
            _stale = true;
#endif
        }

        private void Update()
        {
            Frames.Update();
            if (_panelFailed) MakeNewPanel();
            Notice();
            if (Time.unscaledTime >= _lookAtMemoryAt) LookAtMemory();
            _milliseconds += Time.unscaledDeltaTime * 1000;
            int whole = (int)_milliseconds;
            _milliseconds -= whole;
            _stale |= _screens.Played(whole);
            for (Cue cue = _screens.TakeCue(); cue != Cue.None; cue = _screens.TakeCue()) _sound.Table(cue, _settings.Sounds);
            _sound.Update();
            int synced = _session.SyncCount;

            // With nothing passing, the session still keeps saves and the cloud in step.
            _watch.Restart();
            try
            {
                _session.Update(_screens.HoldsTime ? 0 : whole);
            }
            catch (Exception error)
            {
                // Drawing, buttons and reports go on, so the player can see what is wrong and do something about it.
                Debug.LogException(error);
                if (!_timeFailed) Say("Something went wrong while time passed: " + error.Message);
                _timeFailed = true;
            }
            double passing = _watch.Elapsed.TotalMilliseconds;
            if (passing >= 1) _reports?.Time("letting time pass, when it takes 1 ms or more", passing, 16);
            if (_session.Moment != _moment)
            {
                _moment = _session.Moment;
                _gameMoved = true;
            }
            if (_session.SyncCount != synced) _stale = true;

            Post();
            LookAtNotes();
            var phone = LookAtPhone();
            if (!phone.Equals(_phone))
            {
                if (phone.Item6 != _phone.Keyboard && _root.focusController?.focusedElement is TextField box) ViewDrawer.KeepInSight(box);
                _phone = phone;
                _stale = true;
            }
            if (_toast.Length > 0 && Time.unscaledTime > _toastUntil && !_drawer.IsPressed)
            {
                _toast = "";
                _stale = true;
            }

            // New prices can wait until the finger is up, so a button never changes under it.
            if (_stale || (_gameMoved && !_drawer.IsPressed && Time.unscaledTime >= _drawAgainAt)) Draw();
        }

        /// <summary>
        /// Runs before Unity draws. While a whole number is marked, the first new digit makes the keyboard's text shorter than
        /// what is marked. Unity then tells the keyboard to mark letters it no longer has, which fails halfway through
        /// drawing, and from then on nothing on the screen is drawn right.
        /// </summary>
        private void LateUpdate()
        {
            if (!_keepMarksShort || !(_root.focusController?.focusedElement is TextField box)) return;
            TouchScreenKeyboard? keyboard = box.textEdition.touchScreenKeyboard;
            if (keyboard == null) return;
            int letters = keyboard.text?.Length ?? 0;
            ITextSelection marked = box.textSelection;
            if (Math.Max(marked.cursorIndex, marked.selectIndex) > letters) marked.SelectRange(letters, letters);
        }

        private static bool _keepMarksShort = true; // The trial in a simulator turns it off to see the fault.

        /// <summary>Unity cannot draw on a panel again once drawing broke off halfway. A new one shows the same things.</summary>
        private void MakeNewPanel()
        {
            _panelFailed = false;
            if (_drawer == null || Time.unscaledTime < _nextNewPanel) return;
            _nextNewPanel = Time.unscaledTime + 2;
            _reports?.Count("made a new panel after drawing broke off");
            _drawer.Root.RemoveFromHierarchy();
            DestroyImmediate(GetComponent<UIDocument>());
            Destroy(_panel);
            BuildPanel();
            _root.Add(_drawer.Root);
            _stale = true;
        }

        /// <summary>Sends notes that wait, if it is time to try.</summary>
        private async void Post()
        {
            try
            {
                int sent = _feedback.SentCount;
                await _feedback.UpdateAsync();
                if (_feedback.SentCount != sent) _stale = true;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        // ---- The phone --------------------------------------------------------------------------------------

        private void BuildPanel()
        {
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Theme");
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panel.scale = Scale;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = _panel;
            _root = document.rootVisualElement;
            _root.style.flexGrow = 1;
            _root.style.backgroundColor = (Color)Palette.Of(Ink.Background);
            _root.RegisterCallback<PointerDownEvent>(PutKeyboardAway, TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerDownEvent>(_ => Frames.Smooth(Frames.AfterTouch), TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerMoveEvent>(_ => Frames.Smooth(Frames.AfterTouch), TrickleDown.TrickleDown);
            _root.RegisterCallback<PointerUpEvent>(_ => Frames.Smooth(Frames.AfterTouch), TrickleDown.TrickleDown);
        }

        /// <summary>Pixels per point. Every iPhone since the 12 has three, so sizes match Apple's own apps.</summary>
        private static float Scale
        {
            get
            {
                float narrow = Mathf.Min(Screen.width, Screen.height);
                return narrow / 3 >= 340 && narrow / 3 <= 480 ? 3 : narrow / DesignWidth;
            }
        }

        private static (int, int, Rect, float, bool, float) LookAtPhone() => (Screen.width, Screen.height, Screen.safeArea, AccessibilitySettings.fontScale, AccessibilitySettings.isBoldTextEnabled,
            TouchScreenKeyboard.visible ? Mathf.Max(TouchScreenKeyboard.area.height, PhoneFeel.KeyboardPart * Screen.height) : 0);

        private LayoutOptions Options()
        {
            float scale = Scale;
            Rect safe = _phone.Safe;
            float keyboard = _phone.Keyboard / scale;
            return new LayoutOptions
            {
                Width = _phone.Width / scale, Height = _phone.Height / scale - keyboard, TextScale = _phone.Text > 0 ? _phone.Text : 1, Bold = _phone.Bold,
                Safe = new Edges((_phone.Height - safe.yMax) / scale, (_phone.Width - safe.xMax) / scale, keyboard > 0 ? 0 : safe.yMin / scale, safe.xMin / scale),
            };
        }

        /// <summary>Only a full-screen chart may turn sideways.</summary>
        private void Turn(bool canTurn)
        {
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = Screen.autorotateToLandscapeRight = canTurn;
            Screen.orientation = canTurn ? ScreenOrientation.AutoRotation : ScreenOrientation.Portrait;
            _canTurn = canTurn;
        }

        private void PutKeyboardAway(PointerDownEvent press)
        {
            if (!(_root.focusController?.focusedElement is VisualElement focused)) return;
            for (var at = press.target as VisualElement; at != null; at = at.parent)
            {
                if (at is TextField) return;
            }
            focused.Blur();
        }

        // ---- Taps -------------------------------------------------------------------------------------------

        private async void Tapped(PageButton button)
        {
            if (_busy) return;
            _busy = true;
            if (_settings.Taps) PhoneFeel.Knock();
            _watch.Restart();
            try
            {
                Say(await button.Run());
                _reports?.Time("a tap", _watch.Elapsed.TotalMilliseconds, 100);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Say("Something went wrong: " + error.Message);
            }
            finally
            {
                _busy = false;
            }
            Palette.Choice = _settings.Colors;
            if (_settings.Changed) SaveSettings();
            Draw();
        }

        /// <param name="opens">What a tap opens, or null if a tap only puts the message away.</param>
        private void Say(string message, PageButton? opens = null)
        {
            if (message.Length == 0) return;
            _toast = message;
            _result = null;
            _toastOpens = opens;
            _toastUntil = Time.unscaledTime + ShortestToast + message.Length * SecondsPerLetter;
            if (AssistiveSupport.isScreenReaderEnabled) AssistiveSupport.notificationDispatcher.SendAnnouncement(message);
        }

        private PageButton? Toast()
        {
            if (_toast.Length == 0) return null;
            PageButton? opens = _toastOpens;
            return new PageButton(_toast, _toast, async () =>
            {
                _toast = "";
                return opens == null ? "" : await opens.Run();
            }, opens == null ? ButtonStyle.Second : ButtonStyle.Main);
        }

        // ---- Drawing ----------------------------------------------------------------------------------------

        // On this device every answer is ready at once, so this never waits. Another service might, so it never overlaps.
        private async void Draw()
        {
            if (_drawing) return;
            _drawing = true;
            Frames.Smooth(ShowsAtOnce);
            _stale = _gameMoved = false;
            _drawAgainAt = Time.unscaledTime + SecondsBetweenDrawings;
            _watch.Restart();
            try
            {

                // VoiceOver asks where things are at once, so for a listener nothing moves.
                _drawer.Moves = _screens.TablesMove = _settings.Movement && !PhoneFeel.ReducesMotion && !AssistiveSupport.isScreenReaderEnabled;
                _frame = await _screens.BuildAsync();
                Say(_frame.News, _frame.NewsOpens);
                if (_frame.Result != null)
                {
                    Say(_frame.Result.Words, _frame.NewsOpens);
                    _result = _frame.Result;
                }
                _sound.Show(_frame, _settings.Sounds);
                if (_frame.CanTurn != _canTurn) Turn(_frame.CanTurn);
                _panel.scale = Scale;
                _root.style.paddingBottom = _phone.Keyboard / Scale;
                _root.style.backgroundColor = (Color)Palette.Of(Ink.Background);
                bool changed = _drawer.Show(new PageLayout(Options()).Screen(_frame, Toast(), _toast.Length > 0 ? _result : null, PageButton.Do("Put away", "Put the message away", () => { _toast = ""; return ""; })));
                DescribeForVoiceOver(changed);
                _reports?.Time("page " + _screens.Open, _watch.Elapsed.TotalMilliseconds, 33);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Say("Something went wrong: " + error.Message);
            }
            finally
            {
                _drawing = false;
            }
        }

        // ---- Files ------------------------------------------------------------------------------------------

        private static DeviceSettings ReadSettings()
        {
            try
            {
                return DeviceSettings.Read(File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile) : "");
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogException(error);
                return new DeviceSettings();
            }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(PrivateFolder);
                File.WriteAllText(SettingsFile, _settings.Write());
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogException(error); // Only help and statistics are lost. The runs have their own files and warnings.
            }
        }

        /// <summary>
        /// Replays a game recorded on another computer, then saves, damages and recovers a game. A match
        /// proves this phone calculates the same and keeps saves safe.
        /// </summary>
        private string SelfTest()
        {
            try
            {
                string saved = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "self-test.json"));
                var timer = System.Diagnostics.Stopwatch.StartNew();
                ReplayOutcome outcome = Replay.FromJson(saved).Run(_session.Pack.Settings);
                long replaying = timer.ElapsedMilliseconds;
                string saves = SaveCheck.Run(_session.Pack, Path.Combine(Application.temporaryCachePath, "save-check"));
                string wrong = NumberCheck.Problem();
                if (wrong.Length > 0) return "Self-test FAILED. " + wrong;
                return (outcome.Matched ? "Self-test passed" : "Self-test FAILED. " + outcome.Message) + " in " + replaying + " ms, " + outcome.FinalHash.ToString("x16") + ".\n" + saves;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                return "Self-test FAILED.\n" + error.Message;
            }
        }

        // ---- VoiceOver --------------------------------------------------------------------------------------

        private readonly List<(AccessibilityNode Node, VisualElement Element)> _nodes = new List<(AccessibilityNode, VisualElement)>();
        private List<(View View, VisualElement Element, string Words)> _spoken = new List<(View, VisualElement, string)>();

        /// <param name="changed">True when elements came or went. Otherwise only the words change, so the listener keeps their place.</param>
        private void DescribeForVoiceOver(bool changed)
        {
            if (!AssistiveSupport.isScreenReaderEnabled) return;
            _spoken = _drawer.Spoken();
            bool same = !changed && AssistiveSupport.activeHierarchy != null && _nodes.Count == _spoken.Count;
            for (int i = 0; same && i < _spoken.Count; i++) same = _nodes[i].Element == _spoken[i].Element;
            if (same)
            {
                for (int i = 0; i < _spoken.Count; i++) Describe(_nodes[i].Node, _spoken[i].View, _spoken[i].Words);
                return;
            }
            var hierarchy = new AccessibilityHierarchy();
            _nodes.Clear();
            for (int i = 0; i < _spoken.Count; i++) _nodes.Add((NewNode(hierarchy, i), _spoken[i].Element));
            AssistiveSupport.activeHierarchy = hierarchy;
        }

        private static void Describe(AccessibilityNode node, View view, string words)
        {
            if (node.label != words) node.label = words;
            AccessibilityState state = view.Selected ? AccessibilityState.Selected : AccessibilityState.None;
            if (node.state != state) node.state = state;
        }

        private AccessibilityNode NewNode(AccessibilityHierarchy hierarchy, int index)
        {
            (View view, VisualElement element, string words) = _spoken[index];
            AccessibilityNode node = hierarchy.AddNode(words);
            node.role = view.Role == Role.Heading ? AccessibilityRole.Header : view.Role == Role.Tab ? AccessibilityRole.TabButton : view.Role == Role.Switch ? AccessibilityRole.Toggle
                : view.Role == Role.Field ? AccessibilityRole.TextField : view.Role == Role.Image ? AccessibilityRole.Image : view.Tap != null ? AccessibilityRole.Button : AccessibilityRole.StaticText;
            Describe(node, view, words);
            node.frameGetter = () =>
            {
                Rect box = element.worldBound;
                float scale = Scale;
                return new Rect(box.x * scale, box.y * scale, box.width * scale, box.height * scale);
            };
            if (view.Tap != null || view.Kind == ViewKind.Field)
            {
                node.invoked += () =>
                {
                    // The view may have changed since, so the newest one is asked.
                    if (element is TextField box) box.Focus();
                    else if (index < _spoken.Count && _spoken[index].Element == element && _spoken[index].View.Tap != null) Tapped(_spoken[index].View.Tap!);
                    return true;
                };
            }
            node.focusChanged += (_, focused) =>
            {
                if (focused) element.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(element);
            };
            return node;
        }
    }
}
