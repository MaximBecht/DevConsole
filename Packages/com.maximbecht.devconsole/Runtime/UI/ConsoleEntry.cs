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

        /// <summary>How many times the message arrived in a row (see <see cref="IsRepeatOf"/>); 1 at first.</summary>
        public int Count { get; private set; } = 1;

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

        /// <summary>
        /// True when a log with this type, message and stack trace is the same message again. Typed
        /// commands (<see cref="IsInput"/>) never repeat: each one is something the user did. It
        /// compares the raw values as they arrive, so a repeat costs no allocation.
        /// </summary>
        public bool IsRepeatOf(string message, string stackTrace, LogType type, bool isInput = false)
        {
            if (IsInput || isInput || type != Type) return false;
            if (!string.Equals(Message, message ?? string.Empty, System.StringComparison.Ordinal)) return false;

            // The same normalization as the constructor: trailing whitespace is not part of the trace.
            int length = stackTrace?.Length ?? 0;
            while (length > 0 && char.IsWhiteSpace(stackTrace[length - 1])) length--;
            if (length != StackTrace.Length) return false;
            return length == 0 || string.CompareOrdinal(StackTrace, 0, stackTrace, 0, length) == 0;
        }

        /// <summary>Counts one more arrival of the same message.</summary>
        public void AddRepeat()
        {
            if (Count < int.MaxValue) Count++;
        }

        /// <summary>The message for the clipboard: once, with the count when it repeated.</summary>
        public string MessageForCopy => Count > 1 ? $"{Message} (repeated {Count:N0}×)" : Message;

        /// <summary>The whole message with its stack trace under it, for the clipboard.</summary>
        public string MessageWithStackTrace => HasStackTrace ? MessageForCopy + "\n" + StackTrace : MessageForCopy;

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
