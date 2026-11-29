using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace MaximBecht.DevConsole
{
    /// <summary>Copies text to the system clipboard, in WebGL builds through the browser.</summary>
    internal static class ConsoleClipboard
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void DevConsole_CopyToClipboard(string text);
#endif

        public static void Copy(string text)
        {
            text ??= string.Empty;
#if UNITY_WEBGL && !UNITY_EDITOR
            // The browser keeps its own clipboard; systemCopyBuffer only changes Unity's copy of it.
            DevConsole_CopyToClipboard(text);
#endif
            GUIUtility.systemCopyBuffer = text;
        }
    }
}
