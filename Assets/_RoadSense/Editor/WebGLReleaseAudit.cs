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
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class WebGLReleaseAudit
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class NamedValue { public string name; public long value; public string detail; }
    [Serializable] sealed class Report
    {
        public string unityVersion, scene, productVersion, renderPipeline, qualityLevel;
        public bool developmentBuild, debugging, webGLThreads;
        public int initialMemoryMB, maximumMemoryMB, rootObjects, missingScripts;
        public int porscheControllers, legacyPlayerCars, lessonManagers, drivingScores, selectionSystems;
        public int emergencyManagers, reverseParkingManagers, pedestrianManagers;
        public int cameras, canvases, buttons, rigidbodies, colliders, renderers, activeRenderers, lights, shadowCastingLights, audioSources, particleSystems, animators;
        public int materialSlots, uniqueMaterials, uniqueTextures, maximumTextureSize;
        public long estimatedTextureRGBABytes, sceneMeshTriangles;
        public string porscheState, cameraState, scoreState, lessonState;
        public List<string> buildScenes = new List<string>(), vehicleObjects = new List<string>(), bugattiObjects = new List<string>();
        public List<NamedValue> largestTextures = new List<NamedValue>(), largestMeshes = new List<NamedValue>(), realTimeLights = new List<NamedValue>();
    }
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var report = new Report
        {
            unityVersion = Application.unityVersion,
            scene = ScenePath,
            productVersion = PlayerSettings.bundleVersion,
            renderPipeline = GraphicsSettings.currentRenderPipeline ? GraphicsSettings.currentRenderPipeline.name : "Built-in",
            qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()],
            developmentBuild = EditorUserBuildSettings.development,
            debugging = EditorUserBuildSettings.allowDebugging,
            webGLThreads = PlayerSettings.WebGL.threadsSupport,
            initialMemoryMB = PlayerSettings.WebGL.initialMemorySize,
            maximumMemoryMB = PlayerSettings.WebGL.maximumMemorySize,
            rootObjects = scene.rootCount
        };
        report.buildScenes.AddRange(EditorBuildSettings.scenes.Select(s => (s.enabled ? "enabled:" : "disabled:") + s.path));
        var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.missingScripts = all.Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        var porsche = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.porscheControllers = porsche.Length;
        report.legacyPlayerCars = UnityEngine.Object.FindObjectsByType<PlayerCar>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        var lessons = UnityEngine.Object.FindObjectsByType<LessonManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var scores = UnityEngine.Object.FindObjectsByType<DrivingScore>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.lessonManagers = lessons.Length; report.drivingScores = scores.Length;
        report.selectionSystems = UnityEngine.Object.FindObjectsByType<ScenarioSelectionSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.emergencyManagers = UnityEngine.Object.FindObjectsByType<EmergencyBrakingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.reverseParkingManagers = UnityEngine.Object.FindObjectsByType<ReverseParkingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.pedestrianManagers = UnityEngine.Object.FindObjectsByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.buttons = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.rigidbodies = UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.audioSources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.particleSystems = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        report.animators = UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.renderers = renderers.Length; report.activeRenderers = renderers.Count(r => r.enabled && r.gameObject.activeInHierarchy);
        var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.lights = lights.Length; report.shadowCastingLights = lights.Count(l => l.isActiveAndEnabled && l.shadows != LightShadows.None);
        report.realTimeLights.AddRange(lights.Where(l => l.isActiveAndEnabled).Select(l => new NamedValue { name = Path(l.transform), detail = l.type + " shadows=" + l.shadows + " mode=" + l.lightmapBakeType }));
        if (porsche.Length == 1)
        {
            var car = porsche[0];
            report.porscheState = $"{Path(car.transform)} active={car.gameObject.activeInHierarchy} enabled={car.enabled} body={car.Body != null} kinematic={(car.Body && car.Body.isKinematic)} wheels={car.wheels.Count(w => w)} pos={car.transform.position} scale={car.transform.localScale}";
            report.cameraState = car.followCamera ? Path(car.followCamera.transform) : "missing";
        }
        report.scoreState = scores.Length == 0 ? "No DrivingScore in active Driving scene" : string.Join(";", scores.Select(s => Path(s.transform)));
        report.lessonState = lessons.Length == 0 ? "No LessonManager in active Driving scene" : string.Join(";", lessons.Select(l => Path(l.transform)));
        report.vehicleObjects.AddRange(all.Where(t => t.name.IndexOf("porsche", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("vehicle", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => Path(t)).Take(100));
        report.bugattiObjects.AddRange(all.Where(t => t.name.IndexOf("bugatti", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => Path(t)));
        var materials = new HashSet<Material>(); var textures = new Dictionary<Texture, string>(); var materialSlots = 0;
        var meshCounts = new Dictionary<Mesh, long>();
        foreach (var renderer in renderers)
        {
            foreach (var material in renderer.sharedMaterials)
            {
                materialSlots++; if (!material || !materials.Add(material)) continue;
                var shader = material.shader; if (!shader) continue;
                for (int p = 0; p < shader.GetPropertyCount(); p++)
                {
                    if (shader.GetPropertyType(p) != UnityEngine.Rendering.ShaderPropertyType.Texture) continue;
                    var texture = material.GetTexture(shader.GetPropertyName(p)); if (texture) textures[texture] = AssetDatabase.GetAssetPath(texture);
                }
            }
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter ? filter.sharedMesh : null;
            if (mesh && renderer.enabled && renderer.gameObject.activeInHierarchy)
            {
                long triangles = mesh.triangles.Length / 3;
                report.sceneMeshTriangles += triangles;
                if (!meshCounts.ContainsKey(mesh)) meshCounts[mesh] = triangles;
            }
        }
        report.materialSlots = materialSlots; report.uniqueMaterials = materials.Count; report.uniqueTextures = textures.Count;
        foreach (var pair in textures)
        {
            var texture = pair.Key; long bytes = (long)texture.width * texture.height * 4;
            report.estimatedTextureRGBABytes += bytes; report.maximumTextureSize = Math.Max(report.maximumTextureSize, Math.Max(texture.width, texture.height));
            report.largestTextures.Add(new NamedValue { name = pair.Value, value = bytes, detail = $"{texture.width}x{texture.height} {texture.GetType().Name}" });
        }
        report.largestTextures = report.largestTextures.OrderByDescending(t => t.value).Take(25).ToList();
        report.largestMeshes = meshCounts.Select(m => new NamedValue { name = AssetDatabase.GetAssetPath(m.Key), value = m.Value }).OrderByDescending(m => m.value).Take(25).ToList();
        Directory.CreateDirectory("Logs/WebGLRelease");
        File.WriteAllText("Logs/WebGLRelease/audit-before.json", JsonUtility.ToJson(report, true));
    }
    static string Path(Transform transform)
    {
        string path = transform.name;
        while (transform.parent) { transform = transform.parent; path = transform.name + "/" + path; }
        return path;
    }
}
#endif
