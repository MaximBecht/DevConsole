# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-11-28

First release as a UPM package (Unity 6000.0+, verified on 6000.6.11f1).

### Added
- `DevConsole.prefab`, ready to drop into a scene.
- Input System support (falls back to the legacy Input Manager).
- `ConsoleParameterManager.Register/Unregister/RegisterSceneObjects` for runtime-spawned objects.
- `ConsoleTypeConverter`: enums, vectors, colors and culture-invariant numbers.
- Quoted arguments, method return values in the output, usage hints on wrong argument counts.
- `DevConsole.Submit`, `Toggle`, `OpenStateChanged`, `MaxLines`, `startOpen`, configurable toggle key.
- EditMode and PlayMode test suites.

### Fixed
- First launch threw a `NullReferenceException` (no config file yet), so no command was registered.
- Typing a key without arguments (`health`) ran the setter instead of printing the value.
- `float` values were parsed with the OS locale (`5.5` became `55` on German systems).
- Methods called with fewer arguments than parameters threw `IndexOutOfRangeException`.
- Arguments were not converted to the method's parameter types.
- Lookups were case-sensitive although keys are stored in lower case.
- Logs from worker threads touched UI Toolkit off the main thread.
- Every log line leaked a mouse-move callback (tooltips slowed down over time).
- Debug logging inside the parser fed back into the console on every keystroke.
- Static font asset could not be rendered by Unity 6.6's Advanced Text Generator.
- Destroyed objects stayed registered; statics leaked between Play sessions without a domain reload.
