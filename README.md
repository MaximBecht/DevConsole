# DevConsole

Developer console for Unity games, distributed as a UPM package.

- Package source: [`Packages/com.maximbecht.devconsole`](Packages/com.maximbecht.devconsole) (its README covers install and usage)
- Demo scene: `Assets/Scenes/MainScene.unity` with `Assets/Demo/PlayerStats.cs` (instance, static and code-API commands)
- Render pipeline: the sample project uses URP (settings in `Assets/Settings/`). The console itself
  is pipeline-independent: it only depends on UI Toolkit and works under Built-in, URP and HDRP.
- Dev tooling: `AgentScripts/BuildDevConsolePrefab.cs` regenerates the prefab and the demo scene wiring;
  `AgentScripts/MigrateToURP.cs` is the script that moved the project to URP

Install into a game:

```
https://github.com/MaximBecht/DevConsole.git?path=/Packages/com.maximbecht.devconsole#v0.2.0
```
