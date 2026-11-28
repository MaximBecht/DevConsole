using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// Entry point of the console: register commands from code, execute input, run command scripts and
    /// control whether the console is available in this build.
    /// </summary>
    public static class DevConsole
    {
        // ---------------------------------------------------------------- availability

#if DEVCONSOLE_IN_RELEASE
        private const bool ReleaseOptIn = true;
#else
        private const bool ReleaseOptIn = false;
#endif

        /// <summary>
        /// True in the Editor and Development builds. In release builds only when the scripting define
        /// <c>DEVCONSOLE_IN_RELEASE</c> is set; otherwise registration is skipped and the view removes itself.
        /// </summary>
        public static bool IsAvailable { get; private set; } = ResolveAvailability(Debug.isDebugBuild, ReleaseOptIn).available;

        // Debug.isDebugBuild: true in the Editor and in Development builds (the DEVELOPMENT_BUILD define
        // is deprecated as of Unity 6.6).
        private static bool enabled = ResolveAvailability(Debug.isDebugBuild, ReleaseOptIn).enabledByDefault;

        /// <summary>
        /// Whether the console can be opened. Defaults to true in the Editor and Development builds and
        /// to false in release builds with <c>DEVCONSOLE_IN_RELEASE</c>, so a game can unlock it its own
        /// way (secret key combo, settings menu, ...). Always false when <see cref="IsAvailable"/> is false.
        /// </summary>
        public static bool Enabled
        {
            get => enabled;
            set
            {
                bool newValue = value && IsAvailable;
                if (newValue == enabled) return;
                enabled = newValue;
                EnabledChanged?.Invoke(enabled);
            }
        }

        public static event Action<bool> EnabledChanged;

        internal static (bool available, bool enabledByDefault) ResolveAvailability(bool developmentBuild, bool releaseOptIn) =>
            (developmentBuild || releaseOptIn, developmentBuild);

        // ---------------------------------------------------------------- settings

        /// <summary>Directory for <c>exec</c>/<c>save</c> files. Default: <c>persistentDataPath/cfgs</c>.</summary>
        public static string ConfigDirectory { get; set; }

        /// <summary>
        /// Scripts executed once after the first scene loaded, in order; missing files are skipped.
        /// Default: <c>config.cfg</c> (written by <c>save</c>), then <c>autoexec.cfg</c> (yours).
        /// Set it from a <c>[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]</c> method to change it.
        /// </summary>
        public static string[] AutoExecFiles { get; set; } = { "config.cfg", "autoexec.cfg" };

        /// <summary>Register attributed members of every MonoBehaviour in scenes as they load.</summary>
        public static bool AutoRegisterSceneObjects { get; set; } = true;

        /// <summary>Log startup timings and script results to the Unity console.</summary>
        public static bool VerboseLogging { get; set; }

        public const int MaxHistory = 100;
        private const int MaxExecDepth = 8;

        // ---------------------------------------------------------------- state

        /// <summary>The global command registry.</summary>
        public static CommandRegistry Registry { get; private set; } = new CommandRegistry();

        private static readonly List<string> history = new();
        private static int execDepth;
        private static bool initialized;

        public static IReadOnlyList<string> History => history;

        /// <summary>Raised by the <c>clear</c> command; the view empties its output.</summary>
        public static event Action ClearRequested;

        // ---------------------------------------------------------------- lifecycle

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // Also runs when "Enter Play Mode Options" skip the domain reload: nothing may leak
            // from the previous play session.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Registry = new CommandRegistry();
            history.Clear();
            execDepth = 0;
            initialized = false;
            ClearRequested = null;
            EnabledChanged = null;
            var availability = ResolveAvailability(Debug.isDebugBuild, ReleaseOptIn);
            IsAvailable = availability.available;
            enabled = availability.enabledByDefault;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterStaticCommandsOnStartup()
        {
            if (!IsAvailable) return;
            var stopwatch = Stopwatch.StartNew();
            int count = RegisterStaticCommands();
            if (VerboseLogging) Debug.Log($"[DevConsole] {count} static command(s) registered in {stopwatch.ElapsedMilliseconds} ms.");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeAfterFirstScene()
        {
            if (!IsAvailable || initialized) return;
            initialized = true;

            if (AutoRegisterSceneObjects) RegisterSceneObjects();
            SceneManager.sceneLoaded += OnSceneLoaded;

            foreach (var file in AutoExecFiles ?? Array.Empty<string>())
            {
                if (ResolveScriptPath(file) == null) continue;
                var result = ExecuteFile(file);
                if (!result.Success) Debug.LogWarning("[DevConsole] " + result.Message);
                else if (VerboseLogging) Debug.Log("[DevConsole] " + result.Message);
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (AutoRegisterSceneObjects) RegisterScene(scene);
        }

        /// <summary>
        /// Registers static <c>[ConsoleParameter]</c>/<c>[ConsoleMethod]</c> members of every loaded
        /// assembly that references DevConsole. Runs automatically before the first scene loads.
        /// </summary>
        public static int RegisterStaticCommands()
        {
            var own = typeof(DevConsole).Assembly;
            string ownName = own.GetName().Name;
            int count = 0;
#if UNITY_6000_6_OR_NEWER
            var assemblies = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
#endif
            foreach (var assembly in assemblies)
            {
                if (assembly.IsDynamic) continue;
                if (assembly != own && !assembly.GetReferencedAssemblies().Any(a => a.Name == ownName)) continue;
                count += Registry.RegisterStatics(assembly);
            }
            return count;
        }

        // ---------------------------------------------------------------- objects

        /// <summary>Registers the attributed instance members of <paramref name="instance"/>. Idempotent.</summary>
        public static int Register(object instance) => IsAvailable ? Registry.Register(instance) : 0;

        /// <summary>Removes all commands owned by <paramref name="instance"/>.</summary>
        public static void Unregister(object instance)
        {
            if (IsAvailable) Registry.Unregister(instance);
        }

        /// <summary>Registers every MonoBehaviour that is currently loaded (active or not, all scenes).</summary>
        public static int RegisterSceneObjects()
        {
            if (!IsAvailable) return 0;
#if UNITY_6000_6_OR_NEWER
            var behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
#else
            var behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
            int count = 0;
            foreach (var behaviour in behaviours) count += Registry.Register(behaviour);
            return count;
        }

        /// <summary>Registers every MonoBehaviour in <paramref name="scene"/> (done automatically on scene load).</summary>
        public static int RegisterScene(Scene scene)
        {
            if (!IsAvailable || !scene.isLoaded) return 0;
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour != null) count += Registry.Register(behaviour);
                }
            }
            return count;
        }

        // ---------------------------------------------------------------- code API

        /// <summary>
        /// Adds a command backed by a delegate. Pass <paramref name="owner"/> (e.g. <c>this</c>) to have it
        /// removed with <see cref="Unregister"/> or when that UnityEngine.Object is destroyed.
        /// </summary>
        public static void AddCommand(string name, Action action, string description = null, object owner = null) => AddDelegate(name, action, description, owner);
        public static void AddCommand<T1>(string name, Action<T1> action, string description = null, object owner = null) => AddDelegate(name, action, description, owner);
        public static void AddCommand<T1, T2>(string name, Action<T1, T2> action, string description = null, object owner = null) => AddDelegate(name, action, description, owner);
        public static void AddCommand<T1, T2, T3>(string name, Action<T1, T2, T3> action, string description = null, object owner = null) => AddDelegate(name, action, description, owner);
        public static void AddCommand<TResult>(string name, Func<TResult> func, string description = null, object owner = null) => AddDelegate(name, func, description, owner);
        public static void AddCommand<T1, TResult>(string name, Func<T1, TResult> func, string description = null, object owner = null) => AddDelegate(name, func, description, owner);
        public static void AddCommand<T1, T2, TResult>(string name, Func<T1, T2, TResult> func, string description = null, object owner = null) => AddDelegate(name, func, description, owner);
        public static void AddCommand<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> func, string description = null, object owner = null) => AddDelegate(name, func, description, owner);

        /// <summary>
        /// Adds a variable: <c>name</c> prints <paramref name="getter"/>, <c>name value</c> calls
        /// <paramref name="setter"/> (omit it for read-only values).
        /// </summary>
        public static void AddVariable<T>(string name, Func<T> getter, Action<T> setter = null, string description = null, object owner = null)
        {
            if (!IsAvailable) return;
            if (getter == null) throw new ArgumentNullException(nameof(getter));
            Registry.Add(new ParameterCommand(name, description, owner, typeof(T),
                () => getter(),
                setter == null ? null : value => setter((T)value)));
        }

        /// <summary>Removes every command named <paramref name="name"/>.</summary>
        public static bool RemoveCommand(string name) => IsAvailable && Registry.Remove(name);

        private static void AddDelegate(string name, Delegate action, string description, object owner)
        {
            if (!IsAvailable) return;
            Registry.Add(MethodCommand.FromDelegate(name, action, description, owner));
        }

        // ---------------------------------------------------------------- execution

        /// <summary>Executes one console line, e.g. <c>health 50 &lt;Player 2&gt;</c>.</summary>
        public static CommandResult Execute(string input) =>
            IsAvailable ? Registry.Execute(input) : CommandResult.Error("DevConsole is not available in this build.");

        /// <summary>Records a line typed by the player (consecutive duplicates are skipped).</summary>
        public static void AddToHistory(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return;
            input = input.Trim();
            if (history.Count > 0 && history[history.Count - 1] == input) return;
            history.Add(input);
            if (history.Count > MaxHistory) history.RemoveAt(0);
        }

        public static void RequestClear() => ClearRequested?.Invoke();

        // ---------------------------------------------------------------- scripts

        private static string EffectiveConfigDirectory =>
            string.IsNullOrEmpty(ConfigDirectory) ? Path.Combine(Application.persistentDataPath, "cfgs") : ConfigDirectory;

        /// <summary>
        /// Finds a script: absolute path, then <see cref="ConfigDirectory"/>, then
        /// <c>StreamingAssets/cfgs</c> (for defaults that ship with the game). Null if not found.
        /// </summary>
        public static string ResolveScriptPath(string file)
        {
            if (string.IsNullOrWhiteSpace(file)) return null;
            if (Path.IsPathRooted(file)) return File.Exists(file) ? file : null;

            foreach (var directory in new[] { EffectiveConfigDirectory, Path.Combine(Application.streamingAssetsPath, "cfgs") })
            {
                string candidate = Path.Combine(directory, file);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        /// <summary>Executes a command script (one command per line, <c>//</c> or <c>#</c> comments).</summary>
        public static CommandResult ExecuteFile(string file)
        {
            if (!IsAvailable) return CommandResult.Error("DevConsole is not available in this build.");

            string path = ResolveScriptPath(file);
            if (path == null)
                return CommandResult.Error($"Script '{file}' not found in '{EffectiveConfigDirectory}' or StreamingAssets/cfgs.");
            if (execDepth >= MaxExecDepth)
                return CommandResult.Error($"exec nested deeper than {MaxExecDepth} levels (does '{file}' exec itself?).");

            execDepth++;
            try
            {
                return Registry.ExecuteLines(File.ReadAllLines(path), Path.GetFileName(path));
            }
            catch (IOException e)
            {
                return CommandResult.Error($"Could not read '{path}': {e.Message}");
            }
            finally
            {
                execDepth--;
            }
        }

        /// <summary>
        /// Writes every writable global variable (static members and <see cref="AddVariable{T}"/>) as
        /// commands into <paramref name="file"/>. Object-bound values are not saved: they belong to scene
        /// instances that may not exist on the next start.
        /// </summary>
        public static CommandResult SaveConfig(string file = "config.cfg")
        {
            if (!IsAvailable) return CommandResult.Error("DevConsole is not available in this build.");

            string path = Path.IsPathRooted(file) ? file : Path.Combine(EffectiveConfigDirectory, file);
            var lines = new List<string> { $"// Written by DevConsole 'save' on {DateTime.Now:yyyy-MM-dd HH:mm}. Edits are overwritten on the next save." };
            foreach (var parameter in Registry.AllCommands.OfType<ParameterCommand>()
                         .Where(p => p.Owner == null && p.CanWrite)
                         .OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                try
                {
                    lines.Add($"{parameter.Name} {ConsoleTypeConverter.FormatForScript(parameter.GetValue())}");
                }
                catch (Exception e)
                {
                    lines.Add($"// {parameter.Name}: {e.GetType().Name}");
                }
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, lines);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return CommandResult.Error($"Could not write '{path}': {e.Message}");
            }
            return CommandResult.Ok($"Saved {lines.Count - 1} value(s) to {path}");
        }

        // ---------------------------------------------------------------- tests

        /// <summary>Fresh state for tests: new registry with the built-in commands only.</summary>
        internal static void ResetForTests(bool registerBuiltins = true)
        {
            ResetStatics();
            if (registerBuiltins) Registry.RegisterStatics(typeof(BuiltinCommands));
        }

        internal static void OverrideAvailabilityForTests(bool available, bool enabledNow)
        {
            IsAvailable = available;
            enabled = available && enabledNow;
        }
    }
}
