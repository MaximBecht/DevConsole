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

        private void SendKey(KeyCode key)
        {
            using (var ev = KeyDownEvent.GetPooled('\0', key, EventModifiers.None))
            {
                ev.target = view.InputField;
                view.InputField.SendEvent(ev);
            }
        }
    }
}
