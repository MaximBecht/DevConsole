# DevConsole

In-game developer console for Unity 6 (UI Toolkit). Expose fields, properties and methods of your
MonoBehaviours as console commands, and see `Debug.Log` output (with stack-trace tooltips) in-game.

## Install

**Package Manager → + → Install package from git URL…**

```
https://github.com/MaximBecht/DevConsole.git?path=/Packages/com.maximbecht.devconsole#v0.1.0
```

or add it to `Packages/manifest.json`:

```json
"com.maximbecht.devconsole": "https://github.com/MaximBecht/DevConsole.git?path=/Packages/com.maximbecht.devconsole#v0.1.0"
```

**Updating:** change the tag (`#v0.1.0` → `#v0.2.0`) and Unity fetches the new version. Without a tag
the package is locked to the commit in `packages-lock.json`; removing that entry (or using the
Package Manager's *Update* button) pulls the latest `main`. Pin a tag for games you ship.

Works with the **Input System** package and with the legacy Input Manager.

## Use

1. Drag `Packages/DevConsole/Runtime/Prefabs/DevConsole.prefab` into your first scene.
2. Mark members:

```csharp
using DevConsole;

public class PlayerStats : MonoBehaviour
{
    [ConsoleParameter("health", "Current HP")] private int health = 100;
    [ConsoleParameter] public Vector3 spawnPoint;

    [ConsoleMethod("heal")] private void Heal(int amount = 10) => health += amount;
}
```

3. Press **/** (configurable on the prefab) and type:

| Input                   | Effect                                              |
|-------------------------|-----------------------------------------------------|
| `health`                | prints the value on every instance                  |
| `health 50`             | sets it on every instance                           |
| `health 50 <Player 2>`  | only on the GameObject named `Player 2`             |
| `spawnpoint 1 2 3`      | vectors: `1 2 3` or `1,2,3`                         |
| `heal` / `heal 25`      | calls the method (missing args use their defaults)  |
| `say "hello world"`     | quotes keep spaces together                         |

Keys are case-insensitive. Numbers always use `.` as decimal separator, whatever the OS locale.
Supported types: numbers, `bool` (`true/false/1/0/on/off`), `string`, enums, `Vector2/3/4`,
`Color` (`#ff8800`, `red`, `1,0.5,0`).

### Objects spawned at runtime

Scene objects are registered automatically after the first scene loads. For anything spawned or
loaded later:

```csharp
void OnEnable()  => ConsoleParameterManager.Register(this);
void OnDisable() => ConsoleParameterManager.Unregister(this);
```

or call `ConsoleParameterManager.RegisterSceneObjects()` after loading a scene. Destroyed objects are
dropped automatically.

### Pausing game input while typing

```csharp
FindAnyObjectByType<DevConsole.DevConsole>().OpenStateChanged += open => playerInput.enabled = !open;
```

## Development

This repository is a Unity project that embeds the package under `Packages/com.maximbecht.devconsole`.
Open it with Unity 6000.6; tests live in `Tests/Editor` (EditMode) and `Tests/Runtime` (PlayMode) and
run from the Test Runner window.

To release: bump `version` in `package.json`, add a `CHANGELOG.md` entry, commit, then
`git tag v0.x.y && git push --tags`.
