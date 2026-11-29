using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace MaximBecht.DevConsole.Tests
{
    /// <summary>
    /// Load tests for the console output. They feed messages straight into the log handler, so
    /// Unity's own logging cost is left out and only the console's cost is measured. Numbers go to
    /// the test output and to Logs/DevConsoleStress.txt; the assertions only check correctness.
    /// </summary>
    [Category("Stress")]
    public class DevConsoleStressTests
    {
        private const int MaxLines = 1000;

        // A typical editor stack trace for a Debug.Log from game code.
        private const string StackTrace =
            "UnityEngine.Debug:Log (object)\n" +
            "Game.Enemies.EnemySpawner:SpawnWave (int) (at Assets/Game/Enemies/EnemySpawner.cs:118)\n" +
            "Game.Enemies.EnemySpawner:Update () (at Assets/Game/Enemies/EnemySpawner.cs:64)\n";

        private ProfilerRecorder gcPerFrame;
        private GameObject consoleObject;
        private DevConsoleView view;

        private static string ReportPath => Path.Combine(Application.dataPath, "..", "Logs", "DevConsoleStress.txt");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            DevConsole.ResetForTests();
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DevConsolePlayModeTests.PrefabPath);
            consoleObject = Object.Instantiate(prefab);
            view = consoleObject.GetComponent<DevConsoleView>();
            view.MaxLines = MaxLines;
            gcPerFrame = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            yield return null;
#else
            Assert.Ignore("Prefab-based tests run in the Editor only.");
            yield break;
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            gcPerFrame.Dispose();
            if (consoleObject != null) Object.Destroy(consoleObject);
            yield return null;
            DevConsole.ResetForTests();
        }

        [UnityTest]
        public IEnumerator Burst_10000Lines_Open() => Burst("burst 10000, open", open: true);

        [UnityTest]
        public IEnumerator Burst_10000Lines_Closed() => Burst("burst 10000, closed", open: false);

        [UnityTest]
        public IEnumerator Sustained_100LinesPerFrame_Open() => Sustained("100/frame x 300 frames, open", open: true);

        [UnityTest]
        public IEnumerator Sustained_100LinesPerFrame_Closed() => Sustained("100/frame x 300 frames, closed", open: false);

        [UnityTest]
        public IEnumerator LongMessages_Open()
        {
            view.OpenConsole();
            yield return null;
            double idle = 0;
            yield return MeasureIdle(ms => idle = ms);

            var oneLine = new string('x', 100_000);
            var manyLines = string.Join("\n", Enumerable.Range(0, 500).Select(i => "line " + i));

            var drain = Drain(() =>
            {
                view.HandleLog(oneLine, StackTrace, LogType.Log);
                view.HandleLog(manyLines, StackTrace, LogType.Warning);
            });
            var frames = new List<double>();
            yield return MeasureFrames(10, frames);

            Report("long messages (100k chars + 500 lines), open", idle, drain, frames);
            Assert.AreEqual(2, view.LineCount);
        }

        [UnityTest]
        public IEnumerator ManyThreads_AllMessagesArrive()
        {
            const int threads = 8, perThread = 2_500;
            var tasks = Enumerable.Range(0, threads).Select(t => Task.Run(() =>
            {
                for (int i = 0; i < perThread; i++) view.HandleLog($"thread {t} msg {i}", StackTrace, LogType.Log);
            })).ToArray();
            Task.WaitAll(tasks);

            allocated = 0;
            var drain = Drain(() => { });
            var frames = new List<double>();
            yield return MeasureFrames(1, frames);

            Report($"{threads} threads x {perThread}, closed", 0, drain, frames);
            Assert.AreEqual(MaxLines, view.LineCount);
        }

        private IEnumerator Burst(string name, bool open)
        {
            if (open) view.OpenConsole();
            yield return null;
            double idle = 0;
            yield return MeasureIdle(ms => idle = ms);

            var drain = Drain(() =>
            {
                for (int i = 0; i < 10_000; i++) view.HandleLog("burst message " + i, StackTrace, LogType.Log);
            });
            var frames = new List<double>();
            yield return MeasureFrames(10, frames);

            Report(name, idle, drain, frames);
            Assert.AreEqual(MaxLines, view.LineCount);
        }

        private IEnumerator Sustained(string name, bool open)
        {
            if (open) view.OpenConsole();
            yield return null;
            double idle = 0;
            yield return MeasureIdle(ms => idle = ms);

            var frames = new List<double>();
            int counter = 0;
            yield return MeasureFrames(300, frames, () =>
            {
                for (int i = 0; i < 100; i++) view.HandleLog("sustained message " + counter++, StackTrace, LogType.Log);
            });

            Report(name, idle, 0, frames);
            Assert.AreEqual(MaxLines, view.LineCount);
        }

        private double Drain(Action enqueue)
        {
            enqueue();
            var watch = Stopwatch.StartNew();
            view.DrainPendingLogs();
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }

        private static double Now => Time.realtimeSinceStartupAsDouble * 1000.0;

        // Frame times, plus the GC allocation of each finished frame (the first one includes any
        // drain that ran just before the call).
        private IEnumerator MeasureFrames(int count, List<double> frames, Action perFrame = null)
        {
            double last = Now;
            for (int i = 0; i < count; i++)
            {
                perFrame?.Invoke();
                yield return null;
                double now = Now;
                frames.Add(now - last);
                last = now;
                allocated += gcPerFrame.LastValue;
            }
        }

        private long allocated;

        private IEnumerator MeasureIdle(Action<double> result)
        {
            var frames = new List<double>();
            yield return MeasureFrames(20, frames);
            allocated = 0;
            result(Median(frames));
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        private void Report(string name, double idleMs, double drainMs, List<double> frames)
        {
            int elements = view.RootElement.Q(className: "console").Query<VisualElement>().Build().Count();
            var line = new StringBuilder()
                .Append(DateTime.Now.ToString("HH:mm:ss")).Append("  ").Append(name.PadRight(46))
                .Append(FormattableString.Invariant($" drain {drainMs,7:0.0} ms  GC {allocated / 1048576.0,7:0.0} MB"))
                .Append(FormattableString.Invariant($"  frames: idle {idleMs,5:0.0} median {Median(frames),7:0.0} max {(frames.Count > 0 ? frames.Max() : 0),7:0.0} ms"))
                .Append($"  elements {elements,5}")
                .ToString();

            TestContext.WriteLine(line);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.AppendAllText(ReportPath, line + Environment.NewLine);
        }
    }
}
