using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ConsoleComponent = global::DevConsole.DevConsole;

namespace DevConsole.Tests
{
    public class PlayModeHealth : MonoBehaviour
    {
        [ConsoleParameter("pm_health", "Test health")] public int health = 77;
        [ConsoleMethod("pm_heal")] public void Heal(int amount = 5) => health += amount;
    }

    /// <summary>End-to-end tests against the prefab that ships in the package.</summary>
    public class DevConsolePlayModeTests
    {
        public const string PrefabPath = "Packages/com.maximbecht.devconsole/Runtime/Prefabs/DevConsole.prefab";

        private GameObject consoleObject;
        private ConsoleComponent console;

        private VisualElement Output => console.GetComponent<UIDocument>().rootVisualElement.Q(className: "output");
        private string[] Lines => Output.Children().OfType<Label>().Select(l => l.text).ToArray();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, $"Prefab missing at {PrefabPath}");
            consoleObject = Object.Instantiate(prefab);
            console = consoleObject.GetComponent<ConsoleComponent>();
            yield return null; // let UIDocument build its tree
#else
            Assert.Ignore("Prefab-based tests run in the Editor only.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (consoleObject != null) Object.Destroy(consoleObject);
            foreach (var h in Object.FindObjectsByType<PlayModeHealth>(FindObjectsInactive.Include)) Object.Destroy(h.gameObject);
            yield return null;
        }

        [Test]
        public void Prefab_StartsClosed()
        {
            Assert.IsFalse(console.IsOpen);
        }

        [Test]
        public void Toggle_OpensAndClosesAndRaisesEvent()
        {
            bool? last = null;
            console.OpenStateChanged += open => last = open;

            console.Toggle();
            Assert.IsTrue(console.IsOpen);
            Assert.AreEqual(true, last);

            console.Toggle();
            Assert.IsFalse(console.IsOpen);
            Assert.AreEqual(false, last);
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
            // Touching UI Toolkit from a worker thread used to be possible through logMessageReceivedThreaded.
            Task.Run(() => Debug.Log("from worker")).Wait();
            yield return null;
            CollectionAssert.Contains(Lines, "from worker");
        }

        [UnityTest]
        public IEnumerator Submit_RunsCommandOnSceneObject()
        {
            var go = new GameObject("Hero", typeof(PlayModeHealth));
            ConsoleParameterManager.Register(go.GetComponent<PlayModeHealth>());
            yield return null;

            Assert.AreEqual("pm_health = 77 - Test health", console.Submit("pm_health"));
            console.Submit("pm_heal");
            Assert.AreEqual(82, go.GetComponent<PlayModeHealth>().health);
            CollectionAssert.Contains(Lines, "> pm_heal");
            CollectionAssert.Contains(Lines, "pm_heal executed");
        }

        [UnityTest]
        public IEnumerator RegisterSceneObjects_PicksUpObjectsSpawnedLater()
        {
            var go = new GameObject("Late", typeof(PlayModeHealth));
            yield return null;

            ConsoleParameterManager.RegisterSceneObjects();
            Assert.AreEqual("pm_health set to 1", ConsoleParameterManager.HandleCommand("pm_health 1"));
            Assert.AreEqual(1, go.GetComponent<PlayModeHealth>().health);
        }

        [UnityTest]
        public IEnumerator Output_IsCappedAtMaxLines()
        {
            console.MaxLines = 50;
            for (int i = 0; i < 200; i++) Debug.Log("spam " + i);
            yield return null;

            Assert.AreEqual(50, console.LineCount);
            Assert.AreEqual("spam 199", Lines.Last());
        }
    }
}
