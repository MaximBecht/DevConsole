using UnityEngine;

namespace MaximBecht.DevConsole
{
    /// <summary>One message in the console output: a log, an echoed command or a command result.</summary>
    internal sealed class ConsoleEntry
    {
        public readonly string Message;
        public readonly string StackTrace;
        public readonly LogType Type;
        /// <summary>True for the "> command" echo of a submitted line.</summary>
        public readonly bool IsInput;

        /// <summary>
        /// The stack trace is shown under the line. It belongs to the entry, not to the list row, so
        /// it survives rows being recycled while the output scrolls.
        /// </summary>
        public bool StackTraceExpanded;

        // Parsed on first use: most entries are never hovered.
        private bool framesParsed;
        private TraceFrame? callingFrame;
        private TraceFrame? sourceFrame;

        public ConsoleEntry(string message, string stackTrace, LogType type, bool isInput = false)
        {
            Message = message ?? string.Empty;
            // Unity ends traces with a newline; a build set to Stack Trace: None sends an empty one.
            StackTrace = string.IsNullOrWhiteSpace(stackTrace) ? string.Empty : stackTrace.TrimEnd();
            Type = type;
            IsInput = isInput;
        }

        public bool IsError => Type == LogType.Error || Type == LogType.Exception || Type == LogType.Assert;
        public bool IsWarning => Type == LogType.Warning;
        public bool HasStackTrace => StackTrace.Length > 0;

        /// <summary>The frame that logged the message, such as <c>PlayerStats.cs:42 PlayerStats.Update</c>.</summary>
        public TraceFrame? CallingFrame
        {
            get { ParseFrames(); return callingFrame; }
        }

        /// <summary>The first frame in the user's own code that has a file and line.</summary>
        public TraceFrame? SourceFrame
        {
            get { ParseFrames(); return sourceFrame; }
        }

        /// <summary>The whole message with its stack trace under it, for the clipboard.</summary>
        public string MessageWithStackTrace => HasStackTrace ? Message + "\n" + StackTrace : Message;

        private void ParseFrames()
        {
            if (framesParsed) return;
            framesParsed = true;
            if (!HasStackTrace) return;
            if (TraceFrame.TryGetCallingFrame(StackTrace, out var calling)) callingFrame = calling;
            if (TraceFrame.TryGetSourceFrame(StackTrace, out var source)) sourceFrame = source;
        }
    }
}
