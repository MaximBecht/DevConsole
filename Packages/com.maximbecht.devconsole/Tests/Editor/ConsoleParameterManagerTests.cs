using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace DevConsole.Tests
{
#pragma warning disable 0414, 0649, IDE0051 // members are only reached through reflection
    public enum Difficulty { Easy, Normal, Hard }

    public class CommandTarget
    {
        [ConsoleParameter("health")] private int health = 100;
        [ConsoleParameter("speed", "Speed in m/s")] private float speed = 5.5f;
        [ConsoleParameter] public string playerName = "Bob";
        [ConsoleParameter] public Vector3 spawn;
        [ConsoleParameter] public Difficulty difficulty = Difficulty.Normal;
        [ConsoleParameter] public bool god;
        [ConsoleParameter] public int ReadOnlyValue => 7;
        [ConsoleParameter("legacy", 12)] public float legacyDefault = 1f; // attribute default is an int, field is a float

        public int pings;
        public string lastSaid;

        public int Health => health;
        public float Speed => speed;

        [ConsoleMethod] private void ping() => pings++;
        [ConsoleMethod("add")] private int Add(int a, int b = 10) => a + b;
        [ConsoleMethod("two")] private int Two(int a, int b) => a * b;
        [ConsoleMethod] private void say(string text) => lastSaid = text;
        [ConsoleMethod] private void opt(string text = null) => lastSaid = text;
        [ConsoleMethod] private void boom() => throw new InvalidOperationException("kaboom");
    }

    public class DerivedTarget : CommandTarget { }
#pragma warning restore 0414, 0649, IDE0051

    public class ConsoleParameterManagerTests
    {
        private CommandTarget target;

        [SetUp]
        public void SetUp()
        {
            ConsoleParameterManager.ClearAll();
            target = new CommandTarget();
            ConsoleParameterManager.Register(target);
        }

        [TearDown]
        public void TearDown() => ConsoleParameterManager.ClearAll();

        // --- parameters -------------------------------------------------------------------

        [Test]
        public void Getter_WithoutArguments_ReturnsValueAndDoesNotModify()
        {
            Assert.AreEqual("health = 100", ConsoleParameterManager.HandleCommand("health"));
            Assert.AreEqual(100, target.Health);
        }

        [Test]
        public void Getter_IncludesDescription()
        {
            Assert.AreEqual("speed = 5.5 - Speed in m/s", ConsoleParameterManager.HandleCommand("speed"));
        }

        [Test]
        public void Setter_Int()
        {
            Assert.AreEqual("health set to 42", ConsoleParameterManager.HandleCommand("health 42"));
            Assert.AreEqual(42, target.Health);
        }

        [Test]
        public void Setter_Float_IsCultureInvariant()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                // In de-DE "5.5" would otherwise parse as 55.
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                ConsoleParameterManager.HandleCommand("speed 2.25");
                Assert.AreEqual(2.25f, target.Speed);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void Setter_UsesFieldType_NotAttributeDefaultType()
        {
            Assert.AreEqual("legacy set to 2.5", ConsoleParameterManager.HandleCommand("legacy 2.5"));
            Assert.AreEqual(2.5f, target.legacyDefault);
        }

        [Test]
        public void Lookup_IsCaseInsensitive()
        {
            ConsoleParameterManager.HandleCommand("HEALTH 1");
            Assert.AreEqual(1, target.Health);
        }

        [Test]
        public void UnknownKey_ReportsNotFound()
        {
            Assert.AreEqual("Key 'nope' not found.", ConsoleParameterManager.HandleCommand("nope"));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void EmptyInput_IsInvalid(string input)
        {
            Assert.AreEqual("Invalid Command", ConsoleParameterManager.HandleCommand(input));
        }

        [Test]
        public void StringSetter_JoinsRemainingWords()
        {
            ConsoleParameterManager.HandleCommand("playername John Doe");
            Assert.AreEqual("John Doe", target.playerName);
        }

        [Test]
        public void StringSetter_AcceptsQuotes()
        {
            ConsoleParameterManager.HandleCommand("playername \"Jane  Doe\"");
            Assert.AreEqual("Jane  Doe", target.playerName);
        }

        [TestCase("spawn 1 2 3")]
        [TestCase("spawn 1,2,3")]
        public void Vector3Setter(string command)
        {
            ConsoleParameterManager.HandleCommand(command);
            Assert.AreEqual(new Vector3(1, 2, 3), target.spawn);
        }

        [Test]
        public void EnumSetter_IgnoresCase()
        {
            ConsoleParameterManager.HandleCommand("difficulty hard");
            Assert.AreEqual(Difficulty.Hard, target.difficulty);
        }

        [Test]
        public void InvalidValue_ReportsErrorAndKeepsValue()
        {
            string result = ConsoleParameterManager.HandleCommand("health lots");
            StringAssert.Contains("Cannot convert 'lots' to Int32", result);
            Assert.AreEqual(100, target.Health);
        }

        [TestCase("god on", true)]
        [TestCase("god 1", true)]
        [TestCase("god false", false)]
        public void BoolSetter_AcceptsCommonSpellings(string command, bool expected)
        {
            target.god = !expected;
            ConsoleParameterManager.HandleCommand(command);
            Assert.AreEqual(expected, target.god);
        }

        [Test]
        public void ReadOnlyProperty_CannotBeSet()
        {
            StringAssert.Contains("read-only", ConsoleParameterManager.HandleCommand("readonlyvalue 3"));
            Assert.AreEqual("readonlyvalue = 7", ConsoleParameterManager.HandleCommand("readonlyvalue"));
        }

        // --- methods ----------------------------------------------------------------------

        [Test]
        public void Method_WithoutArguments_Executes()
        {
            Assert.AreEqual("ping executed", ConsoleParameterManager.HandleCommand("ping"));
            Assert.AreEqual(1, target.pings);
        }

        [Test]
        public void Method_ReturnValue_IsReported()
        {
            Assert.AreEqual("add returned 3", ConsoleParameterManager.HandleCommand("add 1 2"));
        }

        [Test]
        public void Method_FewerArguments_FallsBackToDefault()
        {
            // Regression: an off-by-one used to throw IndexOutOfRangeException here.
            Assert.AreEqual("add returned 15", ConsoleParameterManager.HandleCommand("add 5"));
        }

        [Test]
        public void Method_MissingRequiredArgument_ReportsUsage()
        {
            StringAssert.Contains("Missing argument 'b'", ConsoleParameterManager.HandleCommand("two 3"));
        }

        [Test]
        public void Method_TooManyArguments_ReportsUsage()
        {
            StringAssert.Contains("takes 2 argument(s), got 3", ConsoleParameterManager.HandleCommand("two 1 2 3"));
        }

        [Test]
        public void Method_ExtraWordsFoldIntoTrailingString()
        {
            ConsoleParameterManager.HandleCommand("say hello there world");
            Assert.AreEqual("hello there world", target.lastSaid);
        }

        [Test]
        public void Method_ConvertsArgumentsToParameterTypes()
        {
            // Used to pass the int 5 to a string parameter and fail with ArgumentException.
            ConsoleParameterManager.HandleCommand("say 5");
            Assert.AreEqual("5", target.lastSaid);
        }

        [Test]
        public void Method_Exception_IsReportedNotThrown()
        {
            string result = null;
            Assert.DoesNotThrow(() => result = ConsoleParameterManager.HandleCommand("boom"));
            StringAssert.Contains("InvalidOperationException: kaboom", result);
        }

        [Test]
        public void ParameterInfoString_HandlesNullDefault()
        {
            // Used to throw NullReferenceException while building suggestions.
            Assert.DoesNotThrow(() => ConsoleParameterManager.SearchParameters("opt"));
            StringAssert.Contains("String text = null", ConsoleParameterManager.SearchParameters("opt")[0]);
        }

        // --- registration -----------------------------------------------------------------

        [Test]
        public void Register_SameInstanceTwice_DoesNotDuplicate()
        {
            Assert.AreEqual(0, ConsoleParameterManager.Register(target));
            Assert.AreEqual("ping executed", ConsoleParameterManager.HandleCommand("ping"));
            Assert.AreEqual(1, target.pings);
        }

        [Test]
        public void Unregister_RemovesCommands()
        {
            ConsoleParameterManager.Unregister(target);
            Assert.AreEqual(0, ConsoleParameterManager.CommandCount);
            Assert.AreEqual("Key 'health' not found.", ConsoleParameterManager.HandleCommand("health"));
        }

        [Test]
        public void Register_FindsPrivateMembersOfBaseClasses()
        {
            ConsoleParameterManager.ClearAll();
            var derived = new DerivedTarget();
            ConsoleParameterManager.Register(derived);

            ConsoleParameterManager.HandleCommand("health 3");
            Assert.AreEqual(3, derived.Health);
        }

        [Test]
        public void MultipleInstances_SetterAppliesToAll()
        {
            var second = new CommandTarget();
            ConsoleParameterManager.Register(second);

            ConsoleParameterManager.HandleCommand("health 9");
            Assert.AreEqual(9, target.Health);
            Assert.AreEqual(9, second.Health);
        }

        // --- search & parsing -------------------------------------------------------------

        [Test]
        public void Search_MatchesSubstringOfCommandWordOnly()
        {
            var results = ConsoleParameterManager.SearchParameters("heal 50");
            Assert.AreEqual(1, results.Count);
            StringAssert.StartsWith("health = 100", results[0]);
        }

        [Test]
        public void Search_EmptyInput_ReturnsNothing()
        {
            CollectionAssert.IsEmpty(ConsoleParameterManager.SearchParameters(""));
        }

        [Test]
        public void Parse_ExtractsSelectorAndQuotedTokens()
        {
            var input = ConsoleParameterManager.ParseConsoleInput("health 5 <Player 1> \"a b\"");
            Assert.IsTrue(input.valid);
            Assert.AreEqual("health", input.command);
            Assert.AreEqual("Player 1", input.selector);
            CollectionAssert.AreEqual(new[] { "5", "a b" }, input.rawArgs);
        }

        [Test]
        public void Parse_NoArguments_IsGetter()
        {
            var input = ConsoleParameterManager.ParseConsoleInput("health");
            Assert.IsTrue(input.IsGetter());
            Assert.IsFalse(input.IsSetter());
        }
    }
}
