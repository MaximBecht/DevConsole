# DevConsole

In-game developer console for Unity 6.6+ (UI Toolkit). Expose fields, properties and methods as console
commands with attributes or a code API, run command scripts at startup, and see `Debug.Log` output
in-game, with the line that logged it and its stack trace a right-click away. Works with the Input System and the legacy Input Manager. It only depends on
UI Toolkit, so it works the same under the Built-in Render Pipeline, URP and HDRP.

## Install

**Package Manager → + → Install package from git URL…**

```
https://github.com/MaximBecht/DevConsole.git?path=/Packages/com.maximbecht.devconsole#v0.1.0
```

or in `Packages/manifest.json`:

```json
"com.maximbecht.devconsole": "https://github.com/MaximBecht/DevConsole.git?path=/Packages/com.maximbecht.devconsole#v0.1.0"
```

**Updating:** change the tag (`#v0.1.0` → `#v0.2.0`). Without a tag the package is locked to the
commit in `packages-lock.json` until you press *Update* in the Package Manager. Pin tags in games you ship.

## Quick start

1. Drag `Packages/DevConsole/Runtime/Prefabs/DevConsole.prefab` into your first scene. It survives
   scene loads; duplicates in later scenes remove themselves.
2. Press **`** (the key below Esc, `^` on German keyboards). The key is configurable on the prefab.
3. Type `help`.

## Exposing commands

```csharp
using MaximBecht.DevConsole;

public class PlayerStats : MonoBehaviour
{
    // Instance members: one command per object in the scene.
    [ConsoleParameter("health", "Current hit points")] private int health = 100;
    [ConsoleMethod("heal", "Adds hit points")] private void Heal(int amount = 10) => health += amount;

    // Static members: registered once at startup, no object needed.
    [ConsoleParameter("gravity")] private static Vector3 Gravity { get => Physics.gravity; set => Physics.gravity = value; }
    [ConsoleMethod("kill_all")] private static string KillAll() => $"Killed {Enemy.KillAll()} enemies";
}
```

Code API (no attributes needed):

```csharp
DevConsole.AddVariable("timescale", () => Time.timeScale, v => Time.timeScale = v, "Time.timeScale");
DevConsole.AddCommand("tp", (Vector3 position) => player.position = position, "Teleport");
DevConsole.AddCommand("noclip", () => { noclip = !noclip; }, owner: this); // removed when `this` is destroyed
DevConsole.RemoveCommand("tp");
```

An expression lambda that has a value (`() => god = !god`) binds to the `Func` overload, and its
result is printed. Use a block body (`() => { ... }`) if you don't want that. Methods returning
`string` print it as-is; return `CommandResult.Error("...")` to report a failure.

**Registration:** static members are found in every assembly that references DevConsole. Objects in
scenes are registered when their scene loads. Register objects you spawn later yourself:

```csharp
void OnEnable()  => DevConsole.Register(this);
void OnDisable() => DevConsole.Unregister(this);
```

Destroyed objects are dropped automatically.

## Typing commands

| Input                   | Effect                                              |
|-------------------------|-----------------------------------------------------|
| `health`                | prints the value (on every object that has it)      |
| `health 50`             | sets it on every object                             |
| `health 50 <Player 2>`  | only on the GameObject named `Player 2`             |
| `gravity 0 -3 0`        | vectors: `0 -3 0` or `0,-3,0`                       |
| `heal` / `heal 25`      | calls the method (missing args use their defaults)  |
| `say "hello world"`     | quotes keep spaces together                         |

**Up/Down** walk through the history. Below the input, the commands whose name contains the typed
word are suggested: an exact match first, then names that start with it, then the rest. **Tab**
puts the highlighted one in place of the typed command word and keeps any arguments (`hea 25`
becomes `heal 25`); pressing **Tab** again moves on to the next suggestion, **Shift+Tab** back.
Clicking a suggestion does the same. Names are case-insensitive,
and numbers always use `.` as the decimal separator, whatever the OS locale.
Supported types: numbers, `bool` (`true/false/1/0/on/off`), `string`, enums, `Vector2/3/4`, and
`Color` (`#ff8800`, `red`, `1,0.5,0`).

Built-in commands: `help [command]`, `find <text>`, `clear`, `collapse [on|off]`, `echo <text>`, `exec <file>`, `save [file]`, `history`.

## Reading the output

Hovering a line shows where it was logged, such as `PlayerStats.cs:42 PlayerStats.Update`.
**Right-click** any line (logs, the `> command` echo and results) for:

- **Copy message**: always the whole message, also when it has several lines.
- **Copy message with stack trace**: the message with its full trace under it.
- **Show / Hide stack trace**: shows the trace under the line, smaller and dimmer. Clicking the
  trace hides it again. The small chevron left of a line that has a trace does the same.
- **Open source** (Editor only): opens your own code's first frame at its file and line.

The trace entries appear only when the line has one. Showing a trace does not move what you are
reading: at the bottom the output stays at the bottom, scrolled up the line stays where it is.
In builds, what a trace holds depends on *Player Settings → Stack Trace*; with `None` there is
none. WebGL builds copy through the browser's clipboard.

A message that arrives again right after itself, with the same type, text and stack trace, does
not take another line: its line gets a count such as `×128` instead. An exception thrown in
`Update` every frame is then one line and no longer pushes everything else out of `maxLines`. Only
consecutive messages collapse, so the output still shows what happened in order, and the same
message logged from two places stays two lines. Copying such a line takes the message once, with
`(repeated 128×)` after it. Turn it off with **Collapse Repeats** on the `DevConsoleView`,
`DevConsoleView.Instance.CollapseRepeats = false`, or the `collapse off` command.

## Command scripts

Scripts are plain text, one command per line, with `//` or `#` comments:

```
// autoexec.cfg
timescale 1
gravity 0 -9.81 0
god on
```

- After the first scene loads, `config.cfg` and then `autoexec.cfg` run if they exist.
- `save` writes all global variables (static members and `AddVariable`) to `config.cfg`, so they
  persist. Values on scene objects aren't saved.
- `exec <file>` runs any script.
- Files are looked up in `DevConsole.ConfigDirectory` (default `Application.persistentDataPath/cfgs`),
  then in `StreamingAssets/cfgs`, which is where defaults that ship with your game go.

To change the startup scripts:

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
static void ConfigureConsole() => DevConsole.AutoExecFiles = new[] { "autoexec.cfg" };
```

## Release builds

| Build                                   | `DevConsole.IsAvailable` | `DevConsole.Enabled` (default) |
|-----------------------------------------|--------------------------|--------------------------------|
| Editor, Development Build               | true                     | true                           |
| Release                                 | false                    | false                          |
| Release + define `DEVCONSOLE_IN_RELEASE`| true                     | false                          |

- **Not available:** nothing is registered, and the console prefab destroys itself.
- **Opting in:** add `DEVCONSOLE_IN_RELEASE` under *Project Settings → Player → Scripting Define
  Symbols*. The console is then included but locked, and your game decides how to unlock it:

```csharp
if (secretComboEntered) DevConsole.Enabled = true;
```

While `Enabled` is false the toggle key does nothing. `DevConsole.EnabledChanged` tells you when it
changes, and `DevConsoleView.Instance.OpenStateChanged` tells you when the window opens or closes, for
example to pause player input.

## Development

This repository is a Unity 6000.6 project (on URP) that embeds the package under
`Packages/com.maximbecht.devconsole`. Tests are in `Tests/Editor` (EditMode) and `Tests/Runtime`
(PlayMode) and run from the Test Runner window.

To release: bump `version` in `package.json`, add a `CHANGELOG.md` entry, commit, then
`git tag v0.x.y && git push --tags`.

## License

The code is MIT. The Courier Prime font is under the SIL Open Font License 1.1; see
[`Third Party Notices.md`](Third%20Party%20Notices.md).
