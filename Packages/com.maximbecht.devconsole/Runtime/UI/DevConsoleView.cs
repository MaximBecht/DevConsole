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

        private static DevConsoleView instance;

        private VisualElement rootVisualElement;
        private TextField inputField;
        private ScrollView scrollView;
        private VisualElement outputContent;
        private ListView suggestionListView;
        private TooltipController tooltipController;

        private readonly List<string> suggestionList = new List<string>();

        // Application.logMessageReceivedThreaded can fire on any thread; UI Toolkit may only be touched
        // from the main thread, so messages are queued here and drained in Update().
        private readonly ConcurrentQueue<(string message, string stackTrace, LogType type)> pendingLogs = new();

        private StyleEnum<DisplayStyle> rootDisplayStyle;
        private int uiVersion = -1;
        private bool isOpen;
        private int lastToggleFrame = -10;
        private int historyIndex = -1;
        private string historyDraft = string.Empty;

        /// <summary>The active console, if any.</summary>
        public static DevConsoleView Instance => instance;

        public bool IsOpen => isOpen;
        public int LineCount => outputContent?.childCount ?? 0;
        public KeyCode ToggleKey { get => toggleKey; set => toggleKey = value; }
        public int MaxLines { get => maxLines; set => maxLines = Mathf.Max(10, value); }

        /// <summary>Raised when the console opens (true) or closes (false). Use it to pause game input.</summary>
        public event Action<bool> OpenStateChanged;

        internal TextField InputField => inputField;
        internal VisualElement RootElement => rootVisualElement;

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
            scrollView = root.Q<ScrollView>(className: "scrollView");
            outputContent = root.Q<VisualElement>(className: "output");
            suggestionListView = root.Q<ListView>(className: "suggestionListView");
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
            rootVisualElement = null;
            inputField = null;
            scrollView = null;
            outputContent = null;
            suggestionListView = null;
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
            inputField?.schedule.Execute(() => inputField.Focus());
            OpenStateChanged?.Invoke(true);
        }

        public void CloseConsole()
        {
            if (!isOpen) return;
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
            AddConsoleLine("> " + command, type: LogType.Log, extraClass: "console-input");

            var result = DevConsole.Execute(command);
            // Show logs the command itself produced before its result line.
            DrainPendingLogs();
            if (!string.IsNullOrEmpty(result.Message))
            {
                AddConsoleLine(result.Message, type: result.Success ? LogType.Log : LogType.Error);
            }
            return result;
        }

        public void Clear()
        {
            outputContent?.Clear();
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
                    CompleteInput();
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

        internal void CompleteInput()
        {
            string completed = DevConsole.Registry.Complete(inputField.value);
            if (completed != null) SetInput(completed);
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
            suggestionList.Clear();
            suggestionList.AddRange(DevConsole.Registry.Search(evt.newValue));
            suggestionListView?.RefreshItems();
        }

        private void OnEnabledChanged(bool enabled)
        {
            if (!enabled) CloseConsole();
        }

        #endregion

        #region Output

        private void AddConsoleLine(string message, string metadata = "", LogType type = LogType.Log, string extraClass = null)
        {
            if (outputContent == null) return;

            var label = new Label(message);
            label.AddToClassList("console-line");
            if (extraClass != null) label.AddToClassList(extraClass);

            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                case LogType.Assert:
                    label.AddToClassList("console-error");
                    break;
                case LogType.Warning:
                    label.AddToClassList("console-warning");
                    break;
                default:
                    label.AddToClassList("console-info");
                    break;
            }

            while (outputContent.childCount >= maxLines)
            {
                outputContent.RemoveAt(0);
            }
            outputContent.Add(label);

            if (!string.IsNullOrEmpty(metadata) && tooltipController != null)
            {
                tooltipController.AddTooltip(label, metadata);
            }

            // Scroll once the label has been laid out.
            label.schedule.Execute(() => scrollView?.ScrollTo(label));
        }

        private void HandleLog(string logString, string stackTrace, LogType type)
        {
            pendingLogs.Enqueue((logString, stackTrace, type));
        }

        internal void DrainPendingLogs()
        {
            while (pendingLogs.TryDequeue(out var log))
            {
                AddConsoleLine(log.message, log.stackTrace, log.type);
            }
        }

        private void InitSuggestionListView()
        {
            if (suggestionListView == null) return;

            suggestionListView.itemsSource = suggestionList;
            suggestionListView.fixedItemHeight = 22;
            suggestionListView.makeItem = () =>
            {
                var suggestionLabel = new Label();
                suggestionLabel.AddToClassList("suggestion");
                return suggestionLabel;
            };
            suggestionListView.bindItem = (e, i) => ((Label)e).text = suggestionList[i];
            suggestionListView.selectionType = SelectionType.None;
            suggestionListView.focusable = false;
            // Suppress the default "List is empty" label.
            suggestionListView.makeNoneElement = () => null;
            suggestionListView.Rebuild();
        }

        #endregion
    }
}
