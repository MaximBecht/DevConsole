using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace DevConsole
{
    public interface IConsoleCommands
    {
        public string Key { get; }
        public string NameOverride { get; }
        public string Description { get; }
        public object Instance { get; set; }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class ConsoleParameterAttribute : Attribute, IConsoleCommands
    {
        public string Key
        {
            get
            {
                if (string.IsNullOrEmpty(NameOverride))
                {
                    return ObjectInfo.Name.ToLower();
                }

                return NameOverride.ToLower();
            }
        }
        public string NameOverride { get; }
        public string Description { get; }
        public object DefaultValue { get; set; }
        public object Instance { get; set; }
        public FieldInfo FieldInfo { get; set; }
        public PropertyInfo PropertyInfo { get; set; }
        public MemberInfo ObjectInfo
        {
            get
            {
                if (FieldInfo != null)
                {
                    return FieldInfo;
                }

                return PropertyInfo;
            }
        }
        /// <summary>The declared type of the bound field or property.</summary>
        public Type ParameterType
        {
            get
            {
                if (FieldInfo != null) return FieldInfo.FieldType;
                if (PropertyInfo != null) return PropertyInfo.PropertyType;
                return _parameterType ?? DefaultValue?.GetType();
            }
        }
        private Type _parameterType = null;

        public bool CanWrite => FieldInfo != null ? !FieldInfo.IsInitOnly && !FieldInfo.IsLiteral
                                                  : PropertyInfo != null && PropertyInfo.CanWrite;

        /// <summary>Gets or sets the bound member's value on <see cref="Instance"/>.</summary>
        public object Value
        {
            get
            {
                if (FieldInfo != null) return FieldInfo.GetValue(Instance);
                return PropertyInfo.GetValue(Instance);
            }
            set
            {
                if (FieldInfo != null) FieldInfo.SetValue(Instance, value);
                else PropertyInfo.SetValue(Instance, value);
            }
        }

        /// <summary>Parses <paramref name="raw"/> into <see cref="ParameterType"/> and assigns it.</summary>
        public bool TrySetFromString(string raw, out string error)
        {
            if (!CanWrite)
            {
                error = $"'{Key}' is read-only.";
                return false;
            }
            if (!ConsoleTypeConverter.TryConvert(raw, ParameterType, out object converted))
            {
                error = $"Cannot convert '{raw}' to {ParameterType.Name}.";
                return false;
            }
            Value = converted;
            error = null;
            return true;
        }


        // Default/Quick
        public ConsoleParameterAttribute()
        {
            NameOverride = null;
            Description = null;
            DefaultValue = null;
            _parameterType = null;
        }
        public ConsoleParameterAttribute(string key)
        {
            NameOverride = key;
            Description = null;
            DefaultValue = null;
            _parameterType = null;
        }
        public ConsoleParameterAttribute(string key, string description)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = null;
            _parameterType = null;
        }

        // Simple Types
        public ConsoleParameterAttribute(string key, int value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
        public ConsoleParameterAttribute(string key, float value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
        public ConsoleParameterAttribute(string key, string value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
        public ConsoleParameterAttribute(string key, bool value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
        public ConsoleParameterAttribute(string key, double value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
        public ConsoleParameterAttribute(string key, long value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }

        // Advanced Types
        public ConsoleParameterAttribute(string key, Color value, string description = null, Type type = null)
        {
            NameOverride = key;
            Description = description;
            DefaultValue = value;
            _parameterType = type;
        }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class ConsoleMethodAttribute : Attribute, IConsoleCommands
    {
        public string Key
        {
            get
            {
                if (string.IsNullOrEmpty(NameOverride))
                {
                    return MethodInfo.Name.ToLower();
                }

                return NameOverride.ToLower();
            }
        }
        public string NameOverride { get; }

        public string Description { get; }

        public object Instance { get; set; }

        public MethodInfo MethodInfo { get; set; }

        public int ParameterCount
        {
            get
            {
                return MethodInfo.GetParameters().Length;
            }
        }
        public ParameterInfo[] Parameters
        {
            get
            {
                return MethodInfo.GetParameters();
            }
        }
        public string ParameterInfoString
        {
            get
            {
                var parameters = Parameters;
                if (parameters.Length <= 0) return null;

                StringBuilder s = new();
                for (int i = 0; i < parameters.Length; i++)
                {
                    var para = parameters[i];
                    if (i > 0) s.Append(", ");
                    s.Append(para.ParameterType.Name);
                    s.Append(' ');
                    s.Append(para.Name);

                    if (para.HasDefaultValue)
                    {
                        s.Append(" = ");
                        s.Append(ConsoleTypeConverter.Format(para.DefaultValue));
                    }
                }
                s.Append(';');
                return s.ToString();
            }
        }

        public ConsoleMethodAttribute()
        {
            NameOverride = null;
            Description = null;
        }

        public ConsoleMethodAttribute(string key)
        {
            NameOverride = key;
            Description = null;
        }

        public ConsoleMethodAttribute(string key, string description)
        {
            NameOverride = key;
            Description = description;
        }
    }
}