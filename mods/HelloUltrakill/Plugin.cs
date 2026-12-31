using BepInEx;
using UnityEngine;

namespace HelloUltrakill;

[BepInPlugin("pumpcharge.hello", "Hello ULTRAKILL", "1.0.0")]
public sealed class Plugin : BaseUnityPlugin
{
    private void Awake()
    {
        Logger.LogInfo("Hello from Pump Charge!");

        var persistentHost = new GameObject("HelloUltrakill") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(persistentHost);
        persistentHost.AddComponent<ModdedLabel>();
    }
}

public sealed class ModdedLabel : MonoBehaviour
{
    private void OnGUI() => GUI.Label(new Rect(12, 12, 400, 24), "Pump Charge: modded");
}
