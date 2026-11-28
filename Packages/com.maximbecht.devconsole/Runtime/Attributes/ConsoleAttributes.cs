using System;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// Exposes a field or property as a console variable: <c>name</c> prints it, <c>name value</c> sets it.
    /// Works on instance members (registered per object) and static members (registered once at startup).
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class ConsoleParameterAttribute : Attribute
    {
        /// <summary>Command name; defaults to the member name. Lookups are case-insensitive.</summary>
        public string Name { get; }
        public string Description { get; set; }

        public ConsoleParameterAttribute() { }
        public ConsoleParameterAttribute(string name) => Name = name;
        public ConsoleParameterAttribute(string name, string description)
        {
            Name = name;
            Description = description;
        }
    }

    /// <summary>
    /// Exposes a method as a console command. Arguments are parsed into the parameter types;
    /// optional parameters may be omitted. Return values are printed (a <see cref="string"/> or
    /// <see cref="CommandResult"/> is shown as-is).
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = true)]
    public sealed class ConsoleMethodAttribute : Attribute
    {
        /// <summary>Command name; defaults to the method name. Lookups are case-insensitive.</summary>
        public string Name { get; }
        public string Description { get; set; }

        public ConsoleMethodAttribute() { }
        public ConsoleMethodAttribute(string name) => Name = name;
        public ConsoleMethodAttribute(string name, string description)
        {
            Name = name;
            Description = description;
        }
    }
}
