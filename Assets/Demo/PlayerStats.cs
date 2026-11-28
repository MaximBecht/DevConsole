using MaximBecht.DevConsole;
using UnityEngine;

/// <summary>
/// Demo for the three ways to expose commands. Try in the console:
///   health | health 50 | health 50 &lt;Player 2&gt; | heal 25 | speed 7.5
///   gravity | gravity 0,-3,0 | timescale 0.5 | spawn_cube 3 | help | save
/// </summary>
public class PlayerStats : MonoBehaviour
{
    // 1) Attributes on instance members: one command per object in the scene.
    [SerializeField, ConsoleParameter("health", "Current hit points")]
    private int health = 100;

#pragma warning disable 0414 // only read through the console
    [SerializeField, ConsoleParameter("speed", "The speed of the player in m/s")]
    private float speed = 5.5f;
#pragma warning restore 0414

    [ConsoleMethod("heal", "Adds hit points")]
    private void Heal(int amount = 10) => health += amount;

    [ConsoleMethod("write", "Logs the text")]
    private void Write(string text) => Debug.Log(text);

    // 2) Attributes on static members: registered once, no scene object needed.
    [ConsoleParameter("gravity", "Physics.gravity")]
    private static Vector3 Gravity
    {
        get => Physics.gravity;
        set => Physics.gravity = value;
    }

    [ConsoleMethod("spawn_cube", "Spawns cubes in front of the camera")]
    private static string SpawnCubes(int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = new Vector3(i * 1.5f, 0.5f, 5f);
        }
        return $"Spawned {count} cube(s)";
    }

    // 3) Code API: anything, without attributes. Registered once per scene load here.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterCodeCommands()
    {
        DevConsole.AddVariable("timescale", () => Time.timeScale, v => Time.timeScale = Mathf.Max(0f, v), "Time.timeScale");
        DevConsole.AddCommand("fps", () => $"{1f / Time.smoothDeltaTime:0} fps", "Current frame rate");
    }
}
