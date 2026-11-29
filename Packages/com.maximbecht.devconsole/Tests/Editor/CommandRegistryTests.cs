using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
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
        [ConsoleParameter] public readonly int readonlyField = 3;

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
        [ConsoleMethod] private string greet(string who) => "hi " + who;
        [ConsoleMethod] private CommandResult fail() => CommandResult.Error("nope");
    }

    public class DerivedTarget : CommandTarget { }
#pragma warning restore 0414, 0649, IDE0051

    /// <summary>Instance members registered from an object.</summary>
    public class CommandRegistryTests
    {
        private CommandRegistry registry;
        private CommandTarget target;

        [SetUp]
        public void SetUp()
        {
            registry = new CommandRegistry();
            target = new CommandTarget();
            registry.Register(target);
        }

        private string Run(string input) => registry.Execute(input).Message;

        // --- parameters -------------------------------------------------------------------

        [Test]
        public void Getter_WithoutArguments_ReturnsValueAndDoesNotModify()
        {
            Assert.AreEqual("health = 100", Run("health"));
            Assert.AreEqual(100, target.Health);
        }

        [Test]
        public void Getter_IncludesDescription()
        {
            Assert.AreEqual("speed = 5.5 - Speed in m/s", Run("speed"));
        }

        [Test]
        public void Setter_Int()
        {
            var result = registry.Execute("health 42");
            Assert.IsTrue(result.Success);
            Assert.AreEqual("health set to 42", result.Message);
            Assert.AreEqual(42, target.Health);
        }

        [Test]
        public void Setter_Float_IsCultureInvariant()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                // In de-DE "2.25" would otherwise parse as 225.
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Run("speed 2.25");
                Assert.AreEqual(2.25f, target.Speed);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void Lookup_IsCaseInsensitive()
        {
            Run("HEALTH 1");
            Assert.AreEqual(1, target.Health);
        }

        [Test]
        public void UnknownCommand_IsAnError()
        {
            var result = registry.Execute("nope");
            Assert.IsFalse(result.Success);
            StringAssert.StartsWith("Unknown command 'nope'", result.Message);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void EmptyInput_IsInvalid(string input)
        {
            Assert.IsFalse(registry.Execute(input).Success);
        }

        [Test]
        public void StringSetter_JoinsRemainingWords()
        {
            Run("playername John Doe");
            Assert.AreEqual("John Doe", target.playerName);
        }

        [Test]
        public void StringSetter_AcceptsQuotes()
        {
            Run("playername \"Jane  Doe\"");
            Assert.AreEqual("Jane  Doe", target.playerName);
        }

        [TestCase("spawn 1 2 3")]
        [TestCase("spawn 1,2,3")]
        public void Vector3Setter(string command)
        {
            Run(command);
            Assert.AreEqual(new Vector3(1, 2, 3), target.spawn);
        }

        [Test]
        public void EnumSetter_IgnoresCase()
        {
            Run("difficulty hard");
            Assert.AreEqual(Difficulty.Hard, target.difficulty);
        }

        [Test]
        public void InvalidValue_IsAnErrorAndKeepsValue()
        {
            var result = registry.Execute("health lots");
            Assert.IsFalse(result.Success);
            StringAssert.Contains("Cannot convert 'lots' to Int32", result.Message);
            Assert.AreEqual(100, target.Health);
        }

        [TestCase("god on", true)]
        [TestCase("god 1", true)]
        [TestCase("god false", false)]
        public void BoolSetter_AcceptsCommonSpellings(string command, bool expected)
        {
            target.god = !expected;
            Run(command);
            Assert.AreEqual(expected, target.god);
        }

        [TestCase("readonlyvalue")]
        [TestCase("readonlyfield")]
        public void ReadOnlyMembers_CannotBeSet(string name)
        {
            var result = registry.Execute(name + " 99");
            Assert.IsFalse(result.Success);
            StringAssert.Contains("read-only", result.Message);
        }

        // --- methods ----------------------------------------------------------------------

        [Test]
        public void Method_WithoutArguments_Executes()
        {
            Assert.AreEqual("ping executed", Run("ping"));
            Assert.AreEqual(1, target.pings);
        }

        [Test]
        public void Method_ReturnValue_IsReported()
        {
            Assert.AreEqual("add returned 3", Run("add 1 2"));
        }

        [Test]
        public void Method_StringReturn_IsPrintedAsIs()
        {
            Assert.AreEqual("hi Bob", Run("greet Bob"));
        }

        [Test]
        public void Method_CommandResultReturn_IsUsedDirectly()
        {
            var result = registry.Execute("fail");
            Assert.IsFalse(result.Success);
            Assert.AreEqual("nope", result.Message);
        }

        [Test]
        public void Method_FewerArguments_FallsBackToDefault()
        {
            Assert.AreEqual("add returned 15", Run("add 5"));
        }

        [Test]
        public void Method_MissingRequiredArgument_ReportsUsage()
        {
            var result = registry.Execute("two 3");
            Assert.IsFalse(result.Success);
            StringAssert.Contains("Missing argument 'b'", result.Message);
            StringAssert.Contains("Usage: two Int32 a, Int32 b", result.Message);
        }

        [Test]
        public void Method_TooManyArguments_ReportsUsage()
        {
            StringAssert.Contains("takes 2 argument(s), got 3", Run("two 1 2 3"));
        }

        [Test]
        public void Method_ExtraWordsFoldIntoTrailingString()
        {
            Run("say hello there world");
            Assert.AreEqual("hello there world", target.lastSaid);
        }

        [Test]
        public void Method_ConvertsArgumentsToParameterTypes()
        {
            Run("say 5");
            Assert.AreEqual("5", target.lastSaid);
        }

        [Test]
        public void Method_Exception_IsReportedNotThrown()
        {
            CommandResult result = default;
            Assert.DoesNotThrow(() => result = registry.Execute("boom"));
            Assert.IsFalse(result.Success);
            StringAssert.Contains("InvalidOperationException: kaboom", result.Message);
        }

        [Test]
        public void Usage_HandlesNullDefault()
        {
            StringAssert.Contains("String text = null", registry.Describe("opt"));
        }

        // --- registration -----------------------------------------------------------------

        [Test]
        public void Register_SameInstanceTwice_DoesNotDuplicate()
        {
            Assert.AreEqual(0, registry.Register(target));
            Run("ping");
            Assert.AreEqual(1, target.pings);
        }

        [Test]
        public void Register_ObjectWithoutCommands_AddsNothing()
        {
            Assert.AreEqual(0, registry.Register(new object()));
        }

        [Test]
        public void Unregister_RemovesCommands()
        {
            registry.Unregister(target);
            Assert.AreEqual(0, registry.Count);
            Assert.IsFalse(registry.Execute("health").Success);
        }

        [Test]
        public void Register_FindsPrivateMembersOfBaseClasses()
        {
            var other = new CommandRegistry();
            var derived = new DerivedTarget();
            other.Register(derived);

            other.Execute("health 3");
            Assert.AreEqual(3, derived.Health);
        }

        [Test]
        public void MultipleInstances_SetterAppliesToAll()
        {
            var second = new CommandTarget();
            registry.Register(second);

            Run("health 9");
            Assert.AreEqual(9, target.Health);
            Assert.AreEqual(9, second.Health);
        }

        // --- search, completion, parsing --------------------------------------------------

        [Test]
        public void Search_MatchesSubstringOfCommandWordOnly()
        {
            var results = registry.Search("heal 50");
            Assert.AreEqual(1, results.Count);
            StringAssert.StartsWith("health [Int32] = 100", results[0]);
        }

        [Test]
        public void Search_EmptyInput_ReturnsNothing()
        {
            CollectionAssert.IsEmpty(registry.Search(""));
        }

        [Test]
        public void Suggest_CarriesTheNameNextToTheDisplayText()
        {
            var results = registry.Suggest("heal 50");
            Assert.AreEqual(1, results.Count);
            Assert.AreEqual("health", results[0].Name);
            Assert.AreEqual(registry.Describe("health"), results[0].Text);
        }

        [TestCase("heal", "health", "health ")]
        [TestCase("heal ", "health", "health ")]
        [TestCase("  heal", "health", "health ")]
        [TestCase("heal 50", "health", "health 50")]
        [TestCase("heal  50 <Player>", "health", "health  50 <Player>")]
        [TestCase("", "health", "health ")]
        public void ReplaceCommandWord_KeepsTheArguments(string input, string name, string expected)
        {
            Assert.AreEqual(expected, CommandRegistry.ReplaceCommandWord(input, name));
        }

        private void AddCommands(params string[] names)
        {
            foreach (var name in names) registry.Add(MethodCommand.FromDelegate(name, new Action(() => { })));
        }

        [Test]
        public void Suggest_RanksExactThenPrefixThenContains_AlphabeticalWithin()
        {
            AddCommands("timescale", "set_time", "time", "realtime", "timer");
            CollectionAssert.AreEqual(
                new[] { "time", "timer", "timescale", "realtime", "set_time" },
                registry.Suggest("TIME").Select(s => s.Name).ToArray());
        }

        [Test]
        public void Complete_TakesTheBestMatch_AndAddsSpace()
        {
            Assert.AreEqual("health ", registry.Complete("hea"));
            Assert.AreEqual("health ", registry.Complete("ealth"), "a name that only contains the word");
            AddCommands("spawn_enemy", "spawn_item");
            Assert.AreEqual("spawn ", registry.Complete("spawn"), "the exact match first");
            Assert.AreEqual("spawn ", registry.Complete("spa"), "then alphabetical");
        }

        [Test]
        public void Complete_ReplacesOnlyTheCommandWord()
        {
            Assert.AreEqual("health 50", registry.Complete("heal 50"));
            Assert.AreEqual("health 50 <Player 1>", registry.Complete("  hea 50 <Player 1>"));
        }

        [Test]
        public void Complete_NoMatch_ReturnsNull()
        {
            Assert.IsNull(registry.Complete("xyz"));
            Assert.IsNull(registry.Complete("xyz 5"));
            Assert.IsNull(registry.Complete(""));
            Assert.IsNull(registry.Complete(null));
        }

        [Test]
        public void Parse_ExtractsSelectorAndQuotedTokens()
        {
            var input = CommandRegistry.Parse("health 5 <Player 1> \"a b\"");
            Assert.IsTrue(input.valid);
            Assert.AreEqual("health", input.command);
            Assert.AreEqual("Player 1", input.selector);
            CollectionAssert.AreEqual(new[] { "5", "a b" }, input.args);
        }
    }
}
