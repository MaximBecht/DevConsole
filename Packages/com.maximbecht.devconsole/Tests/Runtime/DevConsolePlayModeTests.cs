using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MaximBecht.DevConsole.Tests
{
    public class PlayModeHealth : MonoBehaviour
    {
        [ConsoleParameter("pm_health", "Test health")] public int health = 77;
        [ConsoleMethod("pm_heal")] public void Heal(int amount = 5) => health += amount;
    }

    public static class PlayModeStatics
    {
        public static int pings;
        [ConsoleMethod("pm_static_ping")] public static void Ping() => pings++;
    }

    /// <summary>End-to-end tests against the prefab that ships in the package.</summary>
    public class DevConsolePlayModeTests
    {
        public const string PrefabPath = "Packages/com.maximbecht.devconsole/Runtime/Prefabs/DevConsole.prefab";

        private GameObject prefab;
        private GameObject consoleObject;
        private DevConsoleView view;

        private string[] Lines => view.Entries.Select(e => e.Message).ToArray();

        // Rows the list view has actually built and laid out (only the visible part of the output).
        private Label[] RenderedRows => view.OutputListView.Query<Label>(className: "console-line").ToList()
            .Where(l => l.resolvedStyle.display == DisplayStyle.Flex && l.userData != null).ToArray();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            DevConsole.ResetForTests();
            prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, $"Prefab missing at {PrefabPath}");
            consoleObject = Object.Instantiate(prefab);
            view = consoleObject.GetComponent<DevConsoleView>();
            yield return null; // let the PanelRenderer build its tree
#else
            Assert.Ignore("Prefab-based tests run in the Editor only.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var v in Object.FindObjectsByType<DevConsoleView>(FindObjectsInactive.Include)) Object.Destroy(v.gameObject);
            foreach (var h in Object.FindObjectsByType<PlayModeHealth>(FindObjectsInactive.Include)) Object.Destroy(h.gameObject);
            yield return null;
            DevConsole.ResetForTests();
        }

        [Test]
        public void Prefab_StartsClosed_WithBackquoteToggle()
        {
            Assert.IsFalse(view.IsOpen);
            Assert.AreEqual(KeyCode.BackQuote, view.ToggleKey);
            Assert.AreSame(view, DevConsoleView.Instance);
        }

        [Test]
        public void Toggle_OpensAndClosesAndRaisesEvent()
        {
            bool? last = null;
            view.OpenStateChanged += open => last = open;

            view.Toggle();
            Assert.IsTrue(view.IsOpen);
            Assert.AreEqual(true, last);

            view.Toggle();
            Assert.IsFalse(view.IsOpen);
            Assert.AreEqual(false, last);
        }

        [Test]
        public void Disabled_ConsoleCannotOpen_AndClosesWhenDisabled()
        {
            view.OpenConsole();
            DevConsole.Enabled = false;
            Assert.IsFalse(view.IsOpen);

            view.OpenConsole();
            Assert.IsFalse(view.IsOpen);

            DevConsole.Enabled = true;
            view.OpenConsole();
            Assert.IsTrue(view.IsOpen);
        }

        [UnityTest]
        public IEnumerator SecondInstance_DestroysItself()
        {
            var second = Object.Instantiate(prefab);
            yield return null;
            Assert.IsTrue(second == null, "duplicate console should be destroyed");
            Assert.AreSame(view, DevConsoleView.Instance);
        }

        [UnityTest]
        public IEnumerator DebugLog_IsMirroredIntoConsole()
        {
            Debug.Log("hello from test");
            yield return null;
            CollectionAssert.Contains(Lines, "hello from test");
        }

        [UnityTest]
        public IEnumerator LogFromBackgroundThread_IsShownOnMainThread()
        {
            Task.Run(() => Debug.Log("from worker")).Wait();
            yield return null;
            CollectionAssert.Contains(Lines, "from worker");
        }

        [UnityTest]
        public IEnumerator Submit_RunsCommandOnSceneObject()
        {
            var go = new GameObject("Hero", typeof(PlayModeHealth));
            DevConsole.Register(go.GetComponent<PlayModeHealth>());
            yield return null;

            Assert.AreEqual("pm_health = 77 - Test health", view.Submit("pm_health").Message);
            view.Submit("pm_heal");
            Assert.AreEqual(82, go.GetComponent<PlayModeHealth>().health);
            CollectionAssert.Contains(Lines, "> pm_heal");
            CollectionAssert.Contains(Lines, "pm_heal executed");
        }

        [Test]
        public void FailedCommand_IsShownAsError()
        {
            view.Submit("does_not_exist");
            Assert.IsTrue(view.Entries.Last().IsError);
        }

        [UnityTest]
        public IEnumerator Output_RendersOnlyVisibleRows_ScrolledToNewest()
        {
            view.OpenConsole();
            for (int i = 0; i < 1000; i++) Debug.Log(i % 3 == 0 ? "warning-ish " + i : "row " + i);
            view.Submit("does_not_exist");
            for (int f = 0; f < 5; f++) yield return null;

            var rows = RenderedRows;
            Assert.Greater(rows.Length, 0, "some rows are rendered");
            Assert.Less(rows.Length, 100, "only the visible rows are built");

            var newest = rows.OrderByDescending(r => r.worldBound.yMax).First();
            Assert.AreSame(view.Entries.Last(), newest.userData, "the view follows the newest line");
            Assert.IsTrue(newest.ClassListContains("console-error"));
            Assert.IsFalse(newest.ClassListContains("console-info"), "recycled rows drop their old style");
        }

        [UnityTest]
        public IEnumerator Output_LinesLoggedWhileClosed_AppearWhenOpened()
        {
            Debug.Log("logged while closed");
            yield return null;
            view.OpenConsole();
            for (int f = 0; f < 3; f++) yield return null;
            CollectionAssert.Contains(RenderedRows.Select(r => r.text).ToArray(), "logged while closed");
        }

        [Test]
        public void Submit_EchoComesAfterLogsQueuedEarlierThisFrame()
        {
            Debug.Log("logged before submit");
            view.Submit("echo result");
            CollectionAssert.AreEqual(new[] { "logged before submit", "> echo result", "result" }, Lines.Skip(Lines.Length - 3).ToArray());
        }

        [Test]
        public void Output_LoweringMaxLines_KeepsNewest()
        {
            for (int i = 0; i < 30; i++) view.Submit("echo line" + i);
            view.MaxLines = 10;
            Assert.AreEqual(10, view.LineCount);
            Assert.AreEqual("line29", Lines.Last());
        }

        [UnityTest]
        public IEnumerator SceneObjects_AreRegisteredWhenTheirSceneLoads()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("DevConsoleTestScene");
            var go = new GameObject("Late", typeof(PlayModeHealth));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            yield return null;

            Assert.AreEqual(2, DevConsole.RegisterScene(scene), "pm_health + pm_heal");
            Assert.AreEqual("pm_health set to 1", DevConsole.Execute("pm_health 1").Message);
            Assert.AreEqual(1, go.GetComponent<PlayModeHealth>().health);

            yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        }

        [Test]
        public void StaticCommands_FromGameAssemblies_AreDiscovered()
        {
            DevConsole.RegisterStaticCommands();
            PlayModeStatics.pings = 0;
            Assert.IsTrue(view.Submit("pm_static_ping").Success);
            Assert.AreEqual(1, PlayModeStatics.pings);
        }

        [Test]
        public void ClearCommand_EmptiesOutput()
        {
            view.Submit("echo something");
            Assert.Greater(view.LineCount, 0);
            view.Submit("clear");
            Assert.AreEqual(0, view.LineCount);
        }

        [Test]
        public void History_UpAndDownWalkThroughPreviousCommands()
        {
            view.Submit("echo one");
            view.Submit("echo two");
            view.InputField.value = "draft";

            view.HistoryPrevious();
            Assert.AreEqual("echo two", view.InputField.value);
            view.HistoryPrevious();
            Assert.AreEqual("echo one", view.InputField.value);
            view.HistoryPrevious();
            Assert.AreEqual("echo one", view.InputField.value, "stays at the oldest entry");

            view.HistoryNext();
            Assert.AreEqual("echo two", view.InputField.value);
            view.HistoryNext();
            Assert.AreEqual("draft", view.InputField.value, "returns to what was being typed");
        }

        [UnityTest]
        public IEnumerator Keys_TabCompletesAndArrowsRecallHistory()
        {
            view.OpenConsole();
            yield return null;
            view.Submit("echo recalled");

            view.InputField.value = "hist";
            SendKey(KeyCode.Tab);
            Assert.AreEqual("history ", view.InputField.value);

            view.InputField.value = "story";
            SendKey(KeyCode.Tab);
            Assert.AreEqual("history ", view.InputField.value, "also a name that only contains the word");

            SendKey(KeyCode.UpArrow);
            Assert.AreEqual("echo recalled", view.InputField.value);

            SendKey(KeyCode.Return);
            Assert.AreEqual(string.Empty, view.InputField.value);
            Assert.AreEqual("recalled", Lines.Last());
        }

        [UnityTest]
        public IEnumerator Output_IsCappedAtMaxLines()
        {
            view.MaxLines = 50;
            for (int i = 0; i < 200; i++) Debug.Log("spam " + i);
            yield return null;

            Assert.AreEqual(50, view.LineCount);
            Assert.AreEqual("spam 199", Lines.Last());
        }

        #region Sticky scrolling

        private ScrollView OutputScroll => view.OutputListView.Q<ScrollView>();

        // The row at the top edge of the viewport and its top, relative to the viewport.
        private (ConsoleEntry entry, float top) TopVisibleRow()
        {
            float viewportTop = OutputScroll.contentViewport.worldBound.yMin;
            var row = RenderedRows.Where(r => r.worldBound.yMax > viewportTop + 0.5f).OrderBy(r => r.worldBound.yMin).First();
            return ((ConsoleEntry)row.userData, row.worldBound.yMin - viewportTop);
        }

        private Label RowOf(ConsoleEntry entry) => RenderedRows.FirstOrDefault(r => r.userData == entry);

        private bool NewestIsVisible()
        {
            var row = RowOf(view.Entries.Last());
            return row != null && row.worldBound.yMax <= OutputScroll.contentViewport.worldBound.yMax + 1f;
        }

        private static string Message(int i, bool mixedHeights) =>
            mixedHeights && i % 7 == 0 ? $"multi {i}\nsecond line\nthird line" : "spam " + i;

        private IEnumerator OpenWithLines(int count, bool mixedHeights = false)
        {
            view.MaxLines = 200;
            view.OpenConsole();
            for (int i = 0; i < count; i++) view.HandleLog(Message(i, mixedHeights), "", LogType.Log);
            for (int f = 0; f < 5; f++) yield return null;
        }

        // Scrolls the way the user does, with the mouse wheel (positive pixels scroll up).
        private void Wheel(float pixels)
        {
            var imgui = new Event { type = EventType.ScrollWheel, delta = new Vector2(0, -pixels / OutputScroll.mouseWheelScrollSize) };
            using (var wheel = WheelEvent.GetPooled(imgui))
            {
                wheel.target = OutputScroll.contentViewport;
                OutputScroll.contentViewport.SendEvent(wheel);
            }
        }

        private IEnumerator ScrollUp(float pixels)
        {
            Wheel(pixels);
            for (int f = 0; f < 3; f++) yield return null;
        }

        [UnityTest]
        public IEnumerator Output_FollowsNewLines_WhileAtTheBottom([Values(false, true)] bool mixedHeights)
        {
            yield return OpenWithLines(300, mixedHeights);
            int counter = 300;
            for (int f = 0; f < 60; f++)
            {
                for (int i = 0; i < 10; i++) view.HandleLog(Message(counter++, mixedHeights), "", LogType.Log);
                yield return null;
                Assert.IsTrue(view.IsFollowingOutput, $"still attached in frame {f}");
            }
            yield return null;
            Assert.IsTrue(NewestIsVisible(), "the newest line is visible");
        }

        [UnityTest]
        public IEnumerator Output_ScrolledUp_StaysPut_WhileOldLinesAreTrimmed([Values(false, true)] bool mixedHeights)
        {
            yield return OpenWithLines(300, mixedHeights);
            yield return ScrollUp(400);
            Assert.IsFalse(view.IsFollowingOutput, "scrolling up detaches");

            var (anchor, top) = TopVisibleRow();
            int counter = 300;
            float maxDrift = 0;
            for (int f = 0; f < 60; f++)
            {
                // 200 max lines: every frame trims 5 lines from the top.
                for (int i = 0; i < 5; i++) view.HandleLog(Message(counter++, mixedHeights), "", LogType.Log);
                yield return null;
                var row = RowOf(anchor);
                Assert.IsNotNull(row, $"the line being read is still shown in frame {f}");
                maxDrift = Mathf.Max(maxDrift, Mathf.Abs(row.worldBound.yMin - OutputScroll.contentViewport.worldBound.yMin - top));
            }
            TestContext.WriteLine($"max drift {maxDrift:0.0} px");
            Assert.Less(maxDrift, 1f, "the line being read does not move");
            Assert.AreEqual(200, view.LineCount, "the buffer itself is still capped");
            Assert.IsFalse(view.IsFollowingOutput);
            Assert.AreEqual(300, view.UnseenLineCount);
            Assert.IsTrue(view.NewLinesPill.ClassListContains("new-lines-pill--visible"));
            StringAssert.Contains("300 new", view.NewLinesPill.text);
        }

        [UnityTest]
        public IEnumerator Output_ScrollingUpWhileLinesStream_StaysUp()
        {
            yield return OpenWithLines(300, mixedHeights: true);
            int counter = 300;
            for (int f = 0; f < 20; f++)
            {
                for (int i = 0; i < 10; i++) view.HandleLog(Message(counter++, true), "", LogType.Log);
                if (f == 10) Wheel(200); // the same frame new lines arrive
                yield return null;
            }
            Assert.IsFalse(view.IsFollowingOutput, "scrolling up while lines stream in detaches");

            var (anchor, top) = TopVisibleRow();
            for (int f = 0; f < 20; f++)
            {
                for (int i = 0; i < 10; i++) view.HandleLog(Message(counter++, true), "", LogType.Log);
                yield return null;
                var row = RowOf(anchor);
                Assert.IsNotNull(row, $"the line being read is still shown in frame {f}");
                Assert.AreEqual(top, row.worldBound.yMin - OutputScroll.contentViewport.worldBound.yMin, 1f, $"no drift in frame {f}");
            }
        }

        [UnityTest]
        public IEnumerator Output_PillClick_ScrollsToNewestAndFollowsAgain()
        {
            yield return OpenWithLines(300);
            yield return ScrollUp(400);
            for (int i = 0; i < 5; i++) view.HandleLog("after scroll " + i, "", LogType.Log);
            yield return null;
            Assert.IsTrue(view.NewLinesPill.ClassListContains("new-lines-pill--visible"));

            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = view.NewLinesPill;
                view.NewLinesPill.SendEvent(submit);
            }
            for (int f = 0; f < 3; f++) yield return null;

            Assert.IsTrue(view.IsFollowingOutput);
            Assert.AreEqual(0, view.UnseenLineCount);
            Assert.IsFalse(view.NewLinesPill.ClassListContains("new-lines-pill--visible"));
            Assert.IsTrue(NewestIsVisible());

            // Scrolling up right afterwards is not pulled back to the bottom.
            yield return ScrollUp(200);
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsFalse(view.IsFollowingOutput);
            Assert.Less(OutputScroll.scrollOffset.y, OutputScroll.verticalScroller.highValue - 100f);
        }

        [UnityTest]
        public IEnumerator Output_ScrollingBackToTheBottom_FollowsAgain()
        {
            yield return OpenWithLines(300);
            yield return ScrollUp(400);
            Assert.IsFalse(view.IsFollowingOutput);

            Wheel(-10_000);
            yield return null;
            Assert.IsTrue(view.IsFollowingOutput);

            view.HandleLog("arrives at the bottom", "", LogType.Log);
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsTrue(NewestIsVisible());
        }

        [UnityTest]
        public IEnumerator Output_Submit_FollowsAgain()
        {
            yield return OpenWithLines(300);
            yield return ScrollUp(400);
            Assert.IsFalse(view.IsFollowingOutput);

            view.Submit("echo shown");
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsTrue(view.IsFollowingOutput);
            Assert.IsNotNull(RowOf(view.Entries.Last()),
                $"newest row rendered; offset {OutputScroll.scrollOffset.y:0.0} of {OutputScroll.verticalScroller.highValue:0.0}, rows " +
                string.Join(", ", RenderedRows.OrderBy(r => r.worldBound.yMin).Select(r => $"{r.text}@{r.worldBound.yMin:0}")));
            Assert.AreEqual("shown", RowOf(view.Entries.Last()).text);
            Assert.IsTrue(NewestIsVisible());
        }

        #endregion

        #region Scroll bars

        private Scroller OutputBar => OutputScroll.verticalScroller;
        private VisualElement Thumb(Scroller bar) => bar.Q(className: "unity-base-slider__dragger");

        [UnityTest]
        public IEnumerator Scrollbars_AreSlim_WithoutButtons_AndNeverOverText()
        {
            yield return OpenWithLines(300, mixedHeights: true);
            view.HandleLog("long " + new string('x', 2000), "", LogType.Log);
            for (int f = 0; f < 3; f++) yield return null;

            foreach (var bar in new[] { OutputBar, view.SuggestionListView.Q<ScrollView>().verticalScroller })
            {
                Assert.IsTrue(bar.ClassListContains(SlimScroller.ClassName));
                Assert.AreEqual(DisplayStyle.None, bar.lowButton.resolvedStyle.display, "no arrow buttons");
                Assert.AreEqual(DisplayStyle.None, bar.highButton.resolvedStyle.display, "no arrow buttons");
            }
            Assert.AreEqual(6f, OutputBar.layout.width, 0.5f);
            Assert.AreEqual(6f, Thumb(OutputBar).layout.width, 0.5f);
            Assert.AreEqual(DisplayStyle.None, OutputScroll.horizontalScroller.resolvedStyle.display, "no horizontal scroll bar");

            float barLeft = OutputBar.worldBound.xMin;
            Assert.IsNotEmpty(RenderedRows);
            foreach (var row in RenderedRows)
            {
                Assert.LessOrEqual(row.worldBound.xMax, barLeft, $"'{row.text.Substring(0, 10)}' ends before the bar");
            }
            Assert.Greater(RowOf(view.Entries.Last()).worldBound.height, 40f, "the long line wraps");
        }

        [UnityTest]
        public IEnumerator Scrollbar_BrightensWhileScrolling_ThenDims()
        {
            yield return OpenWithLines(300);
            float idleAlpha = Thumb(OutputBar).resolvedStyle.backgroundColor.a;
            Assert.IsFalse(view.OutputScroller.IsActive, "idle at first");
            Assert.Greater(idleAlpha, 0.1f, "dimmed, not hidden");

            // New lines scroll the output, but that is not the user scrolling.
            for (int i = 0; i < 20; i++) view.HandleLog("more " + i, "", LogType.Log);
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsFalse(view.OutputScroller.IsActive, "following new lines does not light the bar");

            yield return ScrollUp(200);
            Assert.IsTrue(view.OutputScroller.IsActive, "lit while scrolling");
            yield return new WaitForSecondsRealtime(0.3f); // the colour transition
            Assert.Greater(Thumb(OutputBar).resolvedStyle.backgroundColor.a, idleAlpha + 0.2f, "brighter than idle");

            yield return new WaitForSecondsRealtime(SlimScroller.ActiveHoldMs / 1000f + 0.3f);
            Assert.IsFalse(view.OutputScroller.IsActive, "dims again shortly after");
        }

        [UnityTest]
        public IEnumerator Scrollbar_ShowsNoThumb_WhenNothingToScroll_ButKeepsItsGutter()
        {
            view.OpenConsole();
            view.HandleLog("only line", "", LogType.Log);
            for (int f = 0; f < 3; f++) yield return null;

            Assert.AreEqual(Visibility.Hidden, Thumb(OutputBar).resolvedStyle.visibility);
            Assert.AreEqual(6f, OutputBar.layout.width, 0.5f, "the gutter stays reserved");

            yield return OpenWithLines(300);
            Assert.AreEqual(Visibility.Visible, Thumb(OutputBar).resolvedStyle.visibility);
        }

        #endregion

        #region Suggestions

        private ScrollView SuggestionScroll => view.SuggestionListView.Q<ScrollView>();

        private IEnumerator TypeWithMatches(int matches)
        {
            // Its own prefix per call, so a second call does not also match the first one's commands.
            for (int i = 0; i < matches; i++) DevConsole.AddCommand($"sg{matches}_{i:00}", () => { });
            view.OpenConsole();
            yield return null;
            view.InputField.value = $"sg{matches}_";
            for (int f = 0; f < 3; f++) yield return null;
        }

        private void WheelSuggestions(float pixels)
        {
            var imgui = new Event { type = EventType.ScrollWheel, delta = new Vector2(0, pixels / SuggestionScroll.mouseWheelScrollSize) };
            using (var wheel = WheelEvent.GetPooled(imgui))
            {
                wheel.target = SuggestionScroll.contentViewport;
                SuggestionScroll.contentViewport.SendEvent(wheel);
            }
        }

        [UnityTest]
        public IEnumerator Suggestions_FitTheirRows_AtMostTen()
        {
            yield return TypeWithMatches(3);
            Assert.AreEqual(3 * DevConsoleView.SuggestionRowHeight, view.SuggestionListView.layout.height, 0.5f, "as tall as its rows");

            yield return TypeWithMatches(40);
            Assert.AreEqual(40, view.SuggestionListView.itemsSource.Count);
            Assert.AreEqual(DevConsoleView.MaxVisibleSuggestions * DevConsoleView.SuggestionRowHeight,
                view.SuggestionListView.layout.height, 0.5f, "capped at ten rows");
            Assert.Greater(SuggestionScroll.verticalScroller.highValue, 0f, "the rest can be scrolled to");

            view.InputField.value = string.Empty;
            for (int f = 0; f < 3; f++) yield return null;
            Assert.AreEqual(0f, view.SuggestionListView.layout.height, 0.5f, "takes no space without suggestions");
        }

        [UnityTest]
        public IEnumerator Suggestions_StayOnScreen_WhenLittleSpaceIsLeftUnderTheConsole()
        {
            yield return TypeWithMatches(40);
            var console = view.RootElement.Q(className: "console");
            console.style.height = view.RootElement.layout.height - 60f;
            for (int f = 0; f < 3; f++) yield return null;

            Assert.AreEqual(view.RootElement.layout.height - 60f, console.layout.height, 0.5f, "the console keeps its height");
            Assert.AreEqual(60f, view.SuggestionListView.layout.height, 0.5f, "the list takes only the space left");
            Assert.LessOrEqual(view.SuggestionListView.worldBound.yMax, view.RootElement.worldBound.yMax + 0.5f);
            Assert.Greater(SuggestionScroll.verticalScroller.highValue, 0f, "and scrolls");
        }

        [UnityTest]
        public IEnumerator Suggestions_WheelScrollsTheList_AndStopsThere()
        {
            yield return TypeWithMatches(40);
            int leaked = 0;
            EventCallback<WheelEvent> count = _ => leaked++;
            view.RootElement.RegisterCallback(count);
            float outputBefore = OutputScroll.scrollOffset.y;

            WheelSuggestions(100);
            yield return null;
            Assert.Greater(SuggestionScroll.scrollOffset.y, 0f, "the wheel scrolls the list");
            Assert.IsTrue(view.SuggestionScroller.IsActive, "and lights its bar");

            WheelSuggestions(100_000); // past the end, where the scroll view itself lets the wheel through
            yield return null;
            Assert.AreEqual(SuggestionScroll.verticalScroller.highValue, SuggestionScroll.scrollOffset.y, 0.5f);
            Assert.AreEqual(0, leaked, "the wheel does not reach the console or the game");
            Assert.AreEqual(outputBefore, OutputScroll.scrollOffset.y, "the output did not move");
            view.RootElement.UnregisterCallback(count);

            view.InputField.value = "sg40";
            for (int f = 0; f < 3; f++) yield return null;
            Assert.AreEqual(0f, SuggestionScroll.scrollOffset.y, 0.5f, "new suggestions start at the top");
        }

        private Label[] SuggestionRows => view.SuggestionListView.Query<Label>(className: "suggestion").ToList()
            .Where(l => l.resolvedStyle.display == DisplayStyle.Flex && l.userData is int).ToArray();

        private Label SuggestionRow(string name) =>
            SuggestionRows.FirstOrDefault(l => l.text.StartsWith(name + " ", System.StringComparison.Ordinal) || l.text == name);

        // A real mouse click, picked by position like one from the player: down and up on the row.
        private void Click(VisualElement element)
        {
            Vector2 position = element.worldBound.center;
            using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = position, button = 0, clickCount = 1 }))
                view.RootElement.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = position, button = 0, clickCount = 1 }))
                view.RootElement.SendEvent(up);
        }

        private bool InputHasFocus()
        {
            var focused = view.InputField.focusController?.focusedElement as VisualElement;
            return focused != null && (focused == view.InputField || view.InputField.Contains(focused));
        }

        [UnityTest]
        public IEnumerator Suggestions_Click_InsertsTheCommand_KeepsArguments_AndRefocuses()
        {
            DevConsole.Register(new GameObject("Hero").AddComponent<PlayModeHealth>());
            view.OpenConsole();
            yield return null;
            view.InputField.value = "heal 50";
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsTrue(InputHasFocus(), "precondition: typing in the field");

            var row = SuggestionRow("pm_heal");
            Assert.IsNotNull(row, "pm_heal is suggested");
            Click(row);
            for (int f = 0; f < 3; f++) yield return null;

            Assert.AreEqual("pm_heal 50", view.InputField.value, "only the command word is replaced");
            Assert.IsTrue(InputHasFocus(), "the field has the focus again");
            Assert.AreEqual(view.InputField.value.Length, view.InputField.cursorIndex, "caret at the end");
            Assert.AreEqual(view.InputField.value.Length, view.InputField.selectIndex, "nothing selected");

            view.InputField.value = "pm_heal";
            for (int f = 0; f < 3; f++) yield return null;
            Click(SuggestionRow("pm_heal"));
            yield return null;
            Assert.AreEqual("pm_heal ", view.InputField.value, "a space follows when there are no arguments");
        }

        private string[] SuggestedNames => view.SuggestionListView.itemsSource.Cast<CommandSuggestion>().Select(s => s.Name).ToArray();

        private Label HighlightedRow => SuggestionRows.SingleOrDefault(l => l.ClassListContains("suggestion--highlighted"));

        [UnityTest]
        public IEnumerator Suggestions_TopOneIsHighlighted_TabCyclesThroughThem_KeepingArguments()
        {
            foreach (var name in new[] { "cyc_b", "cyc", "x_cyc", "cyc_a" }) DevConsole.AddCommand(name, (int n) => { });
            view.OpenConsole();
            yield return null;
            view.InputField.value = "cyc 5";
            yield return null;

            CollectionAssert.AreEqual(new[] { "cyc", "cyc_a", "cyc_b", "x_cyc" }, SuggestedNames, "exact, prefix, contains");
            Assert.AreEqual(0, view.HighlightedSuggestion);
            Assert.IsNotNull(HighlightedRow, "the top suggestion is highlighted");
            StringAssert.StartsWith("cyc ", HighlightedRow.text);

            var expected = new[] { "cyc 5", "cyc_a 5", "cyc_b 5", "x_cyc 5", "cyc 5" };
            foreach (var text in expected)
            {
                SendKey(KeyCode.Tab);
                Assert.AreEqual(text, view.InputField.value);
            }
            yield return null;
            CollectionAssert.AreEqual(new[] { "cyc", "cyc_a", "cyc_b", "x_cyc" }, SuggestedNames, "the list still belongs to what was typed");

            SendKey(KeyCode.Tab, EventModifiers.Shift);
            Assert.AreEqual("x_cyc 5", view.InputField.value, "Shift+Tab goes back, wrapping around");
            SendKey(KeyCode.Tab, EventModifiers.Shift);
            Assert.AreEqual("cyc_b 5", view.InputField.value);
            yield return null;
            StringAssert.StartsWith("cyc_b ", HighlightedRow.text, "the highlight follows");

            view.InputField.value = "cyc_";
            yield return null;
            CollectionAssert.AreEqual(new[] { "cyc_a", "cyc_b" }, SuggestedNames, "typing starts over");
            SendKey(KeyCode.Tab);
            Assert.AreEqual("cyc_a ", view.InputField.value, "from the top, with a space when no arguments follow");
        }

        [UnityTest]
        public IEnumerator Suggestions_ClickThenTab_GoesOnFromTheClickedOne()
        {
            foreach (var name in new[] { "clk_a", "clk_b", "clk_c" }) DevConsole.AddCommand(name, () => { });
            view.OpenConsole();
            yield return null;
            view.InputField.value = "clk";
            for (int f = 0; f < 3; f++) yield return null;

            Click(SuggestionRow("clk_b"));
            yield return null;
            Assert.AreEqual("clk_b ", view.InputField.value);
            SendKey(KeyCode.Tab);
            Assert.AreEqual("clk_c ", view.InputField.value);
        }

        [UnityTest]
        public IEnumerator Suggestions_HighlightedOne_IsScrolledIntoView()
        {
            yield return TypeWithMatches(40);
            SendKey(KeyCode.Tab);
            SendKey(KeyCode.Tab, EventModifiers.Shift); // wraps to the last one
            Assert.AreEqual("sg40_39 ", view.InputField.value);
            for (int f = 0; f < 3; f++) yield return null;

            var row = HighlightedRow;
            Assert.IsNotNull(row, "the last row is built");
            StringAssert.StartsWith("sg40_39", row.text);
            var viewport = SuggestionScroll.contentViewport.worldBound;
            Assert.GreaterOrEqual(row.worldBound.yMin, viewport.yMin - 0.5f);
            Assert.LessOrEqual(row.worldBound.yMax, viewport.yMax + 0.5f, "and fully visible");

            SendKey(KeyCode.Tab); // back to the first one
            for (int f = 0; f < 3; f++) yield return null;
            Assert.AreEqual(0f, SuggestionScroll.scrollOffset.y, 0.5f);
        }

        #endregion

        private void SendKey(KeyCode key, EventModifiers modifiers = EventModifiers.None)
        {
            using (var ev = KeyDownEvent.GetPooled('\0', key, modifiers))
            {
                ev.target = view.InputField;
                view.InputField.SendEvent(ev);
            }
        }
    }
}
