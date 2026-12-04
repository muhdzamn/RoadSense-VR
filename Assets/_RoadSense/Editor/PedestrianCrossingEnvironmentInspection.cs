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

public static class PedestrianCrossingEnvironmentInspection
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Folder = "Logs/PedestrianCrossing";
    [Serializable] sealed class SurfaceSample { public float offset, dropFromCrossing; public bool hit; public string collider; public Vector3 point, normal; }
    [Serializable] sealed class ObjectInfo { public string path, type; public Vector3 center, size; public bool trigger; }
    [Serializable] sealed class Report
    {
        public string scene, decision;
        public Vector3 playerStart, crossingCenter;
        public float crossingElevation, maximumDropWithin12m;
        public bool roadSupported, elevatedRoad, existingBarrierNearby, believableFallPath, severeFallSupported;
        public List<string> hierarchy = new List<string>();
        public List<SurfaceSample> lateralSamples = new List<SurfaceSample>();
        public List<ObjectInfo> nearbyObjects = new List<ObjectInfo>();
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var scenario = UnityEngine.Object.FindAnyObjectByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include) ?? throw new InvalidOperationException("Active reference crossing missing");
        var center = scenario.crossingCenter.position; var right = scenario.crossingCenter.right; var report = new Report { scene = ScenePath, playerStart = scenario.playerStart.position, crossingCenter = center, crossingElevation = center.y };
        foreach (var t in scenario.transform.GetComponentsInChildren<Transform>(true)) report.hierarchy.Add(Path(t));
        foreach (float offset in new[] { -12f, -10f, -8f, -6f, -4f, -2f, 0f, 2f, 4f, 6f, 8f, 10f, 12f })
        {
            var origin = center + right * offset + Vector3.up * 50f; var sample = new SurfaceSample { offset = offset };
            var hits = Physics.RaycastAll(origin, Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance);
            foreach (var hit in hits)
            {
                if (hit.normal.y < .5f || hit.collider.GetComponentInParent<ReferencePedestrianCrossingScenario>() || hit.collider.attachedRigidbody == scenario.player.Body || hit.collider.attachedRigidbody == scenario.pedestrianBody) continue;
                sample.hit = true; sample.collider = Path(hit.collider.transform); sample.point = hit.point; sample.normal = hit.normal; sample.dropFromCrossing = center.y - hit.point.y; break;
            }
            if (!sample.hit) sample.dropFromCrossing = 100f;
            report.lateralSamples.Add(sample);
        }
        var centerSample = report.lateralSamples.First(s => s.offset == 0f); report.roadSupported = centerSample.hit && centerSample.normal.y > .75f;
        report.maximumDropWithin12m = report.lateralSamples.Where(s => s.hit).Max(s => s.dropFromCrossing);
        report.elevatedRoad = report.lateralSamples.Any(s => s.hit && Mathf.Abs(s.offset) >= 6f && s.dropFromCrossing > 3f);
        var barrierNames = new[] { "barrier", "guardrail", "guard rail", "fence", "bridge rail", "railing" };
        foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string name = renderer.name.ToLowerInvariant(); if (!barrierNames.Any(name.Contains) || Vector3.Distance(renderer.bounds.center, center) > 45f) continue;
            report.nearbyObjects.Add(new ObjectInfo { path = Path(renderer.transform), type = "Renderer", center = renderer.bounds.center, size = renderer.bounds.size });
        }
        foreach (var collider in Physics.OverlapSphere(center, 18f, ~0, QueryTriggerInteraction.Collide))
        {
            string name = collider.name.ToLowerInvariant(); bool relevant = barrierNames.Any(name.Contains) || collider.GetComponentInParent<ReferencePedestrianCrossingScenario>(); if (!relevant) continue;
            report.nearbyObjects.Add(new ObjectInfo { path = Path(collider.transform), type = collider.GetType().Name, center = collider.bounds.center, size = collider.bounds.size, trigger = collider.isTrigger });
        }
        report.existingBarrierNearby = report.nearbyObjects.Any(o => barrierNames.Any(o.path.ToLowerInvariant().Contains));
        report.believableFallPath = report.elevatedRoad && report.lateralSamples.Any(s => s.hit && Mathf.Abs(s.offset) >= 6f && s.dropFromCrossing > 3f);
        report.severeFallSupported = report.elevatedRoad && report.existingBarrierNearby && report.believableFallPath;
        report.decision = report.severeFallSupported ? "Elevated road, existing barrier, and falling path require a follow-up physics configuration." : "Normal ground crossing: use normal collision failure only; no severe falling sequence.";
        Directory.CreateDirectory(Folder); File.WriteAllText(Folder + "/environment-validation.json", JsonUtility.ToJson(report, true));
        bool active = scenario.participantRoot.activeSelf; scenario.participantRoot.SetActive(true);
        Capture(center + Vector3.up * 30f, Quaternion.LookRotation(Vector3.down, scenario.crossingCenter.forward), true, 18f, "crossing-inspection-top.png");
        Capture(center + right * 18f + Vector3.up * 6f, Quaternion.LookRotation(center + Vector3.up * .5f - (center + right * 18f + Vector3.up * 6f)), false, 55f, "crossing-inspection-side.png");
        Capture(center - scenario.crossingCenter.forward * 25f + Vector3.up * 8f, Quaternion.LookRotation(center + Vector3.up - (center - scenario.crossingCenter.forward * 25f + Vector3.up * 8f)), false, 55f, "crossing-inspection-approach.png");
        scenario.participantRoot.SetActive(active);
    }
    static void Capture(Vector3 position, Quaternion rotation, bool orthographic, float size, string file)
    {
        var go = new GameObject("Crossing Environment Review", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave; RenderTexture rt = null; Texture2D tex = null; var cam = go.GetComponent<Camera>();
        try
        {
            cam.transform.SetPositionAndRotation(position, rotation); cam.orthographic = orthographic; if (orthographic) cam.orthographicSize = size; else cam.fieldOfView = size; cam.nearClipPlane = .05f; cam.farClipPlane = 250f;
            rt = new RenderTexture(1400, 900, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply(); File.WriteAllBytes(Folder + "/" + file, tex.EncodeToPNG());
        }
        finally { cam.targetTexture = null; RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    static string Path(Transform t) { string path = t.name; while (t.parent) { t = t.parent; path = t.name + "/" + path; } return path; }
}
#endif
