using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM && DEVCONSOLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// The in-game console window (UI Toolkit). Put the DevConsole prefab into your first scene; it
    /// survives scene loads and removes itself in builds where <see cref="DevConsole.IsAvailable"/> is false.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public class DevConsoleView : MonoBehaviour
    {
        [SerializeField] private PanelRenderer panelRenderer;

        [Tooltip("Key that opens and closes the console. Backquote is the key below Esc (^ on German layouts).")]
        [SerializeField] private KeyCode toggleKey = KeyCode.BackQuote;

        [Tooltip("Show the console as soon as the scene starts.")]
        [SerializeField] private bool startOpen = false;

        [Tooltip("Keep the console alive across scene loads (a second instance destroys itself).")]
        [SerializeField] private bool persistAcrossScenes = true;

        [Tooltip("Mirror Debug.Log / warnings / errors into the console.")]
        [SerializeField] private bool captureUnityLogs = true;

        [Tooltip("Oldest lines are removed beyond this count. Keeps UI Toolkit fast in long sessions.")]
        [Min(10)]
        [SerializeField] private int maxLines = 1000;

        [Tooltip("A message that arrives again right after itself (same type, text and stack trace) adds to a ×N count on its line instead of taking a new one.")]
        [SerializeField] private bool collapseRepeats = true;

        // Text layout cost grows with length; a huge message would stall every frame its row is
        // rebuilt. The entry keeps the full message, only the displayed text is cut.
        internal const int MaxDisplayChars = 10_000;

        // The output follows new lines while it is scrolled to within this many pixels of the bottom.
        internal const float AttachThreshold = 4f;

        // The suggestion list is as tall as its rows, at most this many; the rest scroll.
        internal const int MaxVisibleSuggestions = 10;
        internal const float SuggestionRowHeight = 22f;

        private static DevConsoleView instance;

        private VisualElement rootVisualElement;
        private TextField inputField;
        private ListView outputListView;
        private ScrollView outputScrollView;
        private Button newLinesPill;
        private ListView suggestionListView;
        private SlimScroller outputScroller;
        private SlimScroller suggestionScroller;
        private TooltipController tooltipController;

        private readonly List<CommandSuggestion> suggestionList = new List<CommandSuggestion>();

        // The suggestions belong to what the user typed. Tab accepts the highlighted one; once one is
        // accepted (cycling), Tab / Shift+Tab move on through the same list instead of searching for
        // the inserted name. acceptedInput is the text that put in, so its change event is not taken
        // for typing.
        private int highlightedSuggestion = -1;
        private bool cyclingSuggestions;
        private string acceptedInput;
        private ConsoleBuffer<ConsoleEntry> entries;

        // Application.logMessageReceivedThreaded can fire on any thread; UI Toolkit may only be touched
        // from the main thread, so messages are queued here and drained in Update().
        private readonly ConcurrentQueue<(string message, string stackTrace, LogType type)> pendingLogs = new();

        private StyleEnum<DisplayStyle> rootDisplayStyle;
        private int uiVersion = -1;
        private bool isOpen;
        private int lastToggleFrame = -10;
        private int historyIndex = -1;
        private string historyDraft = string.Empty;
        private bool outputDirty;
        private bool outputRefreshScheduled;

        // Sticky scrolling. While following, the list shows the buffer and stays scrolled to its end.
        // Once the user scrolls up it shows a frozen copy instead (see StopFollowingOutput), so lines
        // trimmed by maxLines do not pull the text being read away. The pill counts the new lines.
        private bool followOutput = true;
        private readonly List<ConsoleEntry> frozenOutput = new List<ConsoleEntry>();
        private readonly List<ConsoleEntry> droppedSinceRefresh = new List<ConsoleEntry>();
        private int unseenLines;
        private int shownUnseenLines = -1;
        private float heldScrollValue;
        private bool scrollHoldScheduled;
        private int scrollHoldChecks;
        private bool adjustingScroll;
        private bool pointerScrolling;
        private int wheelFrame = -1;
        private int wheelDirection;
        private float wheelStartValue;

        /// <summary>The active console, if any.</summary>
        public static DevConsoleView Instance => instance;

        public bool IsOpen => isOpen;
        public int LineCount => Entries.Count;
        public KeyCode ToggleKey { get => toggleKey; set => toggleKey = value; }

        public int MaxLines
        {
            get => maxLines;
            set
            {
                maxLines = Mathf.Max(10, value);
                if (entries != null && entries.Capacity != maxLines)
                {
                    for (int i = 0; i < entries.Count - maxLines; i++) OnDropped(entries[i]);
                    entries.Capacity = maxLines;
                    MarkOutputDirty();
                }
            }
        }

        /// <summary>
        /// While true, a message equal to the line before it (type, text and stack trace) raises that
        /// line's ×N count instead of adding a line. Only consecutive messages collapse, so the output
        /// keeps the order things happened in. Lines already collapsed stay so when it is turned off.
        /// </summary>
        public bool CollapseRepeats { get => collapseRepeats; set => collapseRepeats = value; }

        /// <summary>Raised when the console opens (true) or closes (false). Use it to pause game input.</summary>
        public event Action<bool> OpenStateChanged;

        internal TextField InputField => inputField;
        internal VisualElement RootElement => rootVisualElement;
        internal ListView OutputListView => outputListView;
        internal Button NewLinesPill => newLinesPill;
        internal ListView SuggestionListView => suggestionListView;
        internal SlimScroller OutputScroller => outputScroller;
        internal SlimScroller SuggestionScroller => suggestionScroller;

        /// <summary>True while the output follows new lines; false once the user scrolled up.</summary>
        internal bool IsFollowingOutput => followOutput;

        /// <summary>Lines that arrived since the user scrolled up (the number on the pill).</summary>
        internal int UnseenLineCount => unseenLines;

        /// <summary>The output, oldest first; at most <see cref="MaxLines"/> entries.</summary>
        internal ConsoleBuffer<ConsoleEntry> Entries => entries ??= new ConsoleBuffer<ConsoleEntry>(Mathf.Max(10, maxLines));

        private void Awake()
        {
            if (!DevConsole.IsAvailable)
            {
                Destroy(gameObject);
                return;
            }
            if (persistAcrossScenes)
            {
                if (instance != null && instance != this)
                {
                    Destroy(gameObject);
                    return;
                }
                if (transform.parent == null) DontDestroyOnLoad(gameObject);
            }
            instance = this;

            if (panelRenderer == null) panelRenderer = GetComponent<PanelRenderer>();
            tooltipController = GetComponent<TooltipController>();

            isOpen = startOpen && DevConsole.Enabled;
            // The visual tree is built (and rebuilt when the UXML or PanelSettings change) by the
            // PanelRenderer, which hands the new root to this callback.
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        // Applies an Inspector change of maxLines during Play Mode to the existing buffer.
        private void OnValidate()
        {
            if (entries != null) MaxLines = maxLines;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (panelRenderer != null) panelRenderer.UnregisterUIReloadCallback(OnUIReload);
            UnbindUI();
        }

        private void OnEnable()
        {
            if (panelRenderer == null) return; // destroyed in Awake

            if (captureUnityLogs) Application.logMessageReceivedThreaded += HandleLog;
            DevConsole.ClearRequested += Clear;
            DevConsole.EnabledChanged += OnEnabledChanged;
        }

        private void OnDisable()
        {
            Application.logMessageReceivedThreaded -= HandleLog;
            DevConsole.ClearRequested -= Clear;
            DevConsole.EnabledChanged -= OnEnabledChanged;
        }

        private void OnUIReload(PanelRenderer renderer, VisualElement root, int version)
        {
            if (version == uiVersion) return; // same tree, already bound
            uiVersion = version;

            UnbindUI();
            rootVisualElement = root;
            rootDisplayStyle = root.style.display;

            inputField = root.Q<TextField>(className: "textField");
            outputListView = root.Q<ListView>(className: "output");
            suggestionListView = root.Q<ListView>(className: "suggestionListView");
            newLinesPill = root.Q<Button>(className: "new-lines-pill");
            if (newLinesPill != null) newLinesPill.clicked += FollowOutput;
            InitOutputListView();
            InitSuggestionListView();

            if (inputField != null)
            {
                inputField.RegisterCallback<KeyDownEvent>(OnKeyDown_InputField, TrickleDown.TrickleDown);
                inputField.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
                inputField.RegisterValueChangedCallback(OnInputChanged);
            }

            root.style.display = isOpen ? rootDisplayStyle : DisplayStyle.None;
            if (isOpen) inputField?.schedule.Execute(() => inputField.Focus());
        }

        private void UnbindUI()
        {
            if (inputField != null)
            {
                inputField.UnregisterCallback<KeyDownEvent>(OnKeyDown_InputField, TrickleDown.TrickleDown);
                inputField.UnregisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
                inputField.UnregisterValueChangedCallback(OnInputChanged);
            }
            CloseEntryMenu();
            hideToast = null;
            if (outputScrollView != null) UnregisterOutputScrollCallbacks();
            outputScroller?.Detach();
            suggestionScroller?.Detach();
            suggestionListView?.UnregisterCallback<WheelEvent>(OnSuggestionWheel);
            outputScroller = null;
            suggestionScroller = null;
            if (newLinesPill != null) newLinesPill.clicked -= FollowOutput;
            rootVisualElement = null;
            inputField = null;
            outputListView = null;
            outputScrollView = null;
            newLinesPill = null;
            shownUnseenLines = -1;
            scrollHoldScheduled = false;
            pointerScrolling = false;
            suggestionListView = null;
            outputRefreshScheduled = false;
        }

        private void Update()
        {
            DrainPendingLogs();

            if (DevConsole.Enabled && WasTogglePressedThisFrame())
            {
                lastToggleFrame = Time.frameCount;
                Toggle();
            }
        }

        #region Public API

        public void Toggle()
        {
            if (isOpen) CloseConsole();
            else OpenConsole();
        }

        public void OpenConsole()
        {
            if (isOpen || !DevConsole.Enabled) return;
            if (rootVisualElement != null) rootVisualElement.style.display = rootDisplayStyle;
            isOpen = true;
            // Lines that arrived while closed were only stored; show them now.
            ScheduleOutputRefresh();
            inputField?.schedule.Execute(() => inputField.Focus());
            OpenStateChanged?.Invoke(true);
        }

        public void CloseConsole()
        {
            if (!isOpen) return;
            CloseEntryMenu();
            if (rootVisualElement != null) rootVisualElement.style.display = DisplayStyle.None;
            isOpen = false;
            inputField?.Blur();
            OpenStateChanged?.Invoke(false);
        }

        /// <summary>Executes a line as if it was typed: echoes it, records history and prints the result.</summary>
        public CommandResult Submit(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return CommandResult.Ok(string.Empty);

            historyIndex = -1;
            DevConsole.AddToHistory(command);
            // The user wants to see the result.
            FollowOutput();
            // Logs queued earlier this frame belong before the echo, not between it and the result.
            DrainPendingLogs();
            AddLine("> " + command, null, LogType.Log, isInput: true);

            var result = DevConsole.Execute(command);
            // Show logs the command itself produced before its result line.
            DrainPendingLogs();
            if (!string.IsNullOrEmpty(result.Message))
            {
                AddLine(result.Message, null, result.Success ? LogType.Log : LogType.Error);
            }
            return result;
        }

        public void Clear()
        {
            Entries.Clear();
            droppedSinceRefresh.Clear();
            FollowOutput();
        }

        #endregion

        #region Input

        private bool WasTogglePressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM && DEVCONSOLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            Key key = KeyCodeToKey(toggleKey);
            return key != Key.None && keyboard[key].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(toggleKey);
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM && DEVCONSOLE_INPUT_SYSTEM
        internal static Key KeyCodeToKey(KeyCode keyCode)
        {
            switch (keyCode)
            {
                case KeyCode.None: return Key.None;
                case KeyCode.BackQuote: return Key.Backquote;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.KeypadEnter: return Key.NumpadEnter;
                case KeyCode.LeftControl: return Key.LeftCtrl;
                case KeyCode.RightControl: return Key.RightCtrl;
            }

            string name = keyCode.ToString();
            if (name.StartsWith("Alpha", StringComparison.Ordinal)) name = "Digit" + name.Substring(5);
            else if (name.StartsWith("Keypad", StringComparison.Ordinal)) name = "Numpad" + name.Substring(6);

            return Enum.TryParse(name, ignoreCase: true, out Key key) ? key : Key.None;
        }
#endif

        private void OnKeyDown_InputField(KeyDownEvent ev)
        {
            // The toggle key would otherwise type its character ('`', '^', ...) into the field. The text
            // event may arrive a frame after Update() saw the key, hence the one-frame window.
            if (ev.keyCode == toggleKey || (ev.character != '\0' && Time.frameCount - lastToggleFrame <= 1))
            {
                Swallow(ev);
                return;
            }

            switch (ev.keyCode)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    string inputString = inputField.value;
                    SetInput(string.Empty);
                    Submit(inputString);
                    inputField.schedule.Execute(() => inputField.Focus());
                    Swallow(ev);
                    return;
                case KeyCode.UpArrow:
                    HistoryPrevious();
                    Swallow(ev);
                    return;
                case KeyCode.DownArrow:
                    HistoryNext();
                    Swallow(ev);
                    return;
                case KeyCode.Tab:
                    CycleSuggestions(ev.shiftKey ? -1 : 1);
                    Swallow(ev);
                    return;
            }

            // Text events for Tab/Enter come separately with keyCode None.
            if (ev.character == '\t' || ev.character == '\n' || ev.character == '\r') Swallow(ev);
        }

        // Tab / arrows also produce navigation events that would move focus out of the field.
        private void OnNavigationMove(NavigationMoveEvent ev) => Swallow(ev);

        private void Swallow(EventBase ev)
        {
            ev.StopImmediatePropagation();
            inputField.focusController?.IgnoreEvent(ev);
        }

        internal void HistoryPrevious()
        {
            var history = DevConsole.History;
            if (history.Count == 0) return;

            if (historyIndex < 0)
            {
                historyDraft = inputField.value;
                historyIndex = history.Count;
            }
            historyIndex = Mathf.Max(0, historyIndex - 1);
            SetInput(history[historyIndex]);
        }

        internal void HistoryNext()
        {
            if (historyIndex < 0) return;

            var history = DevConsole.History;
            historyIndex++;
            if (historyIndex >= history.Count)
            {
                historyIndex = -1;
                SetInput(historyDraft);
            }
            else
            {
                SetInput(history[historyIndex]);
            }
        }

        /// <summary>The suggestion Tab accepts, or -1 while there are none.</summary>
        internal int HighlightedSuggestion => highlightedSuggestion;

        /// <summary>
        /// Tab (step 1) and Shift+Tab (step -1). The first press accepts the highlighted suggestion;
        /// further presses move the highlight by <paramref name="step"/>, wrapping around, and accept it.
        /// </summary>
        internal void CycleSuggestions(int step)
        {
            int count = suggestionList.Count;
            if (count == 0) return;
            int index = cyclingSuggestions
                ? ((highlightedSuggestion + step) % count + count) % count
                : Mathf.Clamp(highlightedSuggestion, 0, count - 1);
            AcceptSuggestion(index);
        }

        /// <summary>
        /// Puts the suggestion's command into the input in place of the typed command word, keeping
        /// any arguments, and highlights it. The list stays as it is, so Tab goes on from there.
        /// </summary>
        internal void AcceptSuggestion(int index)
        {
            if (inputField == null || index < 0 || index >= suggestionList.Count) return;
            cyclingSuggestions = true;
            HighlightSuggestion(index);
            acceptedInput = CommandRegistry.ReplaceCommandWord(inputField.value, suggestionList[index].Name);
            SetInput(acceptedInput);
        }

        private void HighlightSuggestion(int index)
        {
            highlightedSuggestion = index;
            if (suggestionListView == null) return;
            suggestionListView.RefreshItems();
            if (index >= 0) suggestionListView.ScrollToItem(index);
        }

        // Clicking the list takes the focus from the field; it has to be set again, after the click.
        private void FocusInput()
        {
            // The field itself, not the member: the UI may be unbound before this runs.
            var field = inputField;
            field.schedule.Execute(() =>
            {
                if (field.panel == null) return;
                field.Focus();
                int end = field.value.Length;
                field.SelectRange(end, end);
            });
        }

        private void SetInput(string text)
        {
            inputField.value = text;
            int end = text.Length;
            inputField.SelectRange(end, end);
            inputField.schedule.Execute(() => inputField.SelectRange(end, end));
        }

        private void OnInputChanged(ChangeEvent<string> evt)
        {
            if (acceptedInput != null && evt.newValue == acceptedInput) return; // a suggestion was put in
            acceptedInput = null;
            cyclingSuggestions = false;

            suggestionList.Clear();
            suggestionList.AddRange(DevConsole.Registry.Suggest(evt.newValue));
            highlightedSuggestion = suggestionList.Count > 0 ? 0 : -1;
            if (suggestionListView == null) return;
            // USS shrinks it further when less space is left under the console (flex-shrink).
            suggestionListView.style.height = Mathf.Min(suggestionList.Count, MaxVisibleSuggestions) * SuggestionRowHeight;
            suggestionListView.RefreshItems();
            suggestionListView.Q<ScrollView>().scrollOffset = Vector2.zero;
        }

        private void OnEnabledChanged(bool enabled)
        {
            if (!enabled) CloseConsole();
        }

        #endregion

        #region Output

        private void AddLine(string message, string stackTrace, LogType type, bool isInput = false)
        {
            Append(message, stackTrace, type, isInput);
            MarkOutputDirty();
        }

        private void Append(string message, string stackTrace, LogType type, bool isInput = false)
        {
            // A repeat only changes the count on the newest line, which every view of the output
            // shares (the buffer and the frozen copy hold the same entry): no line is added or trimmed,
            // and the "new" count stays, as nothing new is there to scroll to.
            var buffer = Entries;
            if (collapseRepeats && buffer.Count > 0)
            {
                var last = buffer[buffer.Count - 1];
                if (last.IsRepeatOf(message, stackTrace, type, isInput))
                {
                    last.AddRepeat();
                    return;
                }
            }

            var entry = new ConsoleEntry(message, stackTrace, type, isInput);
            if (buffer.Add(entry, out var dropped)) OnDropped(dropped);
            if (!followOutput)
            {
                unseenLines++;
                if (frozenOutput.Count < FrozenOutputLimit) frozenOutput.Add(entry);
            }
        }

        // Remembers lines trimmed while the list still shows them, so that scrolling up right now
        // can freeze exactly what is on screen (see StopFollowingOutput).
        private void OnDropped(ConsoleEntry dropped)
        {
            if (followOutput && isOpen && outputListView != null) droppedSinceRefresh.Add(dropped);
        }

        // While scrolled up, new lines are kept up to MaxLines more than the buffer holds.
        private int FrozenOutputLimit => 2 * maxLines;

        // The list view is refreshed and scrolled at most once per panel update, however many lines
        // arrived, and not at all while the console is closed.
        private void MarkOutputDirty()
        {
            outputDirty = true;
            if (isOpen) ScheduleOutputRefresh();
            UpdateNewLinesPill();
        }

        private void ScheduleOutputRefresh()
        {
            if (!outputDirty || outputRefreshScheduled || outputListView == null) return;
            outputRefreshScheduled = true;
            outputListView.schedule.Execute(RefreshOutput);
        }

        private void RefreshOutput()
        {
            outputRefreshScheduled = false;
            if (!outputDirty || outputListView == null) return;
            outputDirty = false;
            droppedSinceRefresh.Clear();

            adjustingScroll = true;
            outputListView.RefreshItems();
            adjustingScroll = false;
            // When scrolled up nothing else is needed: the frozen copy only grows below the view.
            if (followOutput && Entries.Count > 0)
            {
                adjustingScroll = true;
                outputListView.ScrollToItem(Entries.Count - 1);
                adjustingScroll = false;
            }
        }

        /// <summary>Scrolls to the newest line and follows new lines again (the pill does this).</summary>
        internal void FollowOutput()
        {
            if (!followOutput)
            {
                followOutput = true;
                SetOutputSource(Entries);
                frozenOutput.Clear();
            }
            unseenLines = 0;
            outputDirty = true;
            if (isOpen) ScheduleOutputRefresh();
            UpdateNewLinesPill();
        }

        // Switches the list to a copy of what it shows: the lines trimmed since its last refresh plus
        // the buffer. From here on lines are only appended to the copy, never removed from its top, so
        // the line being read keeps its index and its place on screen.
        private void StopFollowingOutput()
        {
            followOutput = false;
            unseenLines = 0;
            frozenOutput.Clear();
            frozenOutput.AddRange(droppedSinceRefresh);
            droppedSinceRefresh.Clear();
            var buffer = Entries;
            for (int i = 0; i < buffer.Count; i++) frozenOutput.Add(buffer[i]);
            SetOutputSource(frozenOutput);
            UpdateNewLinesPill();
        }

        private void SetOutputSource(System.Collections.IList source)
        {
            if (outputListView == null || outputListView.itemsSource == source) return;
            adjustingScroll = true;
            outputListView.itemsSource = source; // refreshes the items
            adjustingScroll = false;
        }

        // Only the user's own scrolling (wheel, scroll bar, touch drag) attaches or detaches. The list
        // view also moves the scroller itself while it refreshes, which must not count.
        private void RegisterOutputScrollCallbacks()
        {
            outputScrollView.verticalScroller.valueChanged += OnOutputScrolled;
            outputScrollView.RegisterCallback<WheelEvent>(OnOutputWheel, TrickleDown.TrickleDown);
            outputScrollView.RegisterCallback<PointerDownEvent>(OnOutputPointerDown, TrickleDown.TrickleDown);
            outputScrollView.RegisterCallback<PointerUpEvent>(OnOutputPointerUp, TrickleDown.TrickleDown);
            outputScrollView.RegisterCallback<PointerCancelEvent>(OnOutputPointerUp, TrickleDown.TrickleDown);
        }

        private void UnregisterOutputScrollCallbacks()
        {
            outputScrollView.verticalScroller.valueChanged -= OnOutputScrolled;
            outputScrollView.UnregisterCallback<WheelEvent>(OnOutputWheel, TrickleDown.TrickleDown);
            outputScrollView.UnregisterCallback<PointerDownEvent>(OnOutputPointerDown, TrickleDown.TrickleDown);
            outputScrollView.UnregisterCallback<PointerUpEvent>(OnOutputPointerUp, TrickleDown.TrickleDown);
            outputScrollView.UnregisterCallback<PointerCancelEvent>(OnOutputPointerUp, TrickleDown.TrickleDown);
        }

        // Runs before the scroll view applies the wheel; OnOutputScrolled acts once the scroller moved.
        // In the same frame the list may move the scroller too (pulling it back down, see
        // HoldUserScroll), so only movement in the wheel's direction counts as the user's.
        private void OnOutputWheel(WheelEvent evt)
        {
            if (evt.delta.y == 0) return;
            wheelFrame = Time.frameCount;
            wheelDirection = evt.delta.y > 0 ? 1 : -1;
            wheelStartValue = outputScrollView.verticalScroller.value;
        }

        private void OnOutputPointerDown(PointerDownEvent evt)
        {
            // A mouse scrolls with the scroll bar only; touch and pen also drag the content.
            if (evt.pointerType != UnityEngine.UIElements.PointerType.mouse || outputScrollView.verticalScroller.Contains(evt.target as VisualElement))
            {
                pointerScrolling = true;
            }
        }

        private void OnOutputPointerUp(EventBase evt)
        {
            if (!pointerScrolling) return;
            pointerScrolling = false;
            OnUserScrolled();
        }

        private void OnOutputScrolled(float value)
        {
            if (adjustingScroll || !isOpen) return;

            if (pointerScrolling)
            {
                OnUserScrolled();
            }
            else if (wheelFrame == Time.frameCount && (value - wheelStartValue) * wheelDirection > 0)
            {
                if (wheelDirection < 0 && followOutput && !IsOutputAtBottom()) StopFollowingOutput();
                else if (wheelDirection > 0 && !followOutput && IsOutputAtBottom()) FollowOutput();
            }
            else
            {
                return; // moved by the list, not by the user
            }

            if (!followOutput) HoldUserScroll(value);
        }

        private void OnUserScrolled()
        {
            bool atBottom = IsOutputAtBottom();
            if (atBottom && !followOutput) FollowOutput();
            else if (!atBottom && followOutput) StopFollowingOutput();
        }

        // While following, every refresh calls ListView.ScrollToItem, which keeps the list forced to
        // the newest item until its next layout update. A scroll that arrives before then is applied
        // and then silently undone: the view jumps back down. This is the scroll position the user
        // chose; RestoreUserScroll puts it back over the next few frames until the list keeps it.
        private void HoldUserScroll(float value)
        {
            heldScrollValue = value;
            scrollHoldChecks = 0;
            if (scrollHoldScheduled) return;
            scrollHoldScheduled = true;
            outputListView.schedule.Execute(RestoreUserScroll);
        }

        private void RestoreUserScroll()
        {
            scrollHoldScheduled = false;
            if (followOutput || outputScrollView == null) return;
            var scroller = outputScrollView.verticalScroller;
            if (Mathf.Abs(scroller.value - heldScrollValue) >= 0.5f && heldScrollValue <= scroller.highValue)
            {
                adjustingScroll = true;
                outputScrollView.scrollOffset = new Vector2(outputScrollView.scrollOffset.x, heldScrollValue);
                adjustingScroll = false;
            }
            if (++scrollHoldChecks < 5)
            {
                scrollHoldScheduled = true;
                outputListView.schedule.Execute(RestoreUserScroll);
            }
        }

        private bool IsOutputAtBottom()
        {
            var scroller = outputScrollView.verticalScroller;
            return scroller.value >= scroller.highValue - AttachThreshold;
        }

        private void UpdateNewLinesPill()
        {
            if (newLinesPill == null) return;
            bool show = !followOutput && unseenLines > 0;
            newLinesPill.EnableInClassList("new-lines-pill--visible", show);
            if (show && unseenLines != shownUnseenLines)
            {
                shownUnseenLines = unseenLines;
                newLinesPill.text = $"↓ {unseenLines:N0} new";
            }
        }

        // Application.logMessageReceivedThreaded handler; any thread. Internal so tests can feed it directly.
        internal void HandleLog(string logString, string stackTrace, LogType type)
        {
            pendingLogs.Enqueue((logString, stackTrace, type));
        }

        internal void DrainPendingLogs()
        {
            bool any = false;
            while (pendingLogs.TryDequeue(out var log))
            {
                Append(log.message, log.stackTrace, log.type);
                any = true;
            }
            if (any) MarkOutputDirty();
        }

        private void InitOutputListView()
        {
            if (outputListView == null) return;

            outputListView.itemsSource = followOutput ? Entries : frozenOutput;
            outputListView.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            outputListView.selectionType = SelectionType.None;
            outputListView.focusable = false;
            outputListView.makeNoneElement = () => null;
            outputListView.makeItem = MakeOutputRow;
            outputListView.bindItem = BindOutputRow;

            outputScrollView = outputListView.Q<ScrollView>();
            outputScrollView.scrollDecelerationRate = 0.135f;
            outputScrollView.elasticity = 0.1f;
            RegisterOutputScrollCallbacks();
            outputScroller = SlimScroller.Attach(outputScrollView);

            adjustingScroll = true;
            outputListView.Rebuild();
            adjustingScroll = false;
            outputDirty = true;
            if (isOpen) ScheduleOutputRefresh();
            UpdateNewLinesPill();
        }

        /// <summary>
        /// One output line: a marker (a small chevron on lines with a stack trace), the message, a ×N
        /// badge while it repeated, and under it the stack trace while it is expanded. Rows are
        /// recycled; Entry is the one shown.
        /// </summary>
        internal sealed class OutputRow : VisualElement
        {
            public readonly VisualElement Marker = new VisualElement();
            public readonly Label Message = new Label();
            public readonly Label Trace = new Label();
            public readonly Label RepeatCount = new Label();
            public ConsoleEntry Entry;

            public OutputRow()
            {
                AddToClassList("console-row");
                var line = new VisualElement();
                line.AddToClassList("console-row__line");
                Marker.AddToClassList("console-marker");
                var chevron = new VisualElement { pickingMode = PickingMode.Ignore };
                chevron.AddToClassList("console-marker__chevron");
                Marker.Add(chevron);
                Message.AddToClassList("console-line");
                Trace.AddToClassList("console-trace");
                // Traces are full of "<Start>b__0" and "<filename unknown>", which are not tags.
                Trace.enableRichText = false;
                RepeatCount.AddToClassList("console-count");
                RepeatCount.enableRichText = false;
                line.Add(Marker);
                line.Add(Message);
                line.Add(RepeatCount);
                Add(line);
                Add(Trace);
            }
        }

        private VisualElement MakeOutputRow()
        {
            var row = new OutputRow();
            // Rows are recycled, so these read whatever entry the row shows when they fire.
            tooltipController?.AddTooltip(row.Message, () => row.Entry?.CallingFrame?.ShortText);
            row.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 1 || row.Entry == null) return;
                OpenEntryMenu(row.Entry, row, evt.position);
                evt.StopPropagation();
            });
            row.Marker.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || row.Entry == null || !row.Entry.HasStackTrace) return;
                SetStackTraceExpanded(row.Entry, !row.Entry.StackTraceExpanded);
                evt.StopPropagation();
            });
            row.Trace.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || row.Entry == null) return;
                SetStackTraceExpanded(row.Entry, false);
                evt.StopPropagation();
            });
            return row;
        }

        private void BindOutputRow(VisualElement element, int index)
        {
            var row = (OutputRow)element;
            var entry = (ConsoleEntry)outputListView.itemsSource[index];
            var label = row.Message;
            row.Entry = entry;
            label.userData = entry;
            label.text = Shorten(entry.Message);
            label.EnableInClassList("console-input", entry.IsInput);
            label.EnableInClassList("console-error", entry.IsError);
            label.EnableInClassList("console-warning", entry.IsWarning);
            label.EnableInClassList("console-info", !entry.IsError && !entry.IsWarning);

            bool repeated = entry.Count > 1;
            row.RepeatCount.EnableInClassList("console-count--visible", repeated);
            row.RepeatCount.EnableInClassList("console-count--error", entry.IsError);
            row.RepeatCount.EnableInClassList("console-count--warning", entry.IsWarning);
            row.RepeatCount.text = repeated ? $"×{entry.Count:N0}" : string.Empty;

            bool expanded = entry.HasStackTrace && entry.StackTraceExpanded;
            row.Marker.EnableInClassList("console-marker--visible", entry.HasStackTrace);
            row.Marker.EnableInClassList("console-marker--expanded", expanded);
            row.Trace.EnableInClassList("console-trace--visible", expanded);
            // Only build the trace's text while it shows: most rows never expand.
            row.Trace.text = expanded ? Shorten(entry.StackTrace) : string.Empty;
        }

        private static string Shorten(string text) => text.Length <= MaxDisplayChars
            ? text
            : text.Substring(0, MaxDisplayChars) + $" … [{text.Length - MaxDisplayChars:N0} more characters]";

        #region Entry menu (right-click) and inline stack traces

        /// <summary>One entry of a line's right-click menu; a null action is a separator.</summary>
        internal readonly struct EntryMenuItem
        {
            public readonly string Name;
            public readonly Action Action;

            public EntryMenuItem(string name, Action action)
            {
                Name = name;
                Action = action;
            }

            public bool IsSeparator => Action == null;
        }

        internal const string CopyMessageItem = "Copy message";
        internal const string CopyWithStackTraceItem = "Copy message with stack trace";
        internal const string ShowStackTraceItem = "Show stack trace";
        internal const string HideStackTraceItem = "Hide stack trace";
        internal const string OpenSourceItem = "Open source";

        // How long "Copied" shows, in milliseconds.
        internal const long CopiedToastDuration = 1200;

        private GenericDropdownMenu openMenu;
        private Vector2 menuPosition; // panel space; "Copied" shows there
        private IVisualElementScheduledItem hideToast;

        /// <summary>
        /// The menu entries for a line, in order. Copy always takes the whole message, once, with
        /// "(repeated N×)" after it when it collapsed.
        /// </summary>
        internal List<EntryMenuItem> GetEntryMenuItems(ConsoleEntry entry)
        {
            var items = new List<EntryMenuItem>
            {
                new EntryMenuItem(CopyMessageItem, () => CopyToClipboard(entry.MessageForCopy)),
            };
            if (!entry.HasStackTrace) return items;

            items.Add(new EntryMenuItem(CopyWithStackTraceItem, () => CopyToClipboard(entry.MessageWithStackTrace)));
            items.Add(new EntryMenuItem(null, null));
            items.Add(entry.StackTraceExpanded
                ? new EntryMenuItem(HideStackTraceItem, () => SetStackTraceExpanded(entry, false))
                : new EntryMenuItem(ShowStackTraceItem, () => SetStackTraceExpanded(entry, true)));
#if UNITY_EDITOR
            if (TryGetSourcePath(entry, out string path, out int line))
            {
                string name = $"{OpenSourceItem} ({System.IO.Path.GetFileName(path)}:{line})";
                items.Add(new EntryMenuItem(name, () => UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(path, line)));
            }
#endif
            return items;
        }

#if UNITY_EDITOR
        // Trace paths are relative to the project ("Assets/...", "./Library/PackageCache/...") or absolute.
        internal static bool TryGetSourcePath(ConsoleEntry entry, out string path, out int line)
        {
            path = null;
            line = 0;
            if (!(entry.SourceFrame is TraceFrame frame)) return false;
            try
            {
                string full = System.IO.Path.GetFullPath(frame.File);
                if (!System.IO.File.Exists(full)) return false;
                path = full;
                line = frame.Line;
                return true;
            }
            catch (Exception)
            {
                return false; // not a valid path
            }
        }
#endif

        private void OpenEntryMenu(ConsoleEntry entry, VisualElement target, Vector2 panelPosition)
        {
            CloseEntryMenu();
            tooltipController?.Hide();

            var menu = new GenericDropdownMenu();
            foreach (var item in GetEntryMenuItems(entry))
            {
                if (item.IsSeparator) menu.AddSeparator(string.Empty);
                else menu.AddItem(item.Name, false, item.Action);
            }
            menu.onClose += () =>
            {
                // CloseEntryMenu (console closed or torn down) clears openMenu first: no refocus then.
                if (openMenu != menu) return;
                openMenu = null;
                if (isOpen && inputField != null) FocusInput();
            };
            openMenu = menu;
            menuPosition = panelPosition;
            menu.DropDown(new Rect(panelPosition, Vector2.zero), target, DropdownMenuSizeMode.Content);
            // The menu is added next to the console's tree, outside the element that carries
            // DevConsole.uss, so it gets the console's style sheets and the class they style it by.
            var top = MenuTop(menu);
            if (top != null)
            {
                top.AddToClassList("console-menu");
                for (var e = target; e != null && e != target.panel?.visualTree; e = e.parent)
                {
                    for (int i = 0; i < e.styleSheets.count; i++) top.styleSheets.Add(e.styleSheets[i]);
                }
            }
        }

        /// <summary>True while a line's right-click menu is open.</summary>
        internal bool IsEntryMenuOpen => openMenu != null;

        // The menu lives in the panel, not in the console, so closing the console has to take it away.
        private void CloseEntryMenu()
        {
            if (openMenu == null) return;
            var menu = openMenu;
            openMenu = null;
            MenuTop(menu)?.RemoveFromHierarchy();
        }

        // The menu's outermost element (.unity-base-dropdown), which covers the panel while it is open.
        private static VisualElement MenuTop(GenericDropdownMenu menu)
        {
            VisualElement top = menu.contentContainer;
            while (top != null && !top.ClassListContains("unity-base-dropdown")) top = top.parent;
            return top;
        }

        internal void CopyToClipboard(string text)
        {
            ConsoleClipboard.Copy(text);
            ShowCopiedToast();
        }

        private void ShowCopiedToast()
        {
            var toast = rootVisualElement?.Q<Label>(className: "copied-toast");
            if (toast == null) return;
            var area = toast.parent;
            Vector2 local = area.WorldToLocal(menuPosition);
            toast.style.left = Mathf.Clamp(local.x + 12, 0, Mathf.Max(0, area.layout.width - 80));
            toast.style.top = Mathf.Clamp(local.y - 8, 0, Mathf.Max(0, area.layout.height - 28));
            toast.AddToClassList("copied-toast--visible");
            hideToast?.Pause();
            hideToast = toast.schedule.Execute(() => toast.RemoveFromClassList("copied-toast--visible")).StartingIn(CopiedToastDuration);
        }

        /// <summary>Shows or hides the stack trace under its line.</summary>
        internal void SetStackTraceExpanded(ConsoleEntry entry, bool expanded)
        {
            if (entry == null || !entry.HasStackTrace || entry.StackTraceExpanded == expanded) return;
            entry.StackTraceExpanded = expanded;
            if (outputListView == null) return;

            int index = outputListView.itemsSource.IndexOf(entry);
            if (index < 0) return;
            // The row changes height; the list measures it again when it is rebound.
            adjustingScroll = true;
            outputListView.RefreshItem(index);
            adjustingScroll = false;
            // Attached at the bottom, it stays there. Scrolled up, the rows above keep their height,
            // so the clicked line keeps its place.
            if (followOutput)
            {
                outputDirty = true;
                if (isOpen) ScheduleOutputRefresh();
            }
            else
            {
                HoldUserScroll(outputScrollView.verticalScroller.value);
            }
        }

        #endregion

        private void InitSuggestionListView()
        {
            if (suggestionListView == null) return;

            suggestionListView.itemsSource = suggestionList;
            suggestionListView.fixedItemHeight = SuggestionRowHeight;
            suggestionListView.style.height = 0;
            suggestionListView.makeItem = MakeSuggestionRow;
            suggestionListView.bindItem = BindSuggestionRow;
            suggestionListView.selectionType = SelectionType.None;
            suggestionListView.focusable = false;
            // Suppress the default "List is empty" label.
            suggestionListView.makeNoneElement = () => null;
            suggestionScroller = SlimScroller.Attach(suggestionListView.Q<ScrollView>());
            suggestionListView.RegisterCallback<WheelEvent>(OnSuggestionWheel);
            suggestionListView.Rebuild();
        }

        private VisualElement MakeSuggestionRow()
        {
            var label = new Label();
            label.AddToClassList("suggestion");
            // Rows are recycled; userData holds the index of the suggestion the row shows.
            label.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || label.userData is not int index) return;
                AcceptSuggestion(index);
                FocusInput();
                evt.StopPropagation();
            });
            return label;
        }

        private void BindSuggestionRow(VisualElement element, int index)
        {
            var label = (Label)element;
            label.userData = index;
            label.text = suggestionList[index].Text;
            label.EnableInClassList("suggestion--highlighted", index == highlightedSuggestion);
        }

        // The scroll view lets the wheel through once it reaches an end, so it would bubble on to
        // the console and the game. The list keeps it.
        private static void OnSuggestionWheel(WheelEvent evt) => evt.StopPropagation();

        #endregion
    }
}
