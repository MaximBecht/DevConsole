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
        public Type ParameterType
        {
            get
            {
                if (_parameterType == null)
                {
                    _parameterType = DefaultValue?.GetType();

                    if (_parameterType == null)
                    {
                        if (FieldInfo != null)
                        {
                            _parameterType = FieldInfo.FieldType;
                        }
                        else
                        {
                            _parameterType = PropertyInfo.PropertyType;
                        }
                    }
                }

                return _parameterType;
            }
        }
        private Type _parameterType = null;


        public object Value
        {
            get
            {
                if (FieldInfo != null)
                {
                    return FieldInfo.GetValue(Instance);
                }

                return PropertyInfo.GetValue(Instance);
            }
            set
            {
                Debug.Assert(value is object[]);
                object[] args = value as object[];
                if (args == null || args.Length < 1) { return; }

                object convertedValue = null;
                if (ParameterType.IsArray == false)
                {
                    convertedValue = Convert.ChangeType(args[0], ParameterType);
                }

                if (FieldInfo != null)
                {
                    FieldInfo.SetValue(Instance, convertedValue);
                }
                else
                {
                    PropertyInfo.SetValue(Instance, convertedValue);
                }
            }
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
                if (Parameters.Length <= 0) return null;

                StringBuilder s  = new();
                foreach (var para in Parameters)
                {
                    s.Append(para.ParameterType.Name);
                    s.Append(" ");
                    s.Append(para.Name);

                    string defaultValue = para.DefaultValue.ToString();
                    if (!string.IsNullOrEmpty(defaultValue)) 
                    {
                        s.Append(": ");
                        s.Append(defaultValue);
                    }
                }
                s.Append(";");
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