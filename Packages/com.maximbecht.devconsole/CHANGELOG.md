# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.2.0] - 2026-11-30

### Changed
- The output is a virtualized list over a fixed-size message buffer: only visible rows are built,
  and the view is refreshed at most once per frame. A burst of 10,000 logs now takes about 1 ms
  instead of about 140 ms, and steady log spam no longer slows the game down
  ([#1](https://github.com/MaximBecht/DevConsole/issues/1)).
- Lines logged while the console is closed are stored and only drawn when it opens.
- Messages longer than 10,000 characters are shortened on screen; the full message is kept.
- The output only follows new lines while it is scrolled to the bottom. Scroll up and it stays
  where it is, even while `maxLines` trims old lines, and a "↓ N new" button shows what arrived
  since. Clicking it, scrolling back to the bottom or submitting a command follows again
  ([#2](https://github.com/MaximBecht/DevConsole/issues/2)).
- Slim scroll bars for the output and the suggestions: a 6 px rounded thumb without arrow buttons
  on a transparent track. It is dim while idle and brightens on hover and while you scroll. The bar
  keeps its own gutter, so lines wrap before it and never run under it
  ([#3](https://github.com/MaximBecht/DevConsole/issues/3)).
- Suggestions can be clicked: the command replaces the typed command word in the input, arguments
  already typed are kept, and the input gets the focus back with the caret at the end. Hovering a
  suggestion lights its row instead of turning the text red
  ([#5](https://github.com/MaximBecht/DevConsole/issues/5)).
- Tab completion follows the suggestions. They are ranked: exact match first, then names that
  start with the typed word, then names that only contain it, alphabetical within each group. The
  top one is highlighted; Tab puts it in, Tab again moves on to the next one and Shift+Tab back,
  always through the suggestions for what was typed. Only the command word is replaced, so
  `heal 50` becomes `pm_heal 50`. Tab no longer fills in just the part several names share, and
  `CommandRegistry.Complete` now returns the input completed with the best match
  ([#7](https://github.com/MaximBecht/DevConsole/issues/7)).
- The tooltip of a line shows the frame that logged it, such as `PlayerStats.cs:42 PlayerStats.Update`,
  instead of the whole stack trace ([#6](https://github.com/MaximBecht/DevConsole/issues/6)).

### Fixed
- Tab completes every suggested command. It used to complete only names starting with the typed
  word while the list also showed names that merely contain it.
- The suggestion list no longer runs off screen or squeezes the console. It is as tall as its
  rows, at most ten, and never taller than the space left under the console; the rest scroll
  with the mouse wheel. The wheel event stops in the list, and the list takes no space below its
  last row ([#4](https://github.com/MaximBecht/DevConsole/issues/4)).
- Logs written earlier in the same frame no longer appear between a command's `> echo` line and its result.
- Usage and error messages name an optional `bool?` (or other nullable) parameter by its type,
  `Boolean`, instead of ``Nullable`1``.
- The hover tooltip, the "↓ N new" button and the "Copied" toast use Courier Prime like the rest of
  the console instead of Unity's default font. The font is set once for the whole console (and
  its right-click menu), so new elements get it too
  ([#16](https://github.com/MaximBecht/DevConsole/issues/16)).

### Added
- Right-click any output line for **Copy message**, **Copy message with stack trace**,
  **Show / Hide stack trace** and, in the Editor, **Open source**, which opens the first frame from
  your own code at its file and line. Copying always takes the whole message, also over several
  lines; a short "Copied" confirms it. The menu works at runtime (`GenericDropdownMenu`), and
  WebGL builds copy through the browser ([#6](https://github.com/MaximBecht/DevConsole/issues/6)).
- A line's stack trace can be shown under it, indented, smaller and dimmer. Show it from the menu
  or the small chevron left of the line, and click the trace to hide it. Whether it is shown
  belongs to the message, so it survives scrolling. Showing or hiding it keeps the view attached
  at the bottom, and while scrolled up the line stays where it is
  ([#9](https://github.com/MaximBecht/DevConsole/issues/9)).
- A message that repeats right after itself (same type, text and stack trace) adds to a `×N` badge
  on its line instead of taking a new line, so an error logged every frame no longer pushes
  everything else out of `maxLines`. Only consecutive messages collapse; typed commands never do.
  The badge updates without moving the view. Copying the line takes the message once, with
  `(repeated N×)` after it. On by default: `collapseRepeats` on `DevConsoleView`
  (`CollapseRepeats` in code) and the `collapse [on|off]` command turn it off
  ([#8](https://github.com/MaximBecht/DevConsole/issues/8)).
- `CommandRegistry.Suggest` returns the matches as `CommandSuggestion`s, each with the command
  name next to its display text, and `CommandRegistry.ReplaceCommandWord` swaps the command word
  of an input line while keeping its arguments.
- PlayMode stress tests (category `Stress`) that write their timings to `Logs/DevConsoleStress.txt`.

## [0.1.0] - 2026-11-28

First release as a UPM package (Unity 6000.6+, verified on 6000.6.11f1).

### Added
- `DevConsole.prefab`, ready to drop into a scene; it persists across scene loads.
- Static `DevConsole` API: `AddCommand`, `AddVariable`, `RemoveCommand`, `Register`/`Unregister`,
  `Execute`, `ExecuteFile`, `SaveConfig`.
- Static `[ConsoleParameter]`/`[ConsoleMethod]` members, discovered in all assemblies that reference DevConsole.
- Automatic registration of objects when their scene loads.
- Command scripts: `config.cfg` and `autoexec.cfg` run at startup; `exec`, `save`.
- Built-in commands: `help`, `find`, `clear`, `echo`, `exec`, `save`, `history`.
- Command history (Up/Down), Tab completion, error lines shown in red.
- Release builds: the console is excluded unless `DEVCONSOLE_IN_RELEASE` is defined. When opted in it
  starts locked until the game sets `DevConsole.Enabled = true`.
- Input System support (with a legacy Input Manager fallback).
- `ConsoleTypeConverter`: enums, vectors, colors and culture-invariant numbers.
- EditMode and PlayMode test suites.

### Changed
- The prefab renders with a `PanelRenderer` instead of the superseded `UIDocument`, which is why the
  package now requires Unity 6000.6.
- Namespace is now `MaximBecht.DevConsole`; the window component is `DevConsoleView`.
- Default toggle key is Backquote (below Esc) instead of `/`.
- Font is Courier Prime (SIL OFL 1.1) instead of Consolas, which cannot be redistributed.
- Attributes take `(name)` or `(name, description)`; the default-value overloads were removed.
- YAML config and the bundled YamlDotNet.dll were removed in favour of command scripts.

### Fixed
- First launch threw a `NullReferenceException` (no config file yet), so no command was registered.
- Typing a name without arguments ran the setter instead of printing the value.
- Numbers were parsed with the OS locale (`5.5` became `55` on German systems).
- Methods called with fewer arguments than parameters threw `IndexOutOfRangeException`, and
  arguments were not converted to the parameter types.
- Lookups were case-sensitive.
- Logs from worker threads touched UI Toolkit off the main thread.
- Every log line leaked a mouse-move callback.
- Static font assets could not be rendered by Unity 6.6's text system.
- Destroyed objects stayed registered; state leaked between Play sessions without a domain reload.

[Unreleased]: https://github.com/MaximBecht/DevConsole/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/MaximBecht/DevConsole/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/MaximBecht/DevConsole/releases/tag/v0.1.0
