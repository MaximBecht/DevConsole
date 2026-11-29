using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
{
    public class ConsoleEntryTests
    {
        private const string Trace = "Game.Player:Update () (at Assets/Player.cs:12)\n";

        [Test]
        public void IsRepeatOf_SameTypeMessageAndTrace()
        {
            var entry = new ConsoleEntry("boom", Trace, LogType.Error);
            Assert.IsTrue(entry.IsRepeatOf("boom", Trace, LogType.Error));
            // The trace is stored without its trailing newline; that is no difference.
            Assert.IsTrue(entry.IsRepeatOf("boom", Trace.TrimEnd(), LogType.Error));
            Assert.IsTrue(entry.IsRepeatOf("boom", Trace + "\n\n", LogType.Error));
        }

        [Test]
        public void IsRepeatOf_DifferentTypeMessageOrTrace_IsNot()
        {
            var entry = new ConsoleEntry("boom", Trace, LogType.Error);
            Assert.IsFalse(entry.IsRepeatOf("boom", Trace, LogType.Warning), "type");
            Assert.IsFalse(entry.IsRepeatOf("Boom", Trace, LogType.Error), "message, case-sensitive");
            Assert.IsFalse(entry.IsRepeatOf("boom ", Trace, LogType.Error), "message, whitespace");
            Assert.IsFalse(entry.IsRepeatOf("boom", Trace.Replace(":12", ":13"), LogType.Error), "logged from another line");
            Assert.IsFalse(entry.IsRepeatOf("boom", "", LogType.Error), "no trace");
            Assert.IsFalse(entry.IsRepeatOf("boom", Trace + "Game.Main:Run ()", LogType.Error), "a longer trace");
        }

        [Test]
        public void IsRepeatOf_EmptyAndNullAreTheSame()
        {
            var entry = new ConsoleEntry(null, null, LogType.Log);
            Assert.IsTrue(entry.IsRepeatOf(null, null, LogType.Log));
            Assert.IsTrue(entry.IsRepeatOf("", "  \n", LogType.Log));
        }

        [Test]
        public void IsRepeatOf_TypedCommands_NeverRepeat()
        {
            var echo = new ConsoleEntry("> god", null, LogType.Log, isInput: true);
            Assert.IsFalse(echo.IsRepeatOf("> god", null, LogType.Log, isInput: true));
            Assert.IsFalse(echo.IsRepeatOf("> god", null, LogType.Log), "nor does a log that reads like one");
            Assert.IsFalse(new ConsoleEntry("> god", null, LogType.Log).IsRepeatOf("> god", null, LogType.Log, isInput: true));
        }

        [Test]
        public void Copy_MentionsTheCount_OnceItRepeated()
        {
            var entry = new ConsoleEntry("boom", Trace, LogType.Error);
            Assert.AreEqual(1, entry.Count);
            Assert.AreEqual("boom", entry.MessageForCopy);
            Assert.AreEqual("boom\n" + Trace.TrimEnd(), entry.MessageWithStackTrace);

            for (int i = 0; i < 127; i++) entry.AddRepeat();
            Assert.AreEqual(128, entry.Count);
            Assert.AreEqual($"boom (repeated {128:N0}×)", entry.MessageForCopy);
            Assert.AreEqual($"boom (repeated {128:N0}×)\n" + Trace.TrimEnd(), entry.MessageWithStackTrace);
        }
    }
}
