using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;

namespace MaximBecht.DevConsole.Tests
{
    public class ConsoleBufferTests
    {
        [Test]
        public void Add_BelowCapacity_KeepsOrder()
        {
            var buffer = new ConsoleBuffer<int>(5);
            Assert.IsFalse(buffer.Add(1));
            Assert.IsFalse(buffer.Add(2));
            CollectionAssert.AreEqual(new[] { 1, 2 }, buffer.ToArray());
        }

        [Test]
        public void Add_WhenFull_DropsOldest()
        {
            var buffer = new ConsoleBuffer<int>(3);
            for (int i = 0; i < 3; i++) buffer.Add(i);
            Assert.IsTrue(buffer.Add(3));
            Assert.IsTrue(buffer.Add(4));
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, buffer.ToArray());
            Assert.AreEqual(2, buffer[0]);
            Assert.AreEqual(4, buffer[2]);
        }

        [Test]
        public void Indexer_OutOfRange_Throws()
        {
            var buffer = new ConsoleBuffer<int>(3);
            buffer.Add(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = buffer[1]; });
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = buffer[-1]; });
        }

        [Test]
        public void Capacity_ShrinkAndGrow_KeepsNewest()
        {
            var buffer = new ConsoleBuffer<int>(5);
            for (int i = 0; i < 8; i++) buffer.Add(i); // wrapped: 3..7

            buffer.Capacity = 2;
            CollectionAssert.AreEqual(new[] { 6, 7 }, buffer.ToArray());

            buffer.Capacity = 4;
            buffer.Add(8);
            buffer.Add(9);
            CollectionAssert.AreEqual(new[] { 6, 7, 8, 9 }, buffer.ToArray());
            Assert.IsTrue(buffer.Add(10));
            CollectionAssert.AreEqual(new[] { 7, 8, 9, 10 }, buffer.ToArray());
        }

        [Test]
        public void Clear_Empties()
        {
            var buffer = new ConsoleBuffer<int>(3);
            for (int i = 0; i < 5; i++) buffer.Add(i);
            buffer.Clear();
            Assert.AreEqual(0, buffer.Count);
            buffer.Add(9);
            CollectionAssert.AreEqual(new[] { 9 }, buffer.ToArray());
        }

        [Test]
        public void AsIList_IsReadOnlyView()
        {
            var buffer = new ConsoleBuffer<string>(2);
            buffer.Add("a");
            buffer.Add("b");
            buffer.Add("c");
            IList list = buffer;

            Assert.AreEqual(2, list.Count);
            Assert.AreEqual("b", list[0]);
            Assert.AreEqual(1, list.IndexOf("c"));
            Assert.AreEqual(-1, list.IndexOf("a"));
            Assert.IsTrue(list.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => list.Add("d"));
        }
    }
}
