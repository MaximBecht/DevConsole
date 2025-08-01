using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

using Debug = UnityEngine.Debug;
using System.Linq;
using System.Text.RegularExpressions;

namespace DevConsole
{
    struct ConsoleInput
    {
        public string command;
        public string selector;
        public string value; // => todo: migrate value to args => allow multiple args for methods and parsing complex data types, like colors etc.
        public string[] rawArgs;
        public bool valid;

        // Static factory for an invalid ConsoleInput
        public static ConsoleInput Invalid()
        {
            return new ConsoleInput
            {
                command = null,
                selector = null,
                value = null,
                rawArgs = null,
                valid = false
            };
        }

        public bool IsGetter()
        {
            return command != null && rawArgs == null && selector == null;
        }
        public bool IsSetter()
        {
            return command != null && rawArgs != null && selector == null;
        }
        public bool IsSetterWithSelector()
        {
            return command != null && rawArgs != null && selector != null;
        }

        public object[] CastParameters()
        {
            if (rawArgs.Length == 0)
            {
                return null;
            }

            object[] result = new object[rawArgs.Length];
            for (int i = 0; i < rawArgs.Length; i++)
            {
                CastParameter(rawArgs[i], out result[i]);
            }
            return result;
        }
        private bool CastParameter(string parameter, out object result)
        {
            //Bool
            bool parsedBool;
            bool parsed = bool.TryParse(parameter, out parsedBool);
            if (parsed)
            {
                result = parsedBool;
                return true;
            }

            //Int
            int parsedInt;
            parsed = int.TryParse(parameter, out parsedInt);
            if (parsed)
            {
                result = parsedInt;
                return true;
            }

            //Float
            float parsedFloat;
            parsed = float.TryParse(parameter, out parsedFloat);
            if (parsed)
            {
                result = parsedFloat;
                return true;
            }

            //String
            result = parameter;
            return false;
        }
    }


    public static class ConsoleParameterManager
    {
        private static Dictionary<string, object> initialParameterValues = new();
        private static readonly Dictionary<string, List<IConsoleCommands>> keyToCommands = new();

        private const string configFilepath = "./cfgs/cfg.yaml";
        private static string ConfigFilepath
        {
            get
            {
                return Path.Combine(Application.persistentDataPath, configFilepath);
            }
        }
        private static bool loadedInitialParameterValues = false;

        private static Stopwatch loadingParametersStopwatch = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            LoadInitialParameterValues(ConfigFilepath);
            RegisterAllConsoleParameterAttributes();
            
            if (loadedInitialParameterValues)
            {
                Debug.Log("Initial parameter values were successfully loaded.");
            }
        }

        private static void RegisterAllConsoleParameterAttributes()
        {
            loadingParametersStopwatch.Start();

            var allBehaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var monoInstance in allBehaviours)
            {
                var type = monoInstance.GetType();
                var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                foreach (var field in fields)
                {
                    var attr = field.GetCustomAttribute<ConsoleParameterAttribute>();
                    if (attr != null)
                    {
                        attr.Instance = monoInstance;
                        attr.FieldInfo = field;
                        if (!keyToCommands.TryGetValue(attr.Key, out var list))
                        {
                            // init and set list for key if not yet initialized
                            list = new List<IConsoleCommands>();
                            keyToCommands[attr.Key] = list;
                        }
                        keyToCommands[attr.Key].Add(attr);
                    }
                }
                foreach (var property in properties)
                {
                    var attr = property.GetCustomAttribute<ConsoleParameterAttribute>();
                    if (attr != null)
                    {   
                        attr.Instance = monoInstance;
                        attr.PropertyInfo = property;
                        if (!keyToCommands.TryGetValue(attr.Key, out var list))
                        {
                            // init and set list for key if not yet initialized
                            list = new List<IConsoleCommands>();
                            keyToCommands[attr.Key] = list;
                        }
                        keyToCommands[attr.Key].Add(attr);
                    }
                }
                foreach (var method in methods)
                {
                    var attr = method.GetCustomAttribute<ConsoleMethodAttribute>();
                    if (attr != null)
                    {
                        attr.Instance = monoInstance;
                        attr.MethodInfo = method;
                        if (!keyToCommands.TryGetValue(attr.Key, out var list))
                        {
                            // init and set list for key if not yet initialized
                            list = new List<IConsoleCommands>();
                            keyToCommands[attr.Key] = list;
                        }
                        keyToCommands[attr.Key].Add(attr);
                    }
                }

            }

            loadingParametersStopwatch.Stop();
            Debug.Log($"[ConsoleParameterManager] Registering {keyToCommands.Count} console parameters took {loadingParametersStopwatch.ElapsedMilliseconds} ms.");
            loadingParametersStopwatch.Reset();
        }
        public static string HandleCommand(string rawInput)
        {
            ConsoleInput input = ParseConsoleInput(rawInput);
            string returnMessage = $"Key '{input.command}' not found.";

            if (!input.valid)
                return "Invalid Command";

            if (!keyToCommands.TryGetValue(input.command, out var entries))
                return returnMessage;

            // Todo: make returnMessage better: Include how many instances where changed
            // Todo: add instance selector for set
            foreach (var entry in entries)
            {
                if (entry is ConsoleParameterAttribute)
                {
                    returnMessage = ExecuteParameterCommand(input, entry as ConsoleParameterAttribute, out bool finished);
                    if (finished)
                    {
                        break;
                    }
                }
                else if (entry is ConsoleMethodAttribute)
                {
                    returnMessage = ExecuteMethodCommand(input, entry as ConsoleMethodAttribute, out object returnValue, out bool finished);
                    if (finished)
                    {
                        break;
                    }
                }
            }

            return returnMessage;
        }

        private static string ExecuteParameterCommand(ConsoleInput input, ConsoleParameterAttribute attr, out bool finished)
        {
            string returnMessage = $"Key '{input.command}' not found.";
            if (input.IsGetter())
            {
                Debug.Log("input.IsGetter");
                // Get value
                var value = attr.Value;
                var desc = attr.Description;
                returnMessage = $"{input.command} = {value} - {desc}";
            }
            else
            {
                // Set value
                try
                {
                    if (input.IsSetter())
                    {
                        Debug.Log("input.IsSetter");
                        //object convertedValue = Convert.ChangeType(input.value, attr.FieldInfo.FieldType);
                        //attr.FieldInfo.SetValue(attr.Instance, convertedValue);
                        attr.Value = input.CastParameters();
                        returnMessage = $"{input.command} set to {attr.Value}";
                    }
                    else if (input.IsSetterWithSelector())
                    {
                        Debug.Log("input.IsSetterWithSelector");
                        if (attr.Instance is UnityEngine.Object unityObj)
                        {
                            string name = unityObj.name;
                            Debug.Log($"UnityObj Name: {name}");
                            if (name == input.selector)
                            {
                                attr.Value = input.CastParameters();
                                finished = true;
                                returnMessage = $"{input.command} set to {attr.Value} for {input.selector}";
                                return returnMessage;
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    returnMessage = "";
                    Debug.LogError($"Error setting value for '{input.command}': {e.Message}");
                }
            }

            finished = false;
            return returnMessage;
        }
        private static string ExecuteMethodCommand(ConsoleInput input, ConsoleMethodAttribute attr, out object returnValue, out bool finished)
        {
            string returnMessage = null;
            returnValue = null;

            try
            {
                // if needed, fallback to default parameter values.
                var parameters = attr.Parameters;
                object[] inputArgs = input.CastParameters();
                if (input.rawArgs == null || input.rawArgs.Length < parameters.Length)
                {
                    object[] newArgs = new object[parameters.Length];

                    for (int i = 0; i < newArgs.Length; i++)
                    {
                        // override user inputed args until length limit, if != null
                        if (inputArgs != null && i <= inputArgs.Length)
                        {
                            newArgs[i] = inputArgs[i];
                        }
                        else // fallback to default values, if possible
                        {
                            if (parameters[i].HasDefaultValue) newArgs[i] = parameters[i].DefaultValue;
                        }
                    }
                    inputArgs = newArgs;
                }


                if (input.IsSetter() || input.IsGetter()) 
                {
                    returnValue = attr.MethodInfo?.Invoke(attr.Instance, inputArgs);
                    returnMessage = $"{input.command} executed with {inputArgs}";
                }
                else if (input.IsSetterWithSelector())
                {
                    if (attr.Instance is UnityEngine.Object unityObj)
                    {
                        string name = unityObj.name;
                        Debug.Log($"UnityObj Name: {name}");
                        if (name == input.selector)
                        {
                            returnValue = attr.MethodInfo?.Invoke(attr.Instance, inputArgs);
                            finished = true;
                            returnMessage = $"{input.command} executed with {inputArgs} for {input.selector}";
                            return returnMessage;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                returnMessage = $"{e.GetType().Name}: {e.Message}";
            }

            finished = false;
            return returnMessage;
        }


        private static ConsoleInput ParseConsoleInput(string rawInput)
        {
            // Regex: match the <...> section OR regular words
            string pattern = @"<[^>]*>|[^\s]+";

            MatchCollection matches = Regex.Matches(rawInput, pattern);

            List<string> tokens = new List<string>();
            string selector = null;

            foreach (Match match in matches)
            {
                string val = match.Value;

                if (val.StartsWith("<") && val.EndsWith(">"))
                {
                    selector = val.Replace("<", "").Replace(">", "");
                }
                else
                {
                    tokens.Add(val);
                }
            }

            if (tokens.Count == 0) return ConsoleInput.Invalid();

            Debug.LogError($"selector: {selector}");
            foreach (var token in tokens)
            {
                Debug.LogError($"token: {token}");
            }


            string key = tokens[0];

            return new ConsoleInput
            {
                command = key,
                rawArgs = tokens.GetRange(1, tokens.Count - 1).ToArray(),
                selector = selector,
                valid = true
            };
        }


        public static List<string> SearchParameters(string input)
        {
            var result = new List<string>();
            var keys = SearchKeys(input);

            foreach (var key in keys)
            {
                if (!keyToCommands.TryGetValue(key, out var entries))
                {
                    Debug.LogWarning($"[ConsoleParameterManager] Key '{key}' not found.");
                    continue;
                }
                Debug.Assert(entries.Count > 0);

                string resultString = $"{key} =";
                foreach (var entry in entries)
                {
                    if (entry is ConsoleParameterAttribute parameter)
                    {
                        var value = parameter.Value;
                        var obj = parameter.Instance;
                        resultString += $" {value} [{obj}];";
                    }
                    else if (entry is ConsoleMethodAttribute method)
                    {
                        string parameterInfo = method.ParameterInfoString;
                        var obj = method.Instance;
                        resultString += $" {parameterInfo} [{obj}];";
                    }
                }
                string desc = entries[0].Description;
                if (!string.IsNullOrEmpty(desc))
                {
                    resultString += $" - {desc}";
                }

                if (!string.IsNullOrEmpty(resultString))
                {
                    result.Add(resultString);
                }
            }
            return result;
        }
        private static List<string> SearchKeys(string input)
        {
            if (string.IsNullOrEmpty(input))
                return new List<string>();

            return keyToCommands.Keys
                       .Where(k => k.Contains(input, StringComparison.OrdinalIgnoreCase))
                       .OrderBy(k => k)
                       .ToList();
        }

        private static void LoadInitialParameterValues(string cfgFilePath)
        {
            initialParameterValues = LoadYamlToDictionary(cfgFilePath);

            foreach (var pair in initialParameterValues)
            {
                Debug.Log(pair);
            }

            if (initialParameterValues.Count > 0)
            {
                loadedInitialParameterValues = true;
            }
        }
        private static void SaveInitialParameterValues(string cfgFilePath)
        {
            foreach (var pair in initialParameterValues)
            {
                Debug.Log(pair);
            }

            if (initialParameterValues.Count > 0)
            {
                loadedInitialParameterValues = true;
            }
        }

        public static Dictionary<string, object> LoadYamlToDictionary(string cfgFilePath)
        {
            string yamlText = "";
            try
            {
                yamlText = File.ReadAllText(cfgFilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ConsoleParameterManager] {e}");
                CreateInitialParameterConfigFile();
                Debug.LogWarning($"[ConsoleParameterManager] Created new initial parameter config");
            }
            if (string.IsNullOrEmpty(yamlText)) return null;


            var deserializer = new DeserializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .Build();

            var raw = deserializer.Deserialize<Dictionary<string, object>>(yamlText);

            var result = new Dictionary<string, object>();
            foreach (var kv in raw)
            {
                result[kv.Key] = kv.Value;
            }

            return result;
        }

        public static Dictionary<string, object> SaveYamlFromDictionary(string cfgFilePath, Dictionary<string, (FieldInfo field, object instance)> keyToFieldMap)
        {
            string yamlText = "";
            try
            {
                // 
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ConsoleParameterManager] {e}");
                CreateInitialParameterConfigFile();
                Debug.LogWarning($"[ConsoleParameterManager] Created new initial parameter config");
            }
            if (string.IsNullOrEmpty(yamlText)) return null;


            var deserializer = new DeserializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .Build();

            var raw = deserializer.Deserialize<Dictionary<string, object>>(yamlText);

            var result = new Dictionary<string, object>();
            foreach (var kv in raw)
            {
                result[kv.Key] = kv.Value;
            }

            // Check if cfgFilePath exists

            return result;
        }

        public static void CreateInitialParameterConfigFile()
        {
            try
            {
                System.IO.FileInfo file = new System.IO.FileInfo(ConfigFilepath);
                file.Directory.Create();
                file.Create();
            }
            catch (Exception e)
            {
                Debug.LogError($"[ConsoleParameterManager] {e}");
            }
        }


        public static bool CastParameter(string parameter, out object result)
        {
            //Bool
            bool parsedBool;
            bool parsed = bool.TryParse(parameter, out parsedBool);
            if (parsed)
            {
                result = parsedBool;
                return true;
            }

            //Int
            int parsedInt;
            parsed = int.TryParse(parameter, out parsedInt);
            if (parsed)
            {
                result = parsedInt;
                return true;
            }

            //Float
            float parsedFloat;
            parsed = float.TryParse(parameter, out parsedFloat);
            if (parsed)
            {
                result = parsedFloat;
                return true;
            }

            //String
            result = parameter;
            return false;
        }

        public static object[] CastParameters(string[] parameters)
        {
            if (parameters.Length == 0)
            {
                return null;
            }

            object[] result = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                CastParameter(parameters[i], out result[i]);
            }
            return result;
        }
    }
}
