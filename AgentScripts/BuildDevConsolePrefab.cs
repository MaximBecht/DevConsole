using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

// Dev-project tool (not shipped): regenerates the package prefab and puts it into the demo scene.
// Run: unity command script run --file AgentScripts/BuildDevConsolePrefab.cs --entry BuildDevConsolePrefab.Run
public static class BuildDevConsolePrefab
{
    const string Root = "Packages/com.maximbecht.devconsole/Runtime/";
    const string PrefabPath = Root + "Prefabs/DevConsole.prefab";

    public static string Run()
    {
        var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(Root + "UI/DevConsolePanelSettings.asset");
        var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "UI/DevConsole.uxml");
        if (panelSettings == null || uxml == null) return "missing assets";

        // Draw above any game UI.
        panelSettings.sortingOrder = 1000;
        EditorUtility.SetDirty(panelSettings);

        var go = new GameObject("DevConsole");
        var panelRenderer = go.AddComponent<PanelRenderer>();
        panelRenderer.panelSettings = panelSettings;
        panelRenderer.visualTreeAsset = uxml;
        var console = go.AddComponent<MaximBecht.DevConsole.DevConsoleView>();
        var tooltip = go.AddComponent<MaximBecht.DevConsole.TooltipController>();
        tooltip.panelRenderer = panelRenderer;
        var so = new SerializedObject(console);
        so.FindProperty("panelRenderer").objectReferenceValue = panelRenderer;
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();

        // Demo scene: replace the hand-built console object with the prefab instance.
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Single);
        foreach (var old in scene.GetRootGameObjects().Where(g => g.name == "DevConsole").ToList())
            Object.DestroyImmediate(old);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        var instanceConsole = new SerializedObject(instance.GetComponent<MaximBecht.DevConsole.DevConsoleView>());
        instanceConsole.FindProperty("startOpen").boolValue = true; // demo scene shows it immediately
        instanceConsole.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene);

        // Make the demo scene the build scene so a dev build works out of the box.
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/MainScene.unity", true) };
        return "ok: " + AssetDatabase.AssetPathToGUID(PrefabPath);
    }
}
