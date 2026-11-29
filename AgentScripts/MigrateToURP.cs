// Moves the host project from the Built-in Render Pipeline to URP (issue #17).
// The package itself stays pipeline-independent; only the project settings, scene and demo change.
//
// Run (Editor open, URP in Packages/manifest.json):
//   unity command script run --file AgentScripts/MigrateToURP.cs --entry MigrateToURP.CreateAndAssign
//   unity command script run --file AgentScripts/MigrateToURP.cs --entry MigrateToURP.ConvertScene
// Re-running is safe: existing assets are reused.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Rendering.Universal;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class MigrateToURP
{
    const string Folder = "Assets/Settings";
    const string AssetPath = Folder + "/URP-Default.asset";
    const string RendererPath = Folder + "/URP-Default_Renderer.asset";
    const string ScenePath = "Assets/Scenes/MainScene.unity";

    // Step 1: create one URP asset + Universal Renderer, assign it in Graphics settings and on every Quality level.
    public static string CreateAndAssign()
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets", "Settings");

        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
        if (asset == null)
        {
            // Same path as Assets > Create > Rendering > URP Asset (with Universal Renderer).
            var createRenderer = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset",
                BindingFlags.NonPublic | BindingFlags.Static);
            var renderer = (ScriptableRendererData)createRenderer.Invoke(null,
                new object[] { RendererPath, RendererType.UniversalRenderer, false, "Renderer" });
            asset = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(asset, AssetPath);
        }

        GraphicsSettings.defaultRenderPipeline = asset;

        int current = QualitySettings.GetQualityLevel();
        var names = QualitySettings.names;
        for (int i = 0; i < names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = asset;
        }
        QualitySettings.SetQualityLevel(current, false);

        // URP drops its Global Settings and default Volume Profile in the Assets root on import; keep them with the rest.
        foreach (var name in new[] { "UniversalRenderPipelineGlobalSettings.asset", "DefaultVolumeProfile.asset" })
            if (AssetDatabase.AssetPathExists("Assets/" + name))
            {
                var error = AssetDatabase.MoveAsset("Assets/" + name, Folder + "/" + name);
                if (!string.IsNullOrEmpty(error)) Debug.LogError(error);
            }

        AssetDatabase.SaveAssets();
        return $"URP asset {AssetPath} assigned to Graphics + {names.Length} quality levels; current pipeline: {GraphicsSettings.currentRenderPipeline?.name}";
    }

    // Step 2: run the Render Pipeline Converter on the scene, then make sure the camera and light carry URP data.
    public static async Task<string> ConvertScene()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // Built-in -> URP container: material references (Default-Material on the demo cubes) and project materials.
        // The converters scan through the Search service, so they finish on a later editor tick: wait for them.
        Converters.RunInBatchMode("BuiltInToURP", new List<string> { "ReadonlyMaterial", "Material" }, isInclusive: true);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (UsesBuiltInMaterial(scene) && DateTime.UtcNow < deadline)
            await Task.Delay(250);
        if (UsesBuiltInMaterial(scene))
            throw new TimeoutException("Render Pipeline Converter did not convert the scene's material references");

        var log = new List<string>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                if (!cam.TryGetComponent<UniversalAdditionalCameraData>(out _))
                {
                    cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                    log.Add($"camera data on {cam.name}");
                }
            foreach (var light in root.GetComponentsInChildren<Light>(true))
                if (!light.TryGetComponent<UniversalAdditionalLightData>(out _))
                {
                    light.gameObject.AddComponent<UniversalAdditionalLightData>();
                    log.Add($"light data on {light.name}");
                }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    log.Add($"{r.name}: {(m ? m.name + " / " + m.shader.name : "null")}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return string.Join("\n", log);
    }

    // Built-in read-only materials (Default-Material and friends) live in the editor's builtin resources, not in Assets/ or Packages/.
    static bool UsesBuiltInMaterial(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && AssetDatabase.GetAssetPath(m).StartsWith("Resources/unity_builtin_extra"))
                        return true;
        return false;
    }
}
