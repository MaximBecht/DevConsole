using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
#if ENABLE_INPUT_SYSTEM && DEVCONSOLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DevConsole
{
    [RequireComponent(typeof(UIDocument))]
    public class DevConsole : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDoc;

        [Tooltip("Key that opens and closes the console.")]
        [SerializeField] private KeyCode toggleKey = KeyCode.Slash;

        [Tooltip("Show the console as soon as the scene starts.")]
        [SerializeField] private bool startOpen = false;

        [Tooltip("Mirror Debug.Log / warnings / errors into the console.")]
        [SerializeField] private bool captureUnityLogs = true;

        [Tooltip("Oldest lines are removed beyond this count. Keeps UI Toolkit fast in long sessions.")]
        [Min(10)]
        [SerializeField] private int maxLines = 1000;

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
        private bool isOpen = true;

        public bool IsOpen => isOpen;
        public int LineCount => outputContent?.childCount ?? 0;
        public KeyCode ToggleKey { get => toggleKey; set => toggleKey = value; }
        public int MaxLines { get => maxLines; set => maxLines = Mathf.Max(10, value); }

        /// <summary>Raised when the console opens (true) or closes (false). Use it to pause game input.</summary>
        public event Action<bool> OpenStateChanged;

        private void Awake()
        {
            if (uiDoc == null) uiDoc = GetComponent<UIDocument>();
            tooltipController = GetComponent<TooltipController>();

            rootVisualElement = uiDoc.rootVisualElement;
            rootDisplayStyle = rootVisualElement.style.display;

            inputField = rootVisualElement.Q<TextField>(className: "textField");
            scrollView = rootVisualElement.Q<ScrollView>(className: "scrollView");
            outputContent = rootVisualElement.Q<VisualElement>(className: "output");
            suggestionListView = rootVisualElement.Q<ListView>(className: "suggestionListView");
            InitSuggestionListView();

            if (!startOpen) CloseConsole();
        }

        private void OnEnable()
        {
            if (captureUnityLogs) Application.logMessageReceivedThreaded += HandleLog;
            inputField?.RegisterCallback<KeyDownEvent>(OnKeyDown_InputField, TrickleDown.TrickleDown);
            inputField?.RegisterValueChangedCallback(OnInputChanged);
        }

        private void OnDisable()
        {
            Application.logMessageReceivedThreaded -= HandleLog;
            inputField?.UnregisterCallback<KeyDownEvent>(OnKeyDown_InputField, TrickleDown.TrickleDown);
            inputField?.UnregisterValueChangedCallback(OnInputChanged);
        }

        private void Update()
        {
            DrainPendingLogs();

            if (WasTogglePressedThisFrame())
            {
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
            if (isOpen) return;
            rootVisualElement.style.display = rootDisplayStyle;
            isOpen = true;
            inputField?.schedule.Execute(() => inputField.Focus());
            OpenStateChanged?.Invoke(true);
        }

        public void CloseConsole()
        {
            if (!isOpen) return;
            rootVisualElement.style.display = DisplayStyle.None;
            isOpen = false;
            OpenStateChanged?.Invoke(false);
        }

        /// <summary>Executes a command as if it was typed and echoes the result.</summary>
        public string Submit(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;

            AddConsoleLine("> " + command, type: LogType.Log, extraClass: "console-input");
            string returnMsg = ConsoleParameterManager.HandleCommand(command);
            // Show logs the command itself produced before its result line.
            DrainPendingLogs();
            if (!string.IsNullOrEmpty(returnMsg))
            {
                AddConsoleLine(returnMsg, type: LogType.Log);
            }
            return returnMsg;
        }

        public void Clear()
        {
            outputContent?.Clear();
        }

        #endregion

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
                case KeyCode.LeftAlt: return Key.LeftAlt;
                case KeyCode.RightAlt: return Key.RightAlt;
            }

            string name = keyCode.ToString();
            if (name.StartsWith("Alpha", StringComparison.Ordinal)) name = "Digit" + name.Substring(5);
            else if (name.StartsWith("Keypad", StringComparison.Ordinal)) name = "Numpad" + name.Substring(6);

            return Enum.TryParse(name, ignoreCase: true, out Key key) ? key : Key.None;
        }
#endif

        private void OnInputChanged(ChangeEvent<string> evt)
        {
            RemoveAllSuggestions();
            foreach (var result in ConsoleParameterManager.SearchParameters(evt.newValue))
            {
                suggestionList.Add(result);
            }
            suggestionListView?.RefreshItems();
        }

        private void OnKeyDown_InputField(KeyDownEvent ev)
        {
            if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)
            {
                string inputString = inputField.value;
                inputField.value = string.Empty;
                Submit(inputString);
                inputField.schedule.Execute(() => inputField.Focus());
            }
        }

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
            suggestionListView.fixedItemHeight = 16;
            suggestionListView.makeItem = () =>
            {
                var suggestionLabel = new Label();
                suggestionLabel.AddToClassList("suggestion");
                return suggestionLabel;
            };
            suggestionListView.bindItem = (e, i) => ((Label)e).text = suggestionList[i];
            suggestionListView.selectionType = SelectionType.Single;
            // Suppress the default "List is empty" label.
            suggestionListView.makeNoneElement = () => null;
            suggestionListView.Rebuild();
        }

        private void RemoveAllSuggestions()
        {
            suggestionList.Clear();
            suggestionListView?.RefreshItems();
        }
    }
}
