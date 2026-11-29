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

        public ConsoleEntry(string message, string stackTrace, LogType type, bool isInput = false)
        {
            Message = message ?? string.Empty;
            StackTrace = stackTrace ?? string.Empty;
            Type = type;
            IsInput = isInput;
        }

        public bool IsError => Type == LogType.Error || Type == LogType.Exception || Type == LogType.Assert;
        public bool IsWarning => Type == LogType.Warning;
    }
}
