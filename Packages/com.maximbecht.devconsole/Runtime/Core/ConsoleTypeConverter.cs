using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// Converts raw console tokens into typed values. Always culture-invariant, so "5.5" means
    /// five and a half regardless of the player's OS locale.
    /// </summary>
    public static class ConsoleTypeConverter
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly char[] ComponentSeparators = { ',', ';' };

        public static bool TryConvert(string raw, Type targetType, out object result)
        {
            result = null;
            if (targetType == null) return false;

            Type underlying = Nullable.GetUnderlyingType(targetType);
            if (underlying != null) targetType = underlying;

            if (targetType == typeof(string) || targetType == typeof(object))
            {
                result = raw;
                return true;
            }

            if (raw == null) return false;
            raw = raw.Trim();
            if (raw.Length == 0) return false;

            if (targetType == typeof(bool)) return TryParseBool(raw, out result);
            if (targetType.IsEnum) return TryParseEnum(raw, targetType, out result);

            if (targetType == typeof(int)) return Box(int.TryParse(raw, NumberStyles.Integer, Invariant, out int i), i, out result);
            if (targetType == typeof(long)) return Box(long.TryParse(raw, NumberStyles.Integer, Invariant, out long l), l, out result);
            if (targetType == typeof(short)) return Box(short.TryParse(raw, NumberStyles.Integer, Invariant, out short s), s, out result);
            if (targetType == typeof(byte)) return Box(byte.TryParse(raw, NumberStyles.Integer, Invariant, out byte b), b, out result);
            if (targetType == typeof(uint)) return Box(uint.TryParse(raw, NumberStyles.Integer, Invariant, out uint ui), ui, out result);
            if (targetType == typeof(ulong)) return Box(ulong.TryParse(raw, NumberStyles.Integer, Invariant, out ulong ul), ul, out result);
            if (targetType == typeof(float)) return Box(float.TryParse(raw, NumberStyles.Float, Invariant, out float f), f, out result);
            if (targetType == typeof(double)) return Box(double.TryParse(raw, NumberStyles.Float, Invariant, out double d), d, out result);
            if (targetType == typeof(decimal)) return Box(decimal.TryParse(raw, NumberStyles.Float, Invariant, out decimal m), m, out result);

            if (targetType == typeof(Vector2)) return TryParseFloats(raw, 2, 2, out var v2) ? Box(true, new Vector2(v2[0], v2[1]), out result) : false;
            if (targetType == typeof(Vector3)) return TryParseFloats(raw, 3, 3, out var v3) ? Box(true, new Vector3(v3[0], v3[1], v3[2]), out result) : false;
            if (targetType == typeof(Vector4)) return TryParseFloats(raw, 4, 4, out var v4) ? Box(true, new Vector4(v4[0], v4[1], v4[2], v4[3]), out result) : false;
            if (targetType == typeof(Color)) return TryParseColor(raw, out result);

            if (typeof(IConvertible).IsAssignableFrom(targetType))
            {
                try
                {
                    result = Convert.ChangeType(raw, targetType, Invariant);
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>Formats a value for console output (culture-invariant).</summary>
        public static string Format(object value)
        {
            switch (value)
            {
                case null: return "null";
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case float f: return f.ToString("R", Invariant);
                case double d: return d.ToString("R", Invariant);
                case Vector2 v: return $"{Format(v.x)},{Format(v.y)}";
                case Vector3 v: return $"{Format(v.x)},{Format(v.y)},{Format(v.z)}";
                case Vector4 v: return $"{Format(v.x)},{Format(v.y)},{Format(v.z)},{Format(v.w)}";
                case Color c: return "#" + ColorUtility.ToHtmlStringRGBA(c);
                case IFormattable formattable: return formattable.ToString(null, Invariant);
                default: return value.ToString();
            }
        }

        /// <summary>Formats a value so it parses back as a single console argument (strings get quoted when needed).</summary>
        public static string FormatForScript(object value)
        {
            string text = Format(value);
            if (value is string && (text.Length == 0 || text.Any(char.IsWhiteSpace) || text[0] == '"' || text[0] == '<'))
                return "\"" + text + "\"";
            return text;
        }

        private static bool Box<T>(bool ok, T value, out object result)
        {
            result = ok ? (object)value : null;
            return ok;
        }

        private static bool TryParseBool(string raw, out object result)
        {
            switch (raw.ToLowerInvariant())
            {
                case "true": case "1": case "on": case "yes":
                    result = true;
                    return true;
                case "false": case "0": case "off": case "no":
                    result = false;
                    return true;
                default:
                    result = null;
                    return false;
            }
        }

        private static bool TryParseEnum(string raw, Type enumType, out object result)
        {
            result = null;
            try
            {
                object parsed = Enum.Parse(enumType, raw, ignoreCase: true);
                bool isFlags = enumType.IsDefined(typeof(FlagsAttribute), false);
                if (!isFlags && !Enum.IsDefined(enumType, parsed)) return false;
                result = parsed;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static bool TryParseFloats(string raw, int min, int max, out float[] values)
        {
            values = null;
            string trimmed = raw.Trim('(', ')', '[', ']');
            string[] parts = trimmed.Split(ComponentSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < min || parts.Length > max) return false;

            values = new float[max];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, Invariant, out values[i])) return false;
            }
            return true;
        }

        private static bool TryParseColor(string raw, out object result)
        {
            result = null;
            if (ColorUtility.TryParseHtmlString(raw, out Color html))
            {
                result = html;
                return true;
            }

            if (!TryParseFloats(raw, 3, 4, out float[] c)) return false;
            int componentCount = raw.Trim('(', ')', '[', ']').Split(ComponentSeparators, StringSplitOptions.RemoveEmptyEntries).Length;
            float a = componentCount == 4 ? c[3] : 1f;
            result = new Color(c[0], c[1], c[2], a);
            return true;
        }
    }
}
