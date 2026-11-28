using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

using Debug = UnityEngine.Debug;

namespace DevConsole
{
    internal struct ConsoleInput
    {
        public string command;
        public string selector;
        public string[] rawArgs;
        public bool valid;

        public static ConsoleInput Invalid() => new ConsoleInput { rawArgs = Array.Empty<string>(), valid = false };

        public bool HasArgs => rawArgs != null && rawArgs.Length > 0;
        public bool IsGetter() => command != null && !HasArgs;
        public bool IsSetter() => command != null && HasArgs && selector == null;
        public bool IsSetterWithSelector() => command != null && HasArgs && selector != null;
    }


    public static class ConsoleParameterManager
    {
        private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // Matches <selector>, "quoted strings" or plain words.
        private static readonly Regex TokenPattern = new Regex("<[^>]*>|\"[^\"]*\"|\\S+", RegexOptions.Compiled);

        private static Dictionary<string, object> initialParameterValues = new();
        private static readonly Dictionary<string, List<IConsoleCommands>> keyToCommands = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<object> registeredInstances = new(ReferenceComparer.Instance);
        private static readonly Dictionary<Type, MemberInfo[]> commandMembersByType = new();

        private const string configFilepath = "cfgs/cfg.yaml";
        private static string ConfigFilepath => Path.Combine(Application.persistentDataPath, configFilepath);
        private static bool loadedInitialParameterValues = false;

        /// <summary>Log registration timings and config contents to the Unity console.</summary>
        public static bool VerboseLogging { get; set; } = false;

        /// <summary>Number of distinct command keys currently registered.</summary>
        public static int CommandCount => keyToCommands.Count;

        /// <summary>Values read from the YAML config at startup (not yet applied to parameters).</summary>
        public static IReadOnlyDictionary<string, object> InitialParameterValues => initialParameterValues;

        // Runs before any scene loads, also when "Enter Play Mode Options" skip the domain reload,
        // so registrations from the previous play session never leak into the next one.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ClearAll();
            initialParameterValues = new Dictionary<string, object>();
            loadedInitialParameterValues = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            try
            {
                LoadInitialParameterValues(ConfigFilepath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ConsoleParameterManager] Could not load config '{ConfigFilepath}': {e.Message}");
            }

            RegisterSceneObjects();

            if (VerboseLogging && loadedInitialParameterValues)
            {
                Debug.Log("[ConsoleParameterManager] Initial parameter values were successfully loaded.");
            }
        }

        #region Registration

        /// <summary>
        /// Registers every loaded MonoBehaviour (active or not). Called automatically after the first
        /// scene load; call it again after loading additional scenes.
        /// </summary>
        public static void RegisterSceneObjects()
        {
            var stopwatch = Stopwatch.StartNew();
#if UNITY_6000_6_OR_NEWER
            var allBehaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
#else
            var allBehaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
            foreach (var monoInstance in allBehaviours)
            {
                Register(monoInstance);
            }
            stopwatch.Stop();

            if (VerboseLogging)
            {
                Debug.Log($"[ConsoleParameterManager] Registering {keyToCommands.Count} console commands took {stopwatch.ElapsedMilliseconds} ms.");
            }
        }

        /// <summary>
        /// Registers all [ConsoleParameter]/[ConsoleMethod] members of <paramref name="instance"/>.
        /// Use this for objects spawned at runtime. Registering the same instance twice is a no-op.
        /// </summary>
        /// <returns>The number of commands added.</returns>
        public static int Register(object instance)
        {
            if (!IsAlive(instance) || !registeredInstances.Add(instance)) return 0;

            int added = 0;
            foreach (var member in GetCommandMembers(instance.GetType()))
            {
                IConsoleCommands command = null;
                switch (member)
                {
                    case FieldInfo field when field.GetCustomAttribute<ConsoleParameterAttribute>() is { } fieldAttr:
                        fieldAttr.FieldInfo = field;
                        command = fieldAttr;
                        break;
                    case PropertyInfo property when property.GetCustomAttribute<ConsoleParameterAttribute>() is { } propAttr:
                        propAttr.PropertyInfo = property;
                        command = propAttr;
                        break;
                    case MethodInfo method when method.GetCustomAttribute<ConsoleMethodAttribute>() is { } methodAttr:
                        methodAttr.MethodInfo = method;
                        command = methodAttr;
                        break;
                }
                if (command == null) continue;

                // GetCustomAttribute returns a fresh attribute object per call, so binding state per instance is safe.
                command.Instance = instance;
                if (!keyToCommands.TryGetValue(command.Key, out var list))
                {
                    list = new List<IConsoleCommands>();
                    keyToCommands[command.Key] = list;
                }
                list.Add(command);
                added++;
            }
            return added;
        }

        /// <summary>Removes all commands bound to <paramref name="instance"/>.</summary>
        public static void Unregister(object instance)
        {
            if (instance == null || !registeredInstances.Remove(instance)) return;

            var emptyKeys = new List<string>();
            foreach (var pair in keyToCommands)
            {
                pair.Value.RemoveAll(c => ReferenceEquals(c.Instance, instance));
                if (pair.Value.Count == 0) emptyKeys.Add(pair.Key);
            }
            foreach (var key in emptyKeys) keyToCommands.Remove(key);
        }

        internal static void ClearAll()
        {
            keyToCommands.Clear();
            registeredInstances.Clear();
        }

        private static MemberInfo[] GetCommandMembers(Type type)
        {
            if (commandMembersByType.TryGetValue(type, out var cached)) return cached;

            var members = new List<MemberInfo>();
            // Walk the hierarchy: GetFields() on a derived type does not return private members of its base classes.
            for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
            {
                members.AddRange(t.GetFields(InstanceMembers).Where(f => f.IsDefined(typeof(ConsoleParameterAttribute), false)));
                members.AddRange(t.GetProperties(InstanceMembers).Where(p => p.IsDefined(typeof(ConsoleParameterAttribute), false)));
                members.AddRange(t.GetMethods(InstanceMembers).Where(m => m.IsDefined(typeof(ConsoleMethodAttribute), false)));
            }

            cached = members.ToArray();
            commandMembersByType[type] = cached;
            return cached;
        }

        private static bool IsAlive(object instance) =>
            instance is UnityEngine.Object unityObject ? unityObject != null : instance != null;

        /// <summary>Returns the live entries for a key, dropping commands whose UnityEngine.Object was destroyed.</summary>
        private static bool TryGetLiveEntries(string key, out List<IConsoleCommands> entries)
        {
            if (!keyToCommands.TryGetValue(key, out entries)) return false;

            int removed = entries.RemoveAll(c => !IsAlive(c.Instance));
            if (removed > 0)
            {
                registeredInstances.RemoveWhere(i => !IsAlive(i));
                if (entries.Count == 0)
                {
                    keyToCommands.Remove(key);
                    return false;
                }
            }
            return true;
        }

        private static string InstanceName(object instance) =>
            instance is UnityEngine.Object unityObject ? unityObject.name : instance?.ToString();

        #endregion

        #region Execution

        public static string HandleCommand(string rawInput)
        {
            ConsoleInput input = ParseConsoleInput(rawInput);
            if (!input.valid)
                return "Invalid Command";

            if (!TryGetLiveEntries(input.command, out var entries))
                return $"Key '{input.command}' not found.";

            IEnumerable<IConsoleCommands> targets = entries;
            if (input.selector != null)
            {
                targets = entries.Where(e => string.Equals(InstanceName(e.Instance), input.selector, StringComparison.OrdinalIgnoreCase)).ToList();
                if (!targets.Any())
                    return $"No instance named '{input.selector}' has '{input.command}'.";
            }

            // Copy: executing a command may register/unregister objects and mutate the list.
            var targetList = targets.ToList();
            bool showInstance = targetList.Count > 1 || input.selector != null;

            var result = new StringBuilder();
            foreach (var entry in targetList)
            {
                string line = entry switch
                {
                    ConsoleParameterAttribute parameter => ExecuteParameterCommand(input, parameter),
                    ConsoleMethodAttribute method => ExecuteMethodCommand(input, method, out _),
                    _ => null,
                };
                if (line == null) continue;

                if (result.Length > 0) result.Append('\n');
                result.Append(line);
                if (showInstance) result.Append($" [{InstanceName(entry.Instance)}]");
            }
            return result.ToString();
        }

        private static string ExecuteParameterCommand(ConsoleInput input, ConsoleParameterAttribute attr)
        {
            try
            {
                if (input.IsGetter())
                {
                    string value = ConsoleTypeConverter.Format(attr.Value);
                    return string.IsNullOrEmpty(attr.Description)
                        ? $"{attr.Key} = {value}"
                        : $"{attr.Key} = {value} - {attr.Description}";
                }

                // Strings take the whole remainder ("name John Doe"); multi-component values may be
                // typed with spaces ("pos 1 2 3") and are joined with commas.
                string raw = attr.ParameterType == typeof(string) ? string.Join(" ", input.rawArgs)
                           : input.rawArgs.Length == 1 ? input.rawArgs[0]
                           : string.Join(",", input.rawArgs);

                return attr.TrySetFromString(raw, out string error)
                    ? $"{attr.Key} set to {ConsoleTypeConverter.Format(attr.Value)}"
                    : error;
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException { InnerException: { } ie } ? ie : e;
                return $"Error on '{attr.Key}': {inner.GetType().Name}: {inner.Message}";
            }
        }

        private static string ExecuteMethodCommand(ConsoleInput input, ConsoleMethodAttribute attr, out object returnValue)
        {
            returnValue = null;
            var parameters = attr.Parameters;
            var rawArgs = input.rawArgs ?? Array.Empty<string>();

            // Extra words fold into a trailing string parameter: "say hello world".
            if (rawArgs.Length > parameters.Length)
            {
                if (parameters.Length > 0 && parameters[parameters.Length - 1].ParameterType == typeof(string))
                {
                    int last = parameters.Length - 1;
                    rawArgs = rawArgs.Take(last).Append(string.Join(" ", rawArgs.Skip(last))).ToArray();
                }
                else
                {
                    return $"'{attr.Key}' takes {parameters.Length} argument(s), got {rawArgs.Length}. Usage: {attr.Key} {attr.ParameterInfoString}";
                }
            }

            var args = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                if (i < rawArgs.Length)
                {
                    if (!ConsoleTypeConverter.TryConvert(rawArgs[i], parameter.ParameterType, out args[i]))
                        return $"Cannot convert '{rawArgs[i]}' to {parameter.ParameterType.Name} for parameter '{parameter.Name}'.";
                }
                else if (parameter.HasDefaultValue)
                {
                    args[i] = parameter.DefaultValue;
                }
                else
                {
                    return $"Missing argument '{parameter.Name}' ({parameter.ParameterType.Name}). Usage: {attr.Key} {attr.ParameterInfoString}";
                }
            }

            try
            {
                returnValue = attr.MethodInfo.Invoke(attr.Instance, args);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                return $"{attr.Key} failed: {e.InnerException.GetType().Name}: {e.InnerException.Message}";
            }
            catch (Exception e)
            {
                return $"{attr.Key} failed: {e.GetType().Name}: {e.Message}";
            }

            return attr.MethodInfo.ReturnType == typeof(void)
                ? $"{attr.Key} executed"
                : $"{attr.Key} returned {ConsoleTypeConverter.Format(returnValue)}";
        }

        internal static ConsoleInput ParseConsoleInput(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return ConsoleInput.Invalid();

            var tokens = new List<string>();
            string selector = null;

            foreach (Match match in TokenPattern.Matches(rawInput))
            {
                string val = match.Value;
                if (val.Length >= 2 && val[0] == '<' && val[val.Length - 1] == '>')
                {
                    selector = val.Substring(1, val.Length - 2).Trim();
                }
                else if (val.Length >= 2 && val[0] == '"' && val[val.Length - 1] == '"')
                {
                    tokens.Add(val.Substring(1, val.Length - 2));
                }
                else
                {
                    tokens.Add(val);
                }
            }

            if (tokens.Count == 0) return ConsoleInput.Invalid();

            return new ConsoleInput
            {
                command = tokens[0],
                rawArgs = tokens.GetRange(1, tokens.Count - 1).ToArray(),
                selector = selector,
                valid = true
            };
        }

        #endregion

        #region Search

        public static List<string> SearchParameters(string input)
        {
            var result = new List<string>();
            foreach (var key in SearchKeys(input))
            {
                if (!TryGetLiveEntries(key, out var entries)) continue;

                var resultString = new StringBuilder($"{key} =");
                foreach (var entry in entries)
                {
                    if (entry is ConsoleParameterAttribute parameter)
                    {
                        resultString.Append($" {ConsoleTypeConverter.Format(parameter.Value)} [{InstanceName(parameter.Instance)}];");
                    }
                    else if (entry is ConsoleMethodAttribute method)
                    {
                        resultString.Append($" {method.ParameterInfoString} [{InstanceName(method.Instance)}];");
                    }
                }

                string desc = entries[0].Description;
                if (!string.IsNullOrEmpty(desc))
                {
                    resultString.Append($" - {desc}");
                }
                result.Add(resultString.ToString());
            }
            return result;
        }

        private static List<string> SearchKeys(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return new List<string>();

            // Only match on the command word, not on its arguments.
            string term = input.TrimStart().Split(' ')[0];

            return keyToCommands.Keys
                       .Where(k => k.Contains(term, StringComparison.OrdinalIgnoreCase))
                       .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                       .ToList();
        }

        #endregion

        #region Config

        private static void LoadInitialParameterValues(string cfgFilePath)
        {
            initialParameterValues = LoadYamlToDictionary(cfgFilePath);

            if (VerboseLogging)
            {
                foreach (var pair in initialParameterValues)
                {
                    Debug.Log($"[ConsoleParameterManager] cfg: {pair.Key} = {pair.Value}");
                }
            }

            loadedInitialParameterValues = initialParameterValues.Count > 0;
        }

        /// <summary>
        /// Reads a flat YAML mapping. Never returns null: a missing file is created empty, and an
        /// empty or invalid file yields an empty dictionary.
        /// </summary>
        public static Dictionary<string, object> LoadYamlToDictionary(string cfgFilePath)
        {
            var result = new Dictionary<string, object>();

            if (!File.Exists(cfgFilePath))
            {
                CreateInitialParameterConfigFile(cfgFilePath);
                return result;
            }

            string yamlText = File.ReadAllText(cfgFilePath);
            if (string.IsNullOrWhiteSpace(yamlText)) return result;

            try
            {
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build();

                var raw = deserializer.Deserialize<Dictionary<string, object>>(yamlText);
                if (raw == null) return result;

                foreach (var kv in raw)
                {
                    result[kv.Key] = kv.Value;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ConsoleParameterManager] Invalid config '{cfgFilePath}': {e.Message}");
            }

            return result;
        }

        [Obsolete("Not implemented yet: always returns null.")]
        public static Dictionary<string, object> SaveYamlFromDictionary(string cfgFilePath, Dictionary<string, (FieldInfo field, object instance)> keyToFieldMap)
        {
            return null;
        }

        public static void CreateInitialParameterConfigFile() => CreateInitialParameterConfigFile(ConfigFilepath);

        public static void CreateInitialParameterConfigFile(string cfgFilePath)
        {
            try
            {
                string directory = Path.GetDirectoryName(cfgFilePath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                // WriteAllText closes the handle; FileInfo.Create() leaked an open FileStream and locked the file.
                File.WriteAllText(cfgFilePath, string.Empty);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ConsoleParameterManager] Could not create config '{cfgFilePath}': {e.Message}");
            }
        }

        #endregion

        #region Legacy helpers

        [Obsolete("Use ConsoleTypeConverter.TryConvert with the target type instead.")]
        public static bool CastParameter(string parameter, out object result)
        {
            if (bool.TryParse(parameter, out bool parsedBool)) { result = parsedBool; return true; }
            if (ConsoleTypeConverter.TryConvert(parameter, typeof(int), out result)) return true;
            if (ConsoleTypeConverter.TryConvert(parameter, typeof(float), out result)) return true;
            result = parameter;
            return false;
        }

        [Obsolete("Use ConsoleTypeConverter.TryConvert with the target type instead.")]
        public static object[] CastParameters(string[] parameters)
        {
            if (parameters == null || parameters.Length == 0) return null;

            object[] result = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                CastParameter(parameters[i], out result[i]);
            }
            return result;
        }

        #endregion

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new();
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
