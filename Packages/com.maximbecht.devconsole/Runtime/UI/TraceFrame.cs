using System;
using System.Collections.Generic;
using System.IO;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// One line of a Unity stack trace, such as <c>PlayerStats:Update () (at Assets/PlayerStats.cs:42)</c>.
    /// Logs write <c>Class:Method</c>, exceptions <c>Class.Method</c>; builds often have no file part,
    /// or one like <c>&lt;filename unknown&gt;:0</c>, which counts as none.
    /// </summary>
    internal readonly struct TraceFrame
    {
        /// <summary>The method with its type, as the trace writes it, without the arguments.</summary>
        public readonly string Method;
        /// <summary>The source file as the trace writes it (often relative to the project), or null.</summary>
        public readonly string File;
        public readonly int Line;

        public TraceFrame(string method, string file, int line)
        {
            Method = method ?? string.Empty;
            File = string.IsNullOrEmpty(file) ? null : file;
            Line = File == null ? 0 : line;
        }

        public bool HasFile => File != null;

        /// <summary>The type without its namespace and the method: <c>PlayerStats.Update</c>.</summary>
        public string ShortMethod
        {
            get
            {
                string method = Method.Replace(':', '.');
                int methodDot = method.LastIndexOf('.');
                if (methodDot <= 0) return method;
                int typeDot = method.LastIndexOf('.', methodDot - 1);
                return typeDot < 0 ? method : method.Substring(typeDot + 1);
            }
        }

        /// <summary>For the hover tooltip: <c>PlayerStats.cs:42 PlayerStats.Update</c>, or just the method.</summary>
        public string ShortText => HasFile ? $"{Path.GetFileName(File)}:{Line} {ShortMethod}" : ShortMethod;

        public override string ToString() => HasFile ? $"{Method} ({File}:{Line})" : Method;

        /// <summary>Reads one trace line; false for blank lines.</summary>
        public static bool TryParse(string line, out TraceFrame frame)
        {
            frame = default;
            if (string.IsNullOrWhiteSpace(line)) return false;
            line = line.Trim();

            string file = null;
            int lineNumber = 0;
            string locationPart = null;
            int at = line.LastIndexOf("(at ", StringComparison.Ordinal);
            if (at >= 0 && line.EndsWith(")", StringComparison.Ordinal))
            {
                locationPart = line.Substring(at + 4, line.Length - at - 5);
            }
            else
            {
                // .NET style: "... in D:\Project\Assets\PlayerStats.cs:42"
                int inIndex = line.LastIndexOf(" in ", StringComparison.Ordinal);
                if (inIndex >= 0) locationPart = line.Substring(inIndex + 4);
            }
            if (locationPart != null)
            {
                int colon = locationPart.LastIndexOf(':');
                if (colon > 0 && int.TryParse(locationPart.Substring(colon + 1), out int parsed) && parsed > 0)
                {
                    string path = locationPart.Substring(0, colon).Trim();
                    // "<filename unknown>", "<4c1b...>" (no symbols in a build)
                    if (path.Length > 0 && path[0] != '<')
                    {
                        file = path;
                        lineNumber = parsed;
                    }
                }
            }

            int paren = line.IndexOf('(');
            string method = (paren > 0 ? line.Substring(0, paren) : line).Trim();
            frame = new TraceFrame(method, file, lineNumber);
            return true;
        }

        public static List<TraceFrame> ParseAll(string stackTrace)
        {
            var frames = new List<TraceFrame>();
            if (string.IsNullOrEmpty(stackTrace)) return frames;
            foreach (string line in stackTrace.Split('\n'))
            {
                if (TryParse(line, out var frame)) frames.Add(frame);
            }
            return frames;
        }

        /// <summary>
        /// The frame that logged the message: the first one that is not Debug.Log or the logger
        /// behind it. False when the trace is empty.
        /// </summary>
        public static bool TryGetCallingFrame(string stackTrace, out TraceFrame frame)
        {
            foreach (var candidate in ParseAll(stackTrace))
            {
                if (IsLoggingFrame(candidate)) continue;
                frame = candidate;
                return true;
            }
            frame = default;
            return false;
        }

        /// <summary>
        /// The first frame from the user's own code that has a file and line: not Debug.Log, not
        /// Unity, not .NET. Builds rarely have one.
        /// </summary>
        public static bool TryGetSourceFrame(string stackTrace, out TraceFrame frame)
        {
            foreach (var candidate in ParseAll(stackTrace))
            {
                if (!candidate.HasFile || IsLoggingFrame(candidate) || IsFrameworkFrame(candidate)) continue;
                frame = candidate;
                return true;
            }
            frame = default;
            return false;
        }

        private static readonly string[] LoggingTypes =
        {
            "UnityEngine.Debug", "UnityEngine.Logger", "UnityEngine.DebugLogHandler",
            "UnityEngine.Assertions.Assert", "UnityEngine.StackTraceUtility",
        };

        private static readonly string[] FrameworkNamespaces =
        {
            "UnityEngine.", "UnityEditor.", "UnityEditorInternal.", "Unity.", "System.", "Mono.", "Microsoft.",
        };

        internal static bool IsLoggingFrame(TraceFrame frame)
        {
            foreach (string type in LoggingTypes)
            {
                if (frame.Method.Length > type.Length && frame.Method.StartsWith(type, StringComparison.Ordinal)
                    && (frame.Method[type.Length] == ':' || frame.Method[type.Length] == '.'))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsFrameworkFrame(TraceFrame frame)
        {
            foreach (string ns in FrameworkNamespaces)
            {
                if (frame.Method.StartsWith(ns, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
