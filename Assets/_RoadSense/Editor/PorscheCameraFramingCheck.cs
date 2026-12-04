#if UNITY_EDITOR
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class PorscheCameraFramingCheck
{
    const string Prefix = "PorscheCameraFramingCheck.";
    static bool pending, prepared;
    static double deadline;
    static PorscheCameraFramingCheck() { EditorApplication.update += Tick; if (SessionState.GetBool(Prefix + "pending", false)) { pending = true; deadline = EditorApplication.timeSinceStartup + 90; } }
    public static void Run() { EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/driving.unity", OpenSceneMode.Single); SessionState.SetBool(Prefix + "pending", true); pending = true; prepared = false; deadline = EditorApplication.timeSinceStartup + 90; EditorApplication.isPlaying = true; }
    static void Tick()
    {
        if (!pending || !EditorApplication.isPlaying || Time.unscaledTime < 2f) return;
        if (EditorApplication.timeSinceStartup > deadline) { pending = false; SessionState.SetBool(Prefix + "pending", false); EditorApplication.isPlaying = false; return; }
        var car = Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include); if (!car || !car.followCamera) return;
        if (!prepared) { prepared = true; Time.timeScale = 1f; car.enabled = false; car.Body.isKinematic = true; foreach (var scenario in Object.FindObjectsByType<EmergencyBrakingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None)) scenario.DisarmScenario(); }
        Directory.CreateDirectory("Logs/DrivingPorsche");
        Capture(car, "cockpit-current.png", new Vector3(-.32f, 1.08f, .38f), false);
        Capture(car, "cockpit-back.png", new Vector3(-.32f, 1.08f, -.25f), false);
        Capture(car, "cockpit-seat.png", new Vector3(-.36f, .98f, -.35f), false);
        Capture(car, "cockpit-high.png", new Vector3(-.32f, 1.18f, -.2f), false);
        Capture(car, "cockpit-seat-down.png", new Vector3(-.36f, .98f, -.35f), false, -.25f);
        Capture(car, "cockpit-seat-level.png", new Vector3(-.36f, .98f, -.35f), false, 0f);
        Capture(car, "cockpit-back-down.png", new Vector3(-.32f, 1.08f, -.25f), false, -.25f);
        Capture(car, "chase-current.png", new Vector3(0f, 3f, -7f), true);
        Capture(car, "chase-adjusted.png", new Vector3(0f, 3.2f, -7.6f), true);
        pending = false; SessionState.SetBool(Prefix + "pending", false); EditorApplication.isPlaying = false;
    }
    static void Capture(BeginnerPorsche car, string name, Vector3 local, bool chase, float cockpitVertical = .8f)
    {
        var camera = car.followCamera; var rt = new RenderTexture(1280, 720, 24); Texture2D image = null;
        try
        {
            camera.transform.position = car.transform.TransformPoint(local);
            camera.transform.rotation = chase ? Quaternion.LookRotation(car.transform.position + Vector3.up * .75f - camera.transform.position, car.transform.up) : Quaternion.LookRotation(car.transform.forward * 4f + Vector3.up * cockpitVertical, car.transform.up);
            camera.nearClipPlane = chase ? .08f : .03f; camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt; image = new Texture2D(1280, 720, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes("Logs/DrivingPorsche/" + name, image.EncodeToPNG());
        }
        finally { camera.targetTexture = null; RenderTexture.active = null; rt.Release(); Object.DestroyImmediate(rt); if (image) Object.DestroyImmediate(image); }
    }
}
#endif
