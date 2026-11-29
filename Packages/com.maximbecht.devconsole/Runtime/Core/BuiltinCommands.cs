using System.Linq;
using System.Text;

namespace MaximBecht.DevConsole
{
    /// <summary>Commands every console has. Registered like any other static command.</summary>
    internal static class BuiltinCommands
    {
        [ConsoleMethod("help", "Lists all commands, or shows details for one")]
        private static CommandResult Help(string command = null)
        {
            var registry = DevConsole.Registry;

            if (!string.IsNullOrWhiteSpace(command))
            {
                string detail = registry.Describe(command.Trim());
                return detail == null ? CommandResult.Error($"Unknown command '{command}'.") : CommandResult.Ok(detail);
            }

            var list = new StringBuilder("Commands (help <command> for details):");
            foreach (var name in registry.Names)
            {
                var entry = registry.GetCommands(name)[0];
                list.Append("\n  ").Append(name);
                if (entry.Usage.Length > 0) list.Append(' ').Append(entry.Usage);
                string description = registry.GetCommands(name).Select(c => c.Description).FirstOrDefault(d => d != null);
                if (description != null) list.Append(" - ").Append(description);
            }
            return CommandResult.Ok(list.ToString());
        }

        [ConsoleMethod("find", "Lists commands whose name contains the text")]
        private static CommandResult Find(string text)
        {
            var matches = DevConsole.Registry.Search(text);
            return matches.Count == 0
                ? CommandResult.Error($"No command contains '{text}'.")
                : CommandResult.Ok(string.Join("\n", matches));
        }

        [ConsoleMethod("clear", "Clears the console output")]
        private static string Clear()
        {
            DevConsole.RequestClear();
            return string.Empty;
        }

        [ConsoleMethod("collapse", "Shows a message that repeats as one line with a count (on/off; no argument toggles)")]
        private static CommandResult Collapse(bool? on = null)
        {
            var view = DevConsoleView.Instance;
            if (view == null) return CommandResult.Error("There is no console window.");
            view.CollapseRepeats = on ?? !view.CollapseRepeats;
            return CommandResult.Ok(view.CollapseRepeats
                ? "Repeated messages collapse into one line."
                : "Repeated messages each take a line.");
        }

        [ConsoleMethod("echo", "Prints the text")]
        private static string Echo(string text = "") => text;

        [ConsoleMethod("exec", "Runs a command script from the config directory or StreamingAssets/cfgs")]
        private static CommandResult Exec(string file) => DevConsole.ExecuteFile(file);

        [ConsoleMethod("save", "Writes all global variables to a script (default config.cfg, run at startup)")]
        private static CommandResult Save(string file = "config.cfg") => DevConsole.SaveConfig(file);

        [ConsoleMethod("history", "Lists the commands entered this session")]
        private static string History()
        {
            var history = DevConsole.History;
            if (history.Count == 0) return "History is empty.";
            return string.Join("\n", history.Select((line, i) => $"{i + 1,3}  {line}"));
        }
    }
}
