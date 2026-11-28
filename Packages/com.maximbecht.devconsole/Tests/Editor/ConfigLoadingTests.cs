using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DevConsole.Tests
{
    public class ConfigLoadingTests
    {
        private string directory;
        private string path;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "DevConsoleTests_" + Path.GetRandomFileName());
            path = Path.Combine(directory, "cfgs", "cfg.yaml");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void MissingFile_ReturnsEmptyAndCreatesFile()
        {
            // Regression: a first launch (no cfg yet) used to return null, which threw a
            // NullReferenceException in Initialize() before any command was registered.
            var result = ConsoleParameterManager.LoadYamlToDictionary(path);

            Assert.IsNotNull(result);
            Assert.AreEqual(0, result.Count);
            Assert.IsTrue(File.Exists(path));
            // The file handle must be closed again (it used to leak and lock the file).
            Assert.DoesNotThrow(() => File.Delete(path));
        }

        [Test]
        public void EmptyFile_ReturnsEmpty()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "");

            var result = ConsoleParameterManager.LoadYamlToDictionary(path);
            Assert.IsNotNull(result);
            Assert.AreEqual(0, result.Count);
        }

        [Test]
        public void ValidYaml_IsRead()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "testvar: 12\nteststring: \"hello\"\n");

            var result = ConsoleParameterManager.LoadYamlToDictionary(path);
            Assert.AreEqual("12", result["testvar"].ToString());
            Assert.AreEqual("hello", result["teststring"].ToString());
        }

        [Test]
        public void InvalidYaml_WarnsAndReturnsEmpty()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "key: [unclosed\n  - : :");

            LogAssert.Expect(LogType.Warning, new Regex("Invalid config"));
            var result = ConsoleParameterManager.LoadYamlToDictionary(path);
            Assert.IsNotNull(result);
            Assert.AreEqual(0, result.Count);
        }
    }
}
