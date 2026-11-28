using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace MaximBecht.DevConsole.Tests
{
    public class ConsoleTypeConverterTests
    {
        private CultureInfo previousCulture;

        // Run every conversion under a comma-decimal culture to catch locale bugs.
        [SetUp]
        public void SetUp()
        {
            previousCulture = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
        }

        [TearDown]
        public void TearDown() => Thread.CurrentThread.CurrentCulture = previousCulture;

        private static object Convert(string raw, Type type)
        {
            Assert.IsTrue(ConsoleTypeConverter.TryConvert(raw, type, out object result), $"'{raw}' -> {type.Name} failed");
            return result;
        }

        [Test] public void Parses_Int() => Assert.AreEqual(-42, Convert("-42", typeof(int)));
        [Test] public void Parses_Long() => Assert.AreEqual(9000000000L, Convert("9000000000", typeof(long)));
        [Test] public void Parses_Float() => Assert.AreEqual(5.5f, Convert("5.5", typeof(float)));
        [Test] public void Parses_Double() => Assert.AreEqual(0.125, Convert("0.125", typeof(double)));
        [Test] public void String_KeepsWhitespace() => Assert.AreEqual(" a ", Convert(" a ", typeof(string)));
        [Test] public void NullableInt() => Assert.AreEqual(3, Convert("3", typeof(int?)));
        [Test] public void Parses_Vector2() => Assert.AreEqual(new Vector2(1.5f, -2), Convert("1.5,-2", typeof(Vector2)));
        [Test] public void Parses_Vector3_WithParentheses() => Assert.AreEqual(new Vector3(1, 2, 3), Convert("(1,2,3)", typeof(Vector3)));
        [Test] public void Color_Html() => Assert.AreEqual(UnityEngine.Color.red, Convert("#FF0000", typeof(Color)));
        [Test] public void Color_Named() => Assert.AreEqual(UnityEngine.Color.white, Convert("white", typeof(Color)));
        [Test] public void Color_Components() => Assert.AreEqual(new Color(1, 0.5f, 0, 1), Convert("1,0.5,0", typeof(Color)));

        [TestCase("1.5", typeof(int))]
        [TestCase("abc", typeof(float))]
        [TestCase("1,2", typeof(Vector3))]
        [TestCase("maybe", typeof(bool))]
        [TestCase("Impossible", typeof(DayOfWeek))]
        [TestCase("99", typeof(DayOfWeek))]
        [TestCase("", typeof(int))]
        public void InvalidInput_Fails(string raw, Type type)
        {
            Assert.IsFalse(ConsoleTypeConverter.TryConvert(raw, type, out _));
        }

        [TestCase("John", "John")]
        [TestCase("John Doe", "\"John Doe\"")]
        [TestCase("", "\"\"")]
        public void FormatForScript_QuotesStringsWhenNeeded(string value, string expected)
        {
            Assert.AreEqual(expected, ConsoleTypeConverter.FormatForScript(value));
        }

        [Test]
        public void Format_IsCultureInvariant()
        {
            Assert.AreEqual("5.5", ConsoleTypeConverter.Format(5.5f));
            Assert.AreEqual("1,2.5,3", ConsoleTypeConverter.Format(new Vector3(1, 2.5f, 3)));
            Assert.AreEqual("null", ConsoleTypeConverter.Format(null));
        }
    }
}
