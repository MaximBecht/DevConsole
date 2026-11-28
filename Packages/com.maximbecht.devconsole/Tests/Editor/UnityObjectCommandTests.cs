using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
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
        private CommandRegistry registry;

        private string Run(string input) => registry.Execute(input).Message;

        [SetUp]
        public void SetUp()
        {
            registry = new CommandRegistry();
            a = new GameObject("Player 1", typeof(HealthBehaviour));
            b = new GameObject("Player 2", typeof(HealthBehaviour));
            registry.Register(a.GetComponent<HealthBehaviour>());
            registry.Register(b.GetComponent<HealthBehaviour>());
        }

        [TearDown]
        public void TearDown()
        {
            if (a != null) Object.DestroyImmediate(a);
            if (b != null) Object.DestroyImmediate(b);
        }

        [Test]
        public void Selector_TargetsOnlyNamedObject()
        {
            string result = Run("hp 50 <Player 2>");

            Assert.AreEqual(1, a.GetComponent<HealthBehaviour>().hp);
            Assert.AreEqual(50, b.GetComponent<HealthBehaviour>().hp);
            Assert.AreEqual("hp set to 50 [Player 2]", result);
        }

        [Test]
        public void Selector_IsCaseInsensitive()
        {
            Run("hp 5 <player 1>");
            Assert.AreEqual(5, a.GetComponent<HealthBehaviour>().hp);
        }

        [Test]
        public void Selector_UnknownName_ReportsIt()
        {
            Assert.AreEqual("No object named 'Ghost' has 'hp'.", Run("hp 5 <Ghost>"));
        }

        [Test]
        public void Getter_WithMultipleInstances_ListsEach()
        {
            string result = Run("hp");
            StringAssert.Contains("hp = 1 [Player 1]", result);
            StringAssert.Contains("hp = 1 [Player 2]", result);
        }

        [Test]
        public void DestroyedObjects_AreDroppedInsteadOfThrowing()
        {
            Object.DestroyImmediate(a);

            string result = null;
            Assert.DoesNotThrow(() => result = Run("hp 3"));
            Assert.AreEqual("hp set to 3", result);

            Object.DestroyImmediate(b);
            Assert.IsFalse(registry.Execute("hp").Success);
            Assert.AreEqual(0, registry.Count);
        }
    }
}
