using System;
using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
{
#pragma warning disable 0414, IDE0051
    public static class StaticTarget
    {
        [ConsoleParameter("st_volume", "Master volume")] public static float volume = 1f;
        [ConsoleParameter("st_mode")] private static Difficulty Mode { get; set; } = Difficulty.Easy;
        public static int calls;

        [ConsoleMethod("st_ping")] private static void Ping() => calls++;
        [ConsoleMethod("st_sum")] public static int Sum(int a, int b = 1) => a + b;

        public static Difficulty CurrentMode => Mode;
    }

    public class MixedBehaviour : MonoBehaviour
    {
        [ConsoleParameter("mx_instance")] public int value = 1;
        [ConsoleParameter("mx_static")] public static int shared = 5;
    }
#pragma warning restore 0414, IDE0051

    public class StaticAndCodeCommandTests
    {
        [SetUp]
        public void SetUp()
        {
            DevConsole.ResetForTests(registerBuiltins: false);
            StaticTarget.volume = 1f;
            StaticTarget.calls = 0;
        }

        [TearDown]
        public void TearDown() => DevConsole.ResetForTests();

        // --- static attributes -------------------------------------------------------------

        [Test]
        public void StaticMembers_AreRegisteredWithoutAnInstance()
        {
            Assert.AreEqual(4, DevConsole.Registry.RegisterStatics(typeof(StaticTarget)));

            Assert.AreEqual("st_volume = 1 - Master volume", DevConsole.Execute("st_volume").Message);
            DevConsole.Execute("st_volume 0.25");
            Assert.AreEqual(0.25f, StaticTarget.volume);

            DevConsole.Execute("st_mode hard");
            Assert.AreEqual(Difficulty.Hard, StaticTarget.CurrentMode);

            DevConsole.Execute("st_ping");
            Assert.AreEqual(1, StaticTarget.calls);
            Assert.AreEqual("st_sum returned 5", DevConsole.Execute("st_sum 4").Message);
        }

        [Test]
        public void StaticMembers_RegisteredOncePerType()
        {
            DevConsole.Registry.RegisterStatics(typeof(StaticTarget));
            Assert.AreEqual(0, DevConsole.Registry.RegisterStatics(typeof(StaticTarget)));
            DevConsole.Execute("st_ping");
            Assert.AreEqual(1, StaticTarget.calls);
        }

        [Test]
        public void AssemblyScan_FindsStaticsInAssembliesReferencingDevConsole()
        {
            DevConsole.RegisterStaticCommands();
            Assert.AreEqual(1, DevConsole.Registry.GetCommands("st_ping").Count);
            Assert.AreEqual(1, DevConsole.Registry.GetCommands("help").Count, "built-ins live in the DevConsole assembly");
        }

        [Test]
        public void InstanceScan_DoesNotDuplicateStaticMembers()
        {
            var go = new GameObject("Mixed", typeof(MixedBehaviour));
            try
            {
                DevConsole.Registry.RegisterStatics(typeof(MixedBehaviour));
                DevConsole.Register(go.GetComponent<MixedBehaviour>());

                Assert.AreEqual(1, DevConsole.Registry.GetCommands("mx_static").Count);
                Assert.AreEqual(1, DevConsole.Registry.GetCommands("mx_instance").Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // --- code API ----------------------------------------------------------------------

        [Test]
        public void AddCommand_Action()
        {
            int called = 0;
            DevConsole.AddCommand("go", () => { called++; }, "Does a thing");

            Assert.AreEqual("go executed", DevConsole.Execute("go").Message);
            Assert.AreEqual(1, called);
            StringAssert.Contains("Does a thing", DevConsole.Registry.Describe("go"));
        }

        [Test]
        public void AddCommand_ExpressionLambdaWithValue_PrintsTheValue()
        {
            // C# binds "() => x = !x" to Func<bool>, so the new value is printed.
            bool god = false;
            DevConsole.AddCommand("god", () => god = !god);
            Assert.AreEqual("god returned true", DevConsole.Execute("god").Message);
        }

        [Test]
        public void AddCommand_TypedArguments()
        {
            float received = 0;
            Vector3 position = default;
            DevConsole.AddCommand("tp", (Vector3 p, float speed) => { position = p; received = speed; });

            Assert.IsTrue(DevConsole.Execute("tp 1,2,3 0.5").Success);
            Assert.AreEqual(new Vector3(1, 2, 3), position);
            Assert.AreEqual(0.5f, received);
        }

        [Test]
        public void AddCommand_Func_PrintsResult()
        {
            DevConsole.AddCommand("double", (int x) => x * 2);
            Assert.AreEqual("double returned 42", DevConsole.Execute("double 21").Message);
        }

        [Test]
        public void AddVariable_GetsAndSets()
        {
            float scale = 1f;
            DevConsole.AddVariable("scale", () => scale, v => scale = v, "A scale");

            Assert.AreEqual("scale = 1 - A scale", DevConsole.Execute("scale").Message);
            DevConsole.Execute("scale 0.5");
            Assert.AreEqual(0.5f, scale);
        }

        [Test]
        public void AddVariable_WithoutSetter_IsReadOnly()
        {
            DevConsole.AddVariable("version", () => "1.2.3");
            Assert.AreEqual("version = 1.2.3", DevConsole.Execute("version").Message);
            Assert.IsFalse(DevConsole.Execute("version 2").Success);
        }

        [Test]
        public void AddCommand_SameName_ReplacesGlobalCommand()
        {
            DevConsole.AddCommand("who", () => "first");
            DevConsole.AddCommand("who", () => "second");

            Assert.AreEqual(1, DevConsole.Registry.GetCommands("who").Count);
            Assert.AreEqual("second", DevConsole.Execute("who").Message);
        }

        [Test]
        public void RemoveCommand_RemovesIt()
        {
            DevConsole.AddCommand("tmp", () => { });
            Assert.IsTrue(DevConsole.RemoveCommand("tmp"));
            Assert.IsFalse(DevConsole.Execute("tmp").Success);
        }

        [Test]
        public void OwnedCodeCommands_AreRemovedWithTheirOwner()
        {
            var go = new GameObject("Owner", typeof(MixedBehaviour));
            var owner = go.GetComponent<MixedBehaviour>();

            DevConsole.AddCommand("owned", () => { }, owner: owner);
            // Adding an owned command first must not stop the attribute scan of the same object.
            Assert.AreEqual(1, DevConsole.Register(owner));
            Assert.IsTrue(DevConsole.Execute("owned").Success);

            UnityEngine.Object.DestroyImmediate(go);
            Assert.IsFalse(DevConsole.Execute("owned").Success);
            Assert.IsFalse(DevConsole.Execute("mx_instance").Success);
        }

        [Test]
        public void Unregister_AlsoRemovesOwnedCodeCommands()
        {
            var owner = new object();
            DevConsole.AddCommand("owned", () => { }, owner: owner);
            DevConsole.Unregister(owner);
            Assert.IsFalse(DevConsole.Execute("owned").Success);
        }

        [Test]
        public void CommandNames_WithWhitespace_AreRejected()
        {
            Assert.Throws<ArgumentException>(() => DevConsole.AddCommand("two words", () => { }));
        }
    }
}
