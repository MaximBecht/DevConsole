using UnityEngine;
using DevConsole;

/// <summary>
/// Class used only for testing
/// </summary>
public class PlayerStats : MonoBehaviour
{
#pragma warning disable 0414
    [SerializeField, ConsoleParameter("health", 12)]
    private int health = 100;

    [SerializeField, ConsoleParameter("speed", "The speed of the player in m/s")]
    private float speed = 5.5f;

    [ConsoleParameter("a", "test")]
    private int i = 7;
#pragma warning restore 0414

    private void Update()
    {
        // just to show the current value in the console for testing
        //if (Input.GetKeyDown(KeyCode.H))
        //{
        //    Debug.Log(ConsoleParameterManager.HandleCommand("health"));
        //    ConsoleParameterManager.HandleCommand("health 20");
        //    Debug.Log(ConsoleParameterManager.HandleCommand("health"));
        //}

        //if(i < 5000) 
        //{
        //    Debug.Log($"[PlayerStats] i: {i++}");
        //}
    }

    [ConsoleMethod]
    private void test()
    {
        Debug.Log("Test!");
    }

    [ConsoleMethod]
    private void write(string input)
    {
        Debug.Log(input);
    }

    [ConsoleMethod]
    private void write_int(int a = 2)
    {
        Debug.Log(a);
    }
}
