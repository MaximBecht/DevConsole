using System;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MaximBecht.DevConsole
{
    /// <summary>Outcome of a console command.</summary>
    public readonly struct CommandResult
    {
        public bool Success { get; }
        public string Message { get; }

        public CommandResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }

        public static CommandResult Ok(string message) => new CommandResult(true, message);
        public static CommandResult Error(string message) => new CommandResult(false, message);

        public override string ToString() => Message;
    }

    /// <summary>A named, executable console entry: a variable (<see cref="ParameterCommand"/>) or a method (<see cref="MethodCommand"/>).</summary>
    public abstract class ConsoleCommand
    {
        protected ConsoleCommand(string name, string description, object owner)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Command name must not be empty.", nameof(name));
            if (name.Any(char.IsWhiteSpace))
                throw new ArgumentException($"Command name '{name}' must not contain whitespace.", nameof(name));

            Name = name.ToLowerInvariant();
            Description = string.IsNullOrWhiteSpace(description) ? null : description;
            Owner = owner;
        }

        /// <summary>Lower-case command name.</summary>
        public string Name { get; }
        public string Description { get; }

        /// <summary>
        /// The object this command belongs to (a component passed to Register, or the owner given to
        /// AddCommand); null for static and global commands. Commands of destroyed owners are dropped.
        /// </summary>
        public object Owner { get; }

        public string OwnerName => Owner switch
        {
            null => null,
            UnityEngine.Object unityObject => unityObject != null ? unityObject.name : "(destroyed)",
            _ => Owner.ToString(),
        };

        internal bool IsAlive => !(Owner is UnityEngine.Object unityObject) || unityObject != null;

        /// <summary>Argument hint, e.g. "[Single]" for a variable or "Int32 amount = 5" for a method.</summary>
        public abstract string Usage { get; }

        public abstract CommandResult Execute(string[] args);

        protected static Exception Unwrap(Exception e) =>
            e is TargetInvocationException { InnerException: { } inner } ? inner : e;
    }

    /// <summary>A gettable/settable value: a field, a property or a getter/setter pair.</summary>
    public sealed class ParameterCommand : ConsoleCommand
    {
        private readonly Func<object> getter;
        private readonly Action<object> setter;

        public ParameterCommand(string name, string description, object owner, Type valueType, Func<object> getter, Action<object> setter)
            : base(name, description, owner)
        {
            ValueType = valueType ?? throw new ArgumentNullException(nameof(valueType));
            this.getter = getter ?? throw new ArgumentNullException(nameof(getter));
            this.setter = setter;
        }

        public Type ValueType { get; }
        public bool CanWrite => setter != null;
        public object GetValue() => getter();

        public override string Usage => CanWrite ? $"[{ValueType.Name}]" : $"[{ValueType.Name}, read-only]";

        public override CommandResult Execute(string[] args)
        {
            try
            {
                if (args == null || args.Length == 0)
                {
                    string value = ConsoleTypeConverter.Format(GetValue());
                    return CommandResult.Ok(Description == null ? $"{Name} = {value}" : $"{Name} = {value} - {Description}");
                }

                if (!CanWrite) return CommandResult.Error($"'{Name}' is read-only.");

                // Strings take the whole remainder ("name John Doe"); multi-component values may be
                // typed with spaces ("pos 1 2 3") and are joined with commas.
                string raw = ValueType == typeof(string) ? string.Join(" ", args)
                           : args.Length == 1 ? args[0]
                           : string.Join(",", args);

                if (!ConsoleTypeConverter.TryConvert(raw, ValueType, out object converted))
                    return CommandResult.Error($"Cannot convert '{raw}' to {ValueType.Name}.");

                setter(converted);
                return CommandResult.Ok($"{Name} set to {ConsoleTypeConverter.Format(GetValue())}");
            }
            catch (Exception e)
            {
                var inner = Unwrap(e);
                return CommandResult.Error($"Error on '{Name}': {inner.GetType().Name}: {inner.Message}");
            }
        }

        internal static ParameterCommand FromField(FieldInfo field, object target, string name, string description)
        {
            bool readOnly = field.IsInitOnly || field.IsLiteral;
            return new ParameterCommand(name ?? field.Name, description, target, field.FieldType,
                () => field.GetValue(target),
                readOnly ? null : value => field.SetValue(target, value));
        }

        internal static ParameterCommand FromProperty(PropertyInfo property, object target, string name, string description)
        {
            bool writable = property.GetSetMethod(nonPublic: true) != null;
            return new ParameterCommand(name ?? property.Name, description, target, property.PropertyType,
                () => property.GetValue(target),
                writable ? value => property.SetValue(target, value) : null);
        }
    }

    /// <summary>An invokable method (from an attribute or a delegate).</summary>
    public sealed class MethodCommand : ConsoleCommand
    {
        private readonly MethodInfo method;
        private readonly object invocationTarget;
        private readonly ParameterInfo[] parameters;

        public MethodCommand(string name, string description, object owner, MethodInfo method, object invocationTarget)
            : base(name, description, owner)
        {
            this.method = method ?? throw new ArgumentNullException(nameof(method));
            this.invocationTarget = invocationTarget;
            parameters = method.GetParameters();
        }

        public static MethodCommand FromDelegate(string name, Delegate action, string description = null, object owner = null)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return new MethodCommand(name, description, owner, action.Method, action.Target);
        }

        public int ParameterCount => parameters.Length;

        public override string Usage
        {
            get
            {
                var s = new StringBuilder();
                for (int i = 0; i < parameters.Length; i++)
                {
                    var p = parameters[i];
                    if (i > 0) s.Append(", ");
                    s.Append(TypeName(p)).Append(' ').Append(p.Name);
                    if (p.HasDefaultValue) s.Append(" = ").Append(ConsoleTypeConverter.Format(p.DefaultValue));
                }
                return s.ToString();
            }
        }

        // "Boolean", not "Nullable`1", for an optional bool? parameter.
        private static string TypeName(ParameterInfo p) => (Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType).Name;

        private string UsageHint => parameters.Length == 0 ? Name : $"{Name} {Usage}";

        public override CommandResult Execute(string[] args)
        {
            args ??= Array.Empty<string>();

            // Extra words fold into a trailing string parameter: "say hello world".
            if (args.Length > parameters.Length)
            {
                if (parameters.Length > 0 && parameters[parameters.Length - 1].ParameterType == typeof(string))
                {
                    int last = parameters.Length - 1;
                    args = args.Take(last).Append(string.Join(" ", args.Skip(last))).ToArray();
                }
                else
                {
                    return CommandResult.Error($"'{Name}' takes {parameters.Length} argument(s), got {args.Length}. Usage: {UsageHint}");
                }
            }

            var values = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                if (i < args.Length)
                {
                    if (!ConsoleTypeConverter.TryConvert(args[i], parameter.ParameterType, out values[i]))
                        return CommandResult.Error($"Cannot convert '{args[i]}' to {TypeName(parameter)} for parameter '{parameter.Name}'.");
                }
                else if (parameter.HasDefaultValue)
                {
                    values[i] = parameter.DefaultValue;
                }
                else
                {
                    return CommandResult.Error($"Missing argument '{parameter.Name}' ({TypeName(parameter)}). Usage: {UsageHint}");
                }
            }

            object returnValue;
            try
            {
                returnValue = method.Invoke(invocationTarget, values);
            }
            catch (Exception e)
            {
                var inner = Unwrap(e);
                return CommandResult.Error($"{Name} failed: {inner.GetType().Name}: {inner.Message}");
            }

            switch (returnValue)
            {
                case CommandResult result: return result;
                case string text: return CommandResult.Ok(text);
            }
            return method.ReturnType == typeof(void)
                ? CommandResult.Ok($"{Name} executed")
                : CommandResult.Ok($"{Name} returned {ConsoleTypeConverter.Format(returnValue)}");
        }
    }
}
