using NUnit.Framework;
using UnityEngine;

namespace DevConsole.Tests
{
    public class HealthBehaviour : MonoBehaviour
    {
        [ConsoleParameter("hp")] public int hp = 1;
    }

    /// <summary>Commands bound to UnityEngine.Objects: selectors and destroyed objects.</summary>
    public class UnityObjectCommandTests
    {
        private GameObject a;
        private GameObject b;

        [SetUp]
        public void SetUp()
        {
            ConsoleParameterManager.ClearAll();
            a = new GameObject("Player 1", typeof(HealthBehaviour));
            b = new GameObject("Player 2", typeof(HealthBehaviour));
            ConsoleParameterManager.Register(a.GetComponent<HealthBehaviour>());
            ConsoleParameterManager.Register(b.GetComponent<HealthBehaviour>());
        }

        [TearDown]
        public void TearDown()
        {
            if (a != null) Object.DestroyImmediate(a);
            if (b != null) Object.DestroyImmediate(b);
            ConsoleParameterManager.ClearAll();
        }

        [Test]
        public void Selector_TargetsOnlyNamedObject()
        {
            string result = ConsoleParameterManager.HandleCommand("hp 50 <Player 2>");

            Assert.AreEqual(1, a.GetComponent<HealthBehaviour>().hp);
            Assert.AreEqual(50, b.GetComponent<HealthBehaviour>().hp);
            Assert.AreEqual("hp set to 50 [Player 2]", result);
        }

        [Test]
        public void Selector_IsCaseInsensitive()
        {
            ConsoleParameterManager.HandleCommand("hp 5 <player 1>");
            Assert.AreEqual(5, a.GetComponent<HealthBehaviour>().hp);
        }

        [Test]
        public void Selector_UnknownName_ReportsIt()
        {
            Assert.AreEqual("No instance named 'Ghost' has 'hp'.", ConsoleParameterManager.HandleCommand("hp 5 <Ghost>"));
        }

        [Test]
        public void Getter_WithMultipleInstances_ListsEach()
        {
            string result = ConsoleParameterManager.HandleCommand("hp");
            StringAssert.Contains("hp = 1 [Player 1]", result);
            StringAssert.Contains("hp = 1 [Player 2]", result);
        }

        [Test]
        public void DestroyedObjects_AreDroppedInsteadOfThrowing()
        {
            Object.DestroyImmediate(a);

            string result = null;
            Assert.DoesNotThrow(() => result = ConsoleParameterManager.HandleCommand("hp 3"));
            Assert.AreEqual("hp set to 3", result);

            Object.DestroyImmediate(b);
            Assert.AreEqual("Key 'hp' not found.", ConsoleParameterManager.HandleCommand("hp"));
            Assert.AreEqual(0, ConsoleParameterManager.CommandCount);
        }
    }
}
