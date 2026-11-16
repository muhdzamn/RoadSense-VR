#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class EmergencyBrakingInspection
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Folder = "Logs/EmergencyBraking";
    [Serializable] sealed class VehicleInfo { public string rootPosition, rootEuler, rootScale, visualPosition, visualEuler, visualScale, boundsCenter, boundsSize, boundsMin, boundsMax, localBoundsCenter, localBoundsSize, localBoundsMin, localBoundsMax; public float roadHeight, bottomClearance; }
    [Serializable] sealed class RendererInfo { public string path, materials, center, size; }
    [Serializable] sealed class LightInfo { public string path, type; public float intensity, range; public Color color; }
    [Serializable] sealed class Report
    {
        public string scene;
        public VehicleInfo bmw, porsche;
        public List<RendererInfo> bmwRenderers = new List<RendererInfo>();
        public List<LightInfo> lights = new List<LightInfo>();
        public List<string> brakeLightStates = new List<string>();
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var scenario = UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include) ?? throw new InvalidOperationException("Emergency scenario missing");
        var player = scenario.player; var bmw = scenario.leadBody.transform; var visual = bmw.transform.Find("BMW_E30_Visual");
        if (!visual) throw new InvalidOperationException("BMW visual missing");
        var report = new Report { scene = ScenePath, bmw = InspectVehicle(bmw, visual), porsche = InspectVehicle(player.transform, player.transform) };
        foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true)) report.bmwRenderers.Add(new RendererInfo { path = Path(renderer.transform), materials = string.Join(", ", renderer.sharedMaterials.Where(m => m).Select(m => m.name)), center = renderer.bounds.center.ToString(), size = renderer.bounds.size.ToString() });
        foreach (var light in bmw.GetComponentsInChildren<Light>(true)) report.lights.Add(new LightInfo { path = Path(light.transform), type = light.type.ToString(), intensity = light.intensity, range = light.range, color = light.color });
        foreach (var light in scenario.brakeLights) report.brakeLightStates.Add(light ? light.name + " active=" + light.activeSelf + " position=" + light.transform.position + " scale=" + light.transform.lossyScale : "missing");
        Directory.CreateDirectory(Folder); File.WriteAllText(Folder + "/vehicle-inspection.json", JsonUtility.ToJson(report, true));
        bool active = bmw.gameObject.activeSelf; bmw.gameObject.SetActive(true); var bounds = Bounds(visual);
        var center = bounds.center; var forward = scenario.leadStart.forward; var right = scenario.leadStart.right;
        Capture(center - forward * 8f + Vector3.up * 3f, center + Vector3.up * .5f, "bmw-rear-lights-off.png");
        Capture(center + forward * 8f + Vector3.up * 3f, center + Vector3.up * .5f, "bmw-front.png");
        Capture(center + right * 8f + Vector3.up * 3f, center + Vector3.up * .5f, "bmw-side.png");
        foreach (var light in scenario.brakeLights) if (light) light.SetActive(true);
        Capture(center - forward * 8f + Vector3.up * 3f, center + Vector3.up * .5f, "bmw-rear-lights-on.png");
        foreach (var light in scenario.brakeLights) if (light) light.SetActive(false); bmw.gameObject.SetActive(active);
    }
    static VehicleInfo InspectVehicle(Transform root, Transform visual)
    {
        var bounds = Bounds(visual); var local = LocalBounds(root, visual); float road = RoadHeight(bounds.center);
        return new VehicleInfo { rootPosition = root.position.ToString(), rootEuler = root.eulerAngles.ToString(), rootScale = root.localScale.ToString(), visualPosition = visual.position.ToString(), visualEuler = visual.eulerAngles.ToString(), visualScale = visual.localScale.ToString("F6"), boundsCenter = bounds.center.ToString(), boundsSize = bounds.size.ToString(), boundsMin = bounds.min.ToString(), boundsMax = bounds.max.ToString(), localBoundsCenter = local.center.ToString(), localBoundsSize = local.size.ToString(), localBoundsMin = local.min.ToString(), localBoundsMax = local.max.ToString(), roadHeight = road, bottomClearance = bounds.min.y - road };
    }
    static Bounds Bounds(Transform root) { var renderers = root.GetComponentsInChildren<Renderer>(true); var bounds = renderers[0].bounds; foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds); return bounds; }
    static Bounds LocalBounds(Transform root, Transform visual)
    {
        bool first = true; var bounds = new Bounds();
        foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.sharedMesh) continue;
            foreach (var vertex in filter.sharedMesh.vertices)
            {
                var point = root.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
            }
        }
        return bounds;
    }
    static float RoadHeight(Vector3 position)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(position.x, 80f, position.z), Vector3.down, 150f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (hit.normal.y < .75f || !hit.collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City")) continue;
            var renderer = hit.collider.GetComponent<Renderer>() ?? hit.collider.GetComponentInChildren<Renderer>(); string texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "";
            if (texture.StartsWith("FL_Road", StringComparison.OrdinalIgnoreCase)) return hit.point.y;
        }
        return float.NaN;
    }
    static void Capture(Vector3 position, Vector3 lookAt, string file)
    {
        var go = new GameObject("Emergency Vehicle Review", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave; var cam = go.GetComponent<Camera>(); RenderTexture rt = null; Texture2D tex = null;
        try { cam.transform.position = position; cam.transform.rotation = Quaternion.LookRotation(lookAt - position); cam.fieldOfView = 50f; cam.nearClipPlane = .05f; rt = new RenderTexture(1400, 900, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply(); File.WriteAllBytes(Folder + "/" + file, tex.EncodeToPNG()); }
        finally { cam.targetTexture = null; RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    static string Path(Transform t) { string path = t.name; while (t.parent) { t = t.parent; path = t.name + "/" + path; } return path; }
}
#endif
