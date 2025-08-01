using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DevConsole
{
    // Todo: Add loading out/in old messages, if more than 5000 msgs have to be visualized.
    // Chunk size? = 1000?
    // Max message size to be displayed == 5000? (x5 chunks?)
    public class DevConsole : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDoc;

        private VisualElement rootVisualElement;
        private TextField inputField;
        private ScrollView scrollView;
        private VisualElement outputContent;
        private ListView suggestionListView;

        private List<string> suggestionList = new List<string>();

        private string output = "";
        private string stack = "";

        Dictionary<string, string> metadata = new Dictionary<string, string>();

        private string FieldParameter = "";


        StyleEnum<DisplayStyle> rootDisplayStyle;
        bool isOpen = true;

        private void Awake()
        {
            rootVisualElement = uiDoc.rootVisualElement;
            rootDisplayStyle = rootVisualElement.style.display;

            inputField = rootVisualElement.Q<TextField>(className: "textField");
            scrollView = rootVisualElement.Q<ScrollView>(className: "scrollView");
            outputContent = rootVisualElement.Q<VisualElement>(className: "output");
            suggestionListView = rootVisualElement.Q<ListView>(className: "suggestionListView");
            InitSuggestionListView();
        }

        private void Start()
        {
            Type t = FieldParameter.GetType();
            t.GetField("FieldParameter");
        }

        private void Update()
        {
            // Toggle Console Open/Close
            if (Input.GetKeyDown("/"))
            {
                if (isOpen)
                {
                    CloseConsole();
                    int itemsSourceCount = suggestionListView.itemsSource.Count;
                    Debug.Log($"suggestions found: {itemsSourceCount}");
                }
                else 
                {
                    OpenConsole();
                }
            }
        }

        private void OnEnable()
        {
            Application.logMessageReceivedThreaded += HandleLog;
            inputField.RegisterCallback<KeyDownEvent>(OnKeyDown_InputField, TrickleDown.TrickleDown);
            inputField.RegisterCallback<ChangeEvent<string>>((evt) =>
            {
                string searchTerm = inputField.value;
                var searchResult = ConsoleParameterManager.SearchParameters(searchTerm);

                RemoveAllSuggestions();
                foreach (var result in searchResult)
                {
                    AddSuggestion("", result);
                }
            });
        }
        void OnDisable()
        {
            Application.logMessageReceivedThreaded -= HandleLog;
        }

        private void OnKeyDown_InputField(KeyDownEvent ev)
        {
            if (ev.keyCode == KeyCode.Return)
            {
                string inputString = inputField.value;

                // check if console parameter command, and execute
                string returnMsg = ConsoleParameterManager.HandleCommand(inputString);

                // Also get type and display correctly
                AddConsoleLine(returnMsg, type: LogType.Warning);
            }
        }

        private void AddConsoleLine(string message, string metadata = "", LogType type = LogType.Log)
        {
            string guid = Guid.NewGuid().ToString();
            AddMetadata(guid, metadata);
            var label = new Label(message);
            label.name = guid;
            label.AddToClassList("console-line");

            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                    label.AddToClassList("console-error");
                    break;
                case LogType.Warning:
                    label.AddToClassList("console-warning");
                    break;
                case LogType.Log:
                default:
                    label.AddToClassList("console-info");
                    break;
            }
            outputContent?.Add(label);

            if (!string.IsNullOrEmpty(metadata))
            {
                this.GetComponent<TooltipController>().AddTooltip(guid, metadata);
            }

            DelayedScroll(scrollView, label);
        }
        private IEnumerator ScrollLater(ScrollView list, VisualElement item)
        {
            yield return new WaitForEndOfFrame();
            list.ScrollTo(item);
        }
        public virtual void DelayedScroll(ScrollView list, VisualElement item)
        {
            StartCoroutine(ScrollLater(list, item));
        }


        void HandleLog(string logString, string stackTrace, LogType type)
        {
            output = logString;
            stack = stackTrace;

            AddConsoleLine(logString, stackTrace, type);
        }

        private void AddMetadata(string guid, string data)
        {
            metadata.Add(guid, data);
        }

        private void OpenConsole()
        {
            if (!isOpen)
            {
                rootVisualElement.style.display = rootDisplayStyle;
                isOpen = true;
            }
        }

        private void CloseConsole()
        {
            if (isOpen)
            {
                rootVisualElement.style.display = DisplayStyle.None;
                isOpen = false;
            }
        }

        private void InitSuggestionListView()
        {
            // The "makeItem" function is called when the
            // ListView needs more items to render.
            Func<VisualElement> makeItem = () =>
            {
                Label suggestionLabel = new Label();
                suggestionLabel.AddToClassList("suggestion");
                return suggestionLabel;
            };

            // As the user scrolls through the list, the ListView object
            // recycles elements created by the "makeItem" function,
            // and invoke the "bindItem" callback to associate
            // the element with the matching data item (specified as an index in the list).
            Action<VisualElement, int> bindItem = (e, i) => (e as Label).text = suggestionList[i];

            // Provide the list view with an explicit height for every row
            // so it can calculate how many items to actually display
            const int itemHeight = 16;

            ListView listView = suggestionListView;
            listView.itemsSource = suggestionList;
            listView.fixedItemHeight = itemHeight;
            listView.makeItem = makeItem;
            listView.bindItem = bindItem;
            listView.selectionType = SelectionType.Single;

            // Single click triggers "selectionChanged" with the selected items. (f.k.a. "onSelectionChange")
            // Use "selectedIndicesChanged" to get the indices of the selected items instead. (f.k.a. "onSelectedIndicesChange")
            listView.selectionChanged += objects => Debug.Log($"Selected: {string.Join(", ", objects)}");

            // Double-click triggers "itemsChosen" with the selected items. (f.k.a. "onItemsChosen")
            listView.itemsChosen += objects => Debug.Log($"Double-clicked: {string.Join(", ", objects)}");

            listView.makeNoneElement = () =>
            {
                // Return null to suppress the empty message Label("List is empty") completely
                return null;
            };

            listView.Rebuild();
        }


        private void AddSuggestion(string guid, string suggestion)
        {
            var itemsSourceCount = suggestionList.Count;
            suggestionList.Add(suggestion);
            suggestionListView.RefreshItems();
            suggestionListView.ScrollToItem(itemsSourceCount);
            Debug.Log($"suggestions found: {itemsSourceCount}");
        }

        private void RemoveSuggestion(string guid, string suggestion)
        {
            var itemsSourceCount = suggestionListView.itemsSource.Count;
            List<string> markedForDeletion = new List<string>();

            Debug.Assert(itemsSourceCount == suggestionList.Count);

            foreach (string existingSuggestion in suggestionList)
            {
                if (existingSuggestion.Equals(suggestion))
                {
                    markedForDeletion.Add(existingSuggestion);
                }
            }

            foreach (string markedElement in markedForDeletion)
            {
                suggestionList.Remove(markedElement);
            }
            suggestionListView.RefreshItems();
            suggestionListView.ScrollToItem(itemsSourceCount);
            Debug.Log($"suggestions found: {itemsSourceCount}");
        }

        private void RemoveAllSuggestions()
        {
            var itemsSourceCount = suggestionListView.itemsSource.Count;
            Debug.Assert(itemsSourceCount == suggestionList.Count);

            suggestionList.Clear();
            suggestionListView.RefreshItems();
            suggestionListView.ScrollToItem(itemsSourceCount);
        }
    }
}
