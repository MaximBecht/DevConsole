using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MaximBecht.DevConsole
{
    internal struct ParsedInput
    {
        public string command;
        public string selector;
        public string[] args;
        public bool valid;
    }

    /// <summary>
    /// Holds console commands and executes input lines against them. <see cref="DevConsole"/> owns the
    /// global instance; separate registries are useful for tests or tools.
    /// </summary>
    public sealed class CommandRegistry
    {
        private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // <selector>, "quoted string" or a plain word.
        private static readonly Regex TokenPattern = new Regex("<[^>]*>|\"[^\"]*\"|\\S+", RegexOptions.Compiled);

        // Per-type list of attributed instance members. Shared: member layout never changes at runtime.
        private static readonly Dictionary<Type, MemberInfo[]> InstanceMemberCache = new();

        private readonly Dictionary<string, List<ConsoleCommand>> commands = new(StringComparer.OrdinalIgnoreCase);
        // Objects whose attributed members were scanned, so Register() stays idempotent.
        private readonly HashSet<object> registeredInstances = new(ReferenceComparer.Instance);
        private readonly HashSet<Type> registeredStaticTypes = new();

        /// <summary>Number of distinct command names.</summary>
        public int Count
        {
            get
            {
                PruneDestroyed();
                return commands.Count;
            }
        }

        public IEnumerable<string> Names
        {
            get
            {
                PruneDestroyed();
                return commands.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        /// <summary>All live commands registered under <paramref name="name"/> (empty if none).</summary>
        public IReadOnlyList<ConsoleCommand> GetCommands(string name) =>
            TryGetLive(name, out var list) ? list.ToList() : (IReadOnlyList<ConsoleCommand>)Array.Empty<ConsoleCommand>();

        public IEnumerable<ConsoleCommand> AllCommands
        {
            get
            {
                PruneDestroyed();
                return commands.Values.SelectMany(l => l).ToList();
            }
        }

        #region Registration

        /// <summary>
        /// Adds a command. A command without owner replaces an existing owner-less command of the same
        /// name (re-registering a global command updates it); owned commands accumulate.
        /// </summary>
        public void Add(ConsoleCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));

            if (!commands.TryGetValue(command.Name, out var list))
            {
                list = new List<ConsoleCommand>();
                commands[command.Name] = list;
            }
            if (command.Owner == null) list.RemoveAll(c => c.Owner == null);
            list.Add(command);
        }

        /// <summary>Removes every command registered under <paramref name="name"/>.</summary>
        public bool Remove(string name) => name != null && commands.Remove(name);

        /// <summary>Removes the commands of <paramref name="name"/> that belong to <paramref name="owner"/> (null: global ones).</summary>
        public bool Remove(string name, object owner)
        {
            if (name == null || !commands.TryGetValue(name, out var list)) return false;
            int removed = list.RemoveAll(c => ReferenceEquals(c.Owner, owner));
            if (list.Count == 0) commands.Remove(name);
            return removed > 0;
        }

        /// <summary>
        /// Registers the attributed instance members of <paramref name="instance"/>, including private
        /// members of base classes. Registering the same object twice is a no-op.
        /// </summary>
        /// <returns>Number of commands added.</returns>
        public int Register(object instance)
        {
            if (instance == null || (instance is UnityEngine.Object unityObject && unityObject == null)) return 0;

            var members = GetInstanceMembers(instance.GetType());
            if (members.Length == 0 || !registeredInstances.Add(instance)) return 0;

            foreach (var member in members)
            {
                Add(CreateCommand(member, instance));
            }
            return members.Length;
        }

        /// <summary>Removes every command owned by <paramref name="instance"/> (attributed members and AddCommand entries).</summary>
        public void Unregister(object instance)
        {
            if (instance == null) return;
            registeredInstances.Remove(instance);

            foreach (var key in commands.Keys.ToList())
            {
                var list = commands[key];
                list.RemoveAll(c => ReferenceEquals(c.Owner, instance));
                if (list.Count == 0) commands.Remove(key);
            }
        }

        /// <summary>Registers the attributed static members of <paramref name="type"/> once.</summary>
        public int RegisterStatics(Type type)
        {
            if (type == null || type.ContainsGenericParameters || !registeredStaticTypes.Add(type)) return 0;

            int added = 0;
            foreach (var member in type.GetMembers(StaticMembers))
            {
                if (!HasConsoleAttribute(member)) continue;
                Add(CreateCommand(member, null));
                added++;
            }
            return added;
        }

        /// <summary>Registers the attributed static members of every type in <paramref name="assembly"/>.</summary>
        public int RegisterStatics(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray();
            }

            int added = 0;
            foreach (var type in types) added += RegisterStatics(type);
            return added;
        }

        public void Clear()
        {
            commands.Clear();
            registeredInstances.Clear();
            registeredStaticTypes.Clear();
        }

        private static bool HasConsoleAttribute(MemberInfo member) =>
            member is MethodInfo
                ? member.IsDefined(typeof(ConsoleMethodAttribute), false)
                : (member is FieldInfo || member is PropertyInfo) && member.IsDefined(typeof(ConsoleParameterAttribute), false);

        private static MemberInfo[] GetInstanceMembers(Type type)
        {
            if (InstanceMemberCache.TryGetValue(type, out var cached)) return cached;

            var members = new List<MemberInfo>();
            // DeclaredOnly per level: GetFields() on a derived type misses private members of its bases.
            for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
            {
                members.AddRange(t.GetMembers(InstanceMembers).Where(HasConsoleAttribute));
            }

            cached = members.ToArray();
            InstanceMemberCache[type] = cached;
            return cached;
        }

        private static ConsoleCommand CreateCommand(MemberInfo member, object target)
        {
            switch (member)
            {
                case FieldInfo field:
                {
                    var attr = field.GetCustomAttribute<ConsoleParameterAttribute>();
                    return ParameterCommand.FromField(field, target, attr.Name, attr.Description);
                }
                case PropertyInfo property:
                {
                    var attr = property.GetCustomAttribute<ConsoleParameterAttribute>();
                    return ParameterCommand.FromProperty(property, target, attr.Name, attr.Description);
                }
                case MethodInfo method:
                {
                    var attr = method.GetCustomAttribute<ConsoleMethodAttribute>();
                    return new MethodCommand(attr.Name ?? method.Name, attr.Description, target, method, target);
                }
                default:
                    throw new ArgumentException($"Unsupported member {member}", nameof(member));
            }
        }

        private bool TryGetLive(string name, out List<ConsoleCommand> list)
        {
            if (name == null || !commands.TryGetValue(name, out list))
            {
                list = null;
                return false;
            }

            if (list.RemoveAll(c => !c.IsAlive) > 0)
            {
                registeredInstances.RemoveWhere(i => i is UnityEngine.Object o && o == null);
                if (list.Count == 0)
                {
                    commands.Remove(name);
                    return false;
                }
            }
            return true;
        }

        private void PruneDestroyed()
        {
            foreach (var key in commands.Keys.ToList()) TryGetLive(key, out _);
        }

        #endregion

        #region Execution

        public CommandResult Execute(string input)
        {
            var parsed = Parse(input);
            if (!parsed.valid) return CommandResult.Error("Invalid command.");

            if (!TryGetLive(parsed.command, out var candidates))
                return CommandResult.Error($"Unknown command '{parsed.command}'. Type 'help' for a list.");

            var targets = candidates.ToList(); // executing may (un)register commands
            if (parsed.selector != null)
            {
                targets = targets.Where(c => string.Equals(c.OwnerName, parsed.selector, StringComparison.OrdinalIgnoreCase)).ToList();
                if (targets.Count == 0)
                    return CommandResult.Error($"No object named '{parsed.selector}' has '{parsed.command}'.");
            }

            bool showOwner = parsed.selector != null || targets.Count > 1;
            bool success = true;
            var message = new StringBuilder();
            foreach (var command in targets)
            {
                var result = command.Execute(parsed.args);
                success &= result.Success;

                if (string.IsNullOrEmpty(result.Message)) continue;
                if (message.Length > 0) message.Append('\n');
                message.Append(result.Message);
                if (showOwner && command.Owner != null) message.Append(" [").Append(command.OwnerName).Append(']');
            }
            return new CommandResult(success, message.ToString());
        }

        /// <summary>
        /// Executes script lines. Blank lines and lines starting with <c>//</c> or <c>#</c> are skipped.
        /// The result summarizes the run and lists every failing line.
        /// </summary>
        public CommandResult ExecuteLines(IEnumerable<string> lines, string sourceName = "script")
        {
            int executed = 0;
            int lineNumber = 0;
            var errors = new List<string>();

            foreach (var rawLine in lines)
            {
                lineNumber++;
                string line = rawLine?.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                executed++;
                var result = Execute(line);
                if (!result.Success) errors.Add($"  line {lineNumber}: {line} -> {result.Message}");
            }

            string summary = $"{sourceName}: {executed} command(s), {errors.Count} error(s)";
            return errors.Count == 0
                ? CommandResult.Ok(summary)
                : CommandResult.Error(summary + "\n" + string.Join("\n", errors));
        }

        internal static ParsedInput Parse(string input)
        {
            var parsed = new ParsedInput { args = Array.Empty<string>() };
            if (string.IsNullOrWhiteSpace(input)) return parsed;

            var tokens = new List<string>();
            foreach (Match match in TokenPattern.Matches(input))
            {
                string token = match.Value;
                if (token.Length >= 2 && token[0] == '<' && token[token.Length - 1] == '>')
                    parsed.selector = token.Substring(1, token.Length - 2).Trim();
                else if (token.Length >= 2 && token[0] == '"' && token[token.Length - 1] == '"')
                    tokens.Add(token.Substring(1, token.Length - 2));
                else
                    tokens.Add(token);
            }

            if (tokens.Count == 0) return parsed;

            parsed.command = tokens[0];
            parsed.args = tokens.Skip(1).ToArray();
            parsed.valid = true;
            return parsed;
        }

        #endregion

        #region Search & completion

        /// <summary>One line per matching command name: usage, current values per owner and description.</summary>
        public List<string> Search(string input) => Suggest(input).Select(s => s.Text).ToList();

        /// <summary>
        /// The commands whose name contains the command word of <paramref name="input"/>, each with its
        /// <see cref="Describe"/> line. Empty when nothing is typed.
        /// </summary>
        public List<CommandSuggestion> Suggest(string input)
        {
            var result = new List<CommandSuggestion>();
            string term = CommandWord(input);
            if (term == null) return result;

            foreach (var name in Names.Where(n => n.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                string line = Describe(name);
                if (line != null) result.Add(new CommandSuggestion(name, line));
            }
            return result;
        }

        /// <summary>
        /// <paramref name="input"/> with its command word replaced by <paramref name="name"/>. Arguments
        /// already typed are kept; without any, a space follows so the next one can be typed right away.
        /// </summary>
        public static string ReplaceCommandWord(string input, string name)
        {
            string trimmed = (input ?? string.Empty).TrimStart();
            int space = trimmed.IndexOfAny(new[] { ' ', '\t' });
            string arguments = space < 0 ? string.Empty : trimmed.Substring(space);
            return arguments.Trim().Length == 0 ? name + " " : name + arguments;
        }

        /// <summary>"name usage = value [owner]; ... - description", or null for an unknown name.</summary>
        public string Describe(string name)
        {
            if (!TryGetLive(name, out var list)) return null;

            var first = list[0];
            var s = new StringBuilder(first.Name);
            if (first.Usage.Length > 0) s.Append(' ').Append(first.Usage);

            var values = list.OfType<ParameterCommand>().ToList();
            if (values.Count > 0)
            {
                s.Append(" =");
                foreach (var value in values)
                {
                    s.Append(' ').Append(SafeFormat(value));
                    if (value.Owner != null) s.Append(" [").Append(value.OwnerName).Append(']');
                    s.Append(';');
                }
            }
            else if (list.Any(c => c.Owner != null))
            {
                s.Append(" [").Append(string.Join(", ", list.Where(c => c.Owner != null).Select(c => c.OwnerName))).Append(']');
            }

            string description = list.Select(c => c.Description).FirstOrDefault(d => d != null);
            if (description != null) s.Append(" - ").Append(description);
            return s.ToString();
        }

        /// <summary>
        /// Tab completion for the command word. Returns the completed input (unique match gets a trailing
        /// space, several matches complete to their common prefix) or null when nothing can be added.
        /// </summary>
        public string Complete(string input)
        {
            if (input == null) return null;
            string prefix = input.TrimStart();
            if (prefix.Length == 0 || prefix.Any(char.IsWhiteSpace)) return null;

            var matches = Names.Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) return null;
            if (matches.Count == 1) return matches[0] + " ";

            string common = matches[0];
            foreach (var match in matches.Skip(1))
            {
                int i = 0;
                while (i < common.Length && i < match.Length && char.ToLowerInvariant(common[i]) == char.ToLowerInvariant(match[i])) i++;
                common = common.Substring(0, i);
            }
            return common.Length > prefix.Length ? common : null;
        }

        private static string CommandWord(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string trimmed = input.TrimStart();
            int space = trimmed.IndexOfAny(new[] { ' ', '\t' });
            return space < 0 ? trimmed : trimmed.Substring(0, space);
        }

        private static string SafeFormat(ParameterCommand parameter)
        {
            try
            {
                return ConsoleTypeConverter.Format(parameter.GetValue());
            }
            catch (Exception e)
            {
                return $"<{e.GetType().Name}>";
            }
        }

        #endregion

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new();
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }

    /// <summary>A command offered for the typed input: its name and the line shown for it.</summary>
    public readonly struct CommandSuggestion
    {
        /// <summary>The command name, which accepting the suggestion inserts.</summary>
        public string Name { get; }

        /// <summary>What the list shows: <see cref="CommandRegistry.Describe"/> of the command.</summary>
        public string Text { get; }

        public CommandSuggestion(string name, string text)
        {
            Name = name;
            Text = text;
        }

        public override string ToString() => Text;
    }
}
