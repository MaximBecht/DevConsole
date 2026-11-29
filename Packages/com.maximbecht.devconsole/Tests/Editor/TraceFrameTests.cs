using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
{
    public class TraceFrameTests
    {
        // As Application.logMessageReceived reports a Debug.Log in the Editor.
        private const string LogTrace =
            "UnityEngine.Debug:Log (object)\n" +
            "Game.Player.PlayerStats:Update () (at Assets/Scripts/PlayerStats.cs:42)\n" +
            "UnityEngine.Events.InvokableCall:Invoke () (at /Users/bokken/build/output/unity/unity/Runtime/Export/UnityEvent/UnityEvent.cs:178)\n";

        // An exception: "Type.Method", and the throwing frame first.
        private const string ExceptionTrace =
            "PlayerStats.Explode () (at Assets/PlayerStats.cs:7)\n" +
            "UnityEngine.Debug:LogException(Exception)\n" +
            "PlayerStats:Update() (at Assets/PlayerStats.cs:12)\n";

        // A build without symbols (Stack Trace: ScriptOnly).
        private const string BuildTrace =
            "UnityEngine.Debug:Log(Object)\n" +
            "PlayerStats:Update() (at <4c1b8a8f0e9f4a6b9d0c1e2f3a4b5c6d>:0)\n";

        [Test]
        public void TryParse_LogFrame_ReadsMethodFileAndLine()
        {
            Assert.IsTrue(TraceFrame.TryParse("Game.Player.PlayerStats:Update () (at Assets/Scripts/PlayerStats.cs:42)", out var frame));
            Assert.AreEqual("Game.Player.PlayerStats:Update", frame.Method);
            Assert.AreEqual("Assets/Scripts/PlayerStats.cs", frame.File);
            Assert.AreEqual(42, frame.Line);
            Assert.AreEqual("PlayerStats.Update", frame.ShortMethod);
            Assert.AreEqual("PlayerStats.cs:42 PlayerStats.Update", frame.ShortText);
        }

        [Test]
        public void TryParse_DotNetStyleLocation_IsRead()
        {
            Assert.IsTrue(TraceFrame.TryParse("PlayerStats.Update () [0x00012] in D:\\Game\\Assets\\PlayerStats.cs:42 ", out var frame));
            Assert.AreEqual("PlayerStats.Update", frame.Method);
            Assert.AreEqual("D:\\Game\\Assets\\PlayerStats.cs", frame.File);
            Assert.AreEqual(42, frame.Line);
        }

        [TestCase("PlayerStats:Update() (at <4c1b8a8f0e9f4a6b>:0)")]
        [TestCase("PlayerStats.Update () [0x00000] in <filename unknown>:0")]
        [TestCase("PlayerStats:Update()")]
        public void TryParse_FrameWithoutSource_HasNoFile(string line)
        {
            Assert.IsTrue(TraceFrame.TryParse(line, out var frame));
            Assert.IsFalse(frame.HasFile);
            Assert.AreEqual(0, frame.Line);
            Assert.AreEqual("PlayerStats.Update", frame.ShortText);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void TryParse_BlankLine_IsNoFrame(string line)
        {
            Assert.IsFalse(TraceFrame.TryParse(line, out _));
        }

        [Test]
        public void CallingFrame_SkipsDebugLog()
        {
            Assert.IsTrue(TraceFrame.TryGetCallingFrame(LogTrace, out var frame));
            Assert.AreEqual("PlayerStats.cs:42 PlayerStats.Update", frame.ShortText);
        }

        [Test]
        public void CallingFrame_OfAnException_IsWhereItWasThrown()
        {
            Assert.IsTrue(TraceFrame.TryGetCallingFrame(ExceptionTrace, out var frame));
            Assert.AreEqual("PlayerStats.cs:7 PlayerStats.Explode", frame.ShortText);
        }

        [Test]
        public void CallingFrame_InABuild_IsTheMethodAlone()
        {
            Assert.IsTrue(TraceFrame.TryGetCallingFrame(BuildTrace, out var frame));
            Assert.AreEqual("PlayerStats.Update", frame.ShortText);
        }

        [Test]
        public void SourceFrame_IsTheFirstUserFrameWithAFile()
        {
            const string trace =
                "UnityEngine.Debug:Log (object)\n" +
                "UnityEngine.UIElements.Button:Click () (at ./Library/PackageCache/com.unity.ui/Button.cs:10)\n" +
                "Menu:OnPlay () (at Assets/Menu.cs:5)\n";
            Assert.IsTrue(TraceFrame.TryGetSourceFrame(trace, out var frame));
            Assert.AreEqual("Assets/Menu.cs", frame.File);
            Assert.AreEqual(5, frame.Line);
        }

        [Test]
        public void SourceFrame_NoneWithoutFiles()
        {
            Assert.IsFalse(TraceFrame.TryGetSourceFrame(BuildTrace, out _));
            Assert.IsFalse(TraceFrame.TryGetSourceFrame("", out _));
        }

        [Test]
        public void Entry_EmptyOrBlankTrace_HasNone()
        {
            Assert.IsFalse(new ConsoleEntry("m", null, LogType.Log).HasStackTrace);
            Assert.IsFalse(new ConsoleEntry("m", " \n", LogType.Log).HasStackTrace);
            Assert.IsNull(new ConsoleEntry("m", "", LogType.Log).CallingFrame);
        }

        [Test]
        public void Entry_MessageWithStackTrace_IsTheWholeMessageThenTheTrace()
        {
            var entry = new ConsoleEntry("line one\nline two", LogTrace, LogType.Warning);
            Assert.AreEqual("line one\nline two\n" + LogTrace.TrimEnd(), entry.MessageWithStackTrace);
            Assert.AreEqual("PlayerStats.cs:42 PlayerStats.Update", entry.CallingFrame?.ShortText);
            Assert.AreEqual("line one", new ConsoleEntry("line one", "", LogType.Log).MessageWithStackTrace);
        }
    }
}
