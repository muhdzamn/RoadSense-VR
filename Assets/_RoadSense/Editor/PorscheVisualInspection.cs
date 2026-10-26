#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class PorscheVisualInspection
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Output = "Logs/DrivingPorsche/visual-inspection.json";
    [Serializable] sealed class MaterialInfo { public string name, path, shader, baseMap, renderType; public Color baseColor; public float surface, blend, zWrite, cull; public int renderQueue; }
    [Serializable] sealed class SubmeshInfo { public string renderer, material; public int triangles; public Vector3 center, size; }
    [Serializable] sealed class RendererInfo { public string path; public Vector3 localBoundsCenter, localBoundsSize; public List<MaterialInfo> materials = new List<MaterialInfo>(); }
    [Serializable] sealed class VolumeInfo { public string path, profile; public bool enabled, global; public int layer; public float priority; public List<string> components = new List<string>(); }
    [Serializable] sealed class Report
    {
        public string scene, camera, cameraPosition;
        public bool cameraPostProcessing, cameraShadows, xrEnabled;
        public int cameraVolumeMask, rendererCount;
        public List<string> carScripts = new List<string>();
        public List<RendererInfo> renderers = new List<RendererInfo>();
        public List<SubmeshInfo> submeshes = new List<SubmeshInfo>();
        public List<VolumeInfo> volumes = new List<VolumeInfo>();
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var car = UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include) ?? throw new InvalidOperationException("Porsche missing");
        var camera = car.followCamera; var data = camera ? camera.GetComponent<UniversalAdditionalCameraData>() : null;
        var report = new Report { scene = ScenePath, camera = camera ? camera.name : "missing", cameraPosition = camera ? camera.transform.position.ToString() : "", cameraPostProcessing = data && data.renderPostProcessing, cameraShadows = data && data.renderShadows, cameraVolumeMask = data ? data.volumeLayerMask.value : -1, xrEnabled = UnityEngine.XR.XRSettings.enabled };
        report.carScripts.AddRange(car.GetComponents<MonoBehaviour>().Where(c => c).Select(c => c.GetType().FullName));
        foreach (var renderer in car.GetComponentsInChildren<MeshRenderer>(true))
        {
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter ? filter.sharedMesh : null;
            var ri = new RendererInfo { path = renderer.name, localBoundsCenter = renderer.localBounds.center, localBoundsSize = renderer.localBounds.size };
            var materials = renderer.sharedMaterials; report.rendererCount++;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i]; if (!material) continue;
                ri.materials.Add(new MaterialInfo { name = material.name, path = AssetDatabase.GetAssetPath(material), shader = material.shader ? material.shader.name : "", baseMap = AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")), renderType = material.GetTag("RenderType", false, ""), baseColor = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.clear, surface = material.HasProperty("_Surface") ? material.GetFloat("_Surface") : -1, blend = material.HasProperty("_Blend") ? material.GetFloat("_Blend") : -1, zWrite = material.HasProperty("_ZWrite") ? material.GetFloat("_ZWrite") : -1, cull = material.HasProperty("_Cull") ? material.GetFloat("_Cull") : -1, renderQueue = material.renderQueue });
                if (!mesh || i >= mesh.subMeshCount) continue;
                var triangles = mesh.GetTriangles(i); if (triangles.Length == 0) continue; var vertices = mesh.vertices; var min = vertices[triangles[0]]; var max = min;
                foreach (int index in triangles) { min = Vector3.Min(min, vertices[index]); max = Vector3.Max(max, vertices[index]); }
                report.submeshes.Add(new SubmeshInfo { renderer = renderer.name, material = material.name, triangles = triangles.Length / 3, center = (min + max) * .5f, size = max - min });
            }
            report.renderers.Add(ri);
        }
        foreach (var volume in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var vi = new VolumeInfo { path = Path(volume.transform), profile = volume.sharedProfile ? AssetDatabase.GetAssetPath(volume.sharedProfile) : "inline", enabled = volume.isActiveAndEnabled, global = volume.isGlobal, layer = volume.gameObject.layer, priority = volume.priority };
            if (volume.sharedProfile) vi.components.AddRange(volume.sharedProfile.components.Select(c => c.GetType().Name + " active=" + c.active)); report.volumes.Add(vi);
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Output)); File.WriteAllText(Output, JsonUtility.ToJson(report, true));
    }
    static string Path(Transform t) { string path = t.name; while (t.parent) { t = t.parent; path = t.name + "/" + path; } return path; }
}
#endif
