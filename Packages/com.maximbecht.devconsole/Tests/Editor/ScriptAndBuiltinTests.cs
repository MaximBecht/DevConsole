using System.IO;
using NUnit.Framework;

namespace MaximBecht.DevConsole.Tests
{
    public class ScriptAndBuiltinTests
    {
        private string directory;
        private float volume;
        private string playerName;

        [SetUp]
        public void SetUp()
        {
            DevConsole.ResetForTests();
            directory = Path.Combine(Path.GetTempPath(), "DevConsoleTests_" + Path.GetRandomFileName());
            Directory.CreateDirectory(directory);
            DevConsole.ConfigDirectory = directory;

            volume = 1f;
            playerName = "Bob";
            DevConsole.AddVariable("volume", () => volume, v => volume = v);
            DevConsole.AddVariable("name", () => playerName, v => playerName = v);
        }

        [TearDown]
        public void TearDown()
        {
            DevConsole.ConfigDirectory = null;
            DevConsole.ResetForTests();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        private void WriteScript(string file, params string[] lines) => File.WriteAllLines(Path.Combine(directory, file), lines);

        // --- scripts -----------------------------------------------------------------------

        [Test]
        public void ExecuteLines_SkipsCommentsAndBlankLines()
        {
            var result = DevConsole.Registry.ExecuteLines(new[] { "// comment", "# also comment", "", "   ", "volume 0.5" });
            Assert.IsTrue(result.Success);
            Assert.AreEqual("script: 1 command(s), 0 error(s)", result.Message);
            Assert.AreEqual(0.5f, volume);
        }

        [Test]
        public void ExecuteLines_ReportsFailingLinesButKeepsGoing()
        {
            var result = DevConsole.Registry.ExecuteLines(new[] { "volume loud", "nope", "volume 0.3" });
            Assert.IsFalse(result.Success);
            StringAssert.Contains("3 command(s), 2 error(s)", result.Message);
            StringAssert.Contains("line 1: volume loud", result.Message);
            StringAssert.Contains("line 2: nope", result.Message);
            Assert.AreEqual(0.3f, volume);
        }

        [Test]
        public void Exec_RunsScriptFromConfigDirectory()
        {
            WriteScript("test.cfg", "volume 0.1", "name \"Jane Doe\"");

            var result = DevConsole.Execute("exec test.cfg");
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(0.1f, volume);
            Assert.AreEqual("Jane Doe", playerName);
        }

        [Test]
        public void Exec_MissingFile_IsAnError()
        {
            var result = DevConsole.Execute("exec missing.cfg");
            Assert.IsFalse(result.Success);
            StringAssert.Contains("'missing.cfg' not found", result.Message);
        }

        [Test]
        public void Exec_SelfRecursion_IsStopped()
        {
            WriteScript("loop.cfg", "exec loop.cfg");
            CommandResult result = default;
            Assert.DoesNotThrow(() => result = DevConsole.Execute("exec loop.cfg"));
            Assert.IsFalse(result.Success);
            StringAssert.Contains("nested deeper", result.Message);
        }

        [Test]
        public void Save_ThenExec_RoundTripsGlobalVariables()
        {
            volume = 0.75f;
            playerName = "John Doe";
            Assert.IsTrue(DevConsole.Execute("save").Success);
            Assert.IsTrue(File.Exists(Path.Combine(directory, "config.cfg")));

            volume = 0f;
            playerName = "";
            var result = DevConsole.Execute("exec config.cfg");

            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(0.75f, volume);
            Assert.AreEqual("John Doe", playerName);
        }

        [Test]
        public void Save_SkipsReadOnlyAndObjectBoundValues()
        {
            DevConsole.AddVariable("version", () => "1.0");
            DevConsole.Register(new CommandTarget());

            DevConsole.Execute("save out.cfg");
            string text = File.ReadAllText(Path.Combine(directory, "out.cfg"));

            StringAssert.Contains("volume 1", text);
            StringAssert.DoesNotContain("version", text);
            StringAssert.DoesNotContain("health", text);
        }

        // --- built-ins ---------------------------------------------------------------------

        [Test]
        public void Help_ListsCommandsWithUsage()
        {
            var result = DevConsole.Execute("help");
            Assert.IsTrue(result.Success);
            StringAssert.Contains("help String command = null - Lists all commands", result.Message);
            StringAssert.Contains("volume [Single]", result.Message);
            StringAssert.Contains("exec String file", result.Message);
        }

        [Test]
        public void Help_ForOneCommand()
        {
            StringAssert.StartsWith("volume [Single] = 1", DevConsole.Execute("help volume").Message);
            Assert.IsFalse(DevConsole.Execute("help nope").Success);
        }

        [Test]
        public void Find_ListsMatches()
        {
            StringAssert.Contains("volume", DevConsole.Execute("find vol").Message);
            Assert.IsFalse(DevConsole.Execute("find zzz").Success);
        }

        [Test]
        public void Echo_PrintsText()
        {
            Assert.AreEqual("hello world", DevConsole.Execute("echo hello world").Message);
        }

        [Test]
        public void Clear_RaisesEvent()
        {
            int raised = 0;
            DevConsole.ClearRequested += () => raised++;
            DevConsole.Execute("clear");
            Assert.AreEqual(1, raised);
        }

        [Test]
        public void History_SkipsConsecutiveDuplicatesAndIsCapped()
        {
            DevConsole.AddToHistory("a");
            DevConsole.AddToHistory("a");
            DevConsole.AddToHistory("b");
            CollectionAssert.AreEqual(new[] { "a", "b" }, DevConsole.History);
            StringAssert.Contains("2  b", DevConsole.Execute("history").Message);

            for (int i = 0; i < DevConsole.MaxHistory + 20; i++) DevConsole.AddToHistory("cmd " + i);
            Assert.AreEqual(DevConsole.MaxHistory, DevConsole.History.Count);
        }
    }

    public class AvailabilityTests
    {
        [TearDown]
        public void TearDown() => DevConsole.ResetForTests();

        [TestCase(true, false, true, true, TestName = "Editor/Development build: available and enabled")]
        [TestCase(false, false, false, false, TestName = "Release build: not available")]
        [TestCase(false, true, true, false, TestName = "Release + DEVCONSOLE_IN_RELEASE: available, locked until enabled")]
        [TestCase(true, true, true, true, TestName = "Development + opt-in: available and enabled")]
        public void ResolveAvailability(bool development, bool optIn, bool expectedAvailable, bool expectedEnabled)
        {
            var (available, enabled) = DevConsole.ResolveAvailability(development, optIn);
            Assert.AreEqual(expectedAvailable, available);
            Assert.AreEqual(expectedEnabled, enabled);
        }

        [Test]
        public void EditorDefaults_AreAvailableAndEnabled()
        {
            DevConsole.ResetForTests();
            Assert.IsTrue(DevConsole.IsAvailable);
            Assert.IsTrue(DevConsole.Enabled);
        }

        [Test]
        public void Unavailable_IgnoresRegistrationAndExecution()
        {
            DevConsole.ResetForTests();
            DevConsole.OverrideAvailabilityForTests(available: false, enabledNow: false);

            DevConsole.AddCommand("x", () => { });
            Assert.AreEqual(0, DevConsole.Register(new CommandTarget()));
            Assert.IsFalse(DevConsole.Execute("x").Success);

            DevConsole.Enabled = true;
            Assert.IsFalse(DevConsole.Enabled, "cannot be enabled when compiled out");
        }

        [Test]
        public void ReleaseOptIn_CanBeUnlockedByTheGame()
        {
            DevConsole.ResetForTests();
            DevConsole.OverrideAvailabilityForTests(available: true, enabledNow: false);

            bool? changed = null;
            DevConsole.EnabledChanged += value => changed = value;
            Assert.IsFalse(DevConsole.Enabled);

            DevConsole.Enabled = true; // e.g. after a secret key combination
            Assert.IsTrue(DevConsole.Enabled);
            Assert.AreEqual(true, changed);
        }
    }
}
