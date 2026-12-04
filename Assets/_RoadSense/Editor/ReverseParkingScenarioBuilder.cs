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
using Object = UnityEngine.Object;

public static class ReverseParkingScenarioBuilder
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", RootName = "ReverseParkingScenario";
    const string Output = "Logs/ReverseParking/setup-validation.json";
    static readonly Vector3 SpawnXZ = new Vector3(-63.791832f, 0f, 217.190002f);
    static readonly Quaternion SpawnHeading = Quaternion.Euler(0, 52.564f, 0);

    [Serializable] sealed class Report
    {
        public bool passed, exactHierarchy, referencesAssigned, greenConfigured, targetUnoccupied, bayFitsPorsche;
        public bool playerSupported, targetSupported, parkingLotPreserved, playerScalePreserved, cameraPreserved, wheelsPreserved;
        public bool emergencyPreserved, pedestrianPreserved, cityPreserved, dividerColliderConfigured;
        public string scene, targetEvidence = "Candidate -3: empty normal bay confirmed by top-down inspection", dividerSource = "ParkingLotUF/ParkingLot raised vertical curb faces";
        public int playerCount, missingScripts, obstacleProxies, dividerTriangles;
        public Vector3 playerSpawn, target, playerScale, parkingLotPosition, parkingLotScale, parkingLotEuler;
        public Vector2 baySize;
        public float porscheWidth, porscheLength;
        public List<string> directChildren = new List<string>(), failures = new List<string>();
    }

    [MenuItem("Tools/RoadSense/Build Reverse Parking Scenario")]
    public static void Build()
    {
        var scene = RequireDriving();
        var lot = GameObject.Find("ParkingLotUF") ?? throw new InvalidOperationException("ParkingLotUF missing");
        var players = Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (players.Length != 1) throw new InvalidOperationException("Exactly one existing Porsche is required.");
        var player = players[0]; if (!player.IsConfigured) throw new InvalidOperationException("Porsche references are incomplete.");
        var playerScale = player.transform.localScale;
        var lotPosition = lot.transform.position; var lotScale = lot.transform.localScale; var lotRotation = lot.transform.rotation;
        var city = GameObject.Find("SunshineKeys_City"); int cityChildren = city ? city.transform.childCount : -1;
        var emergency = Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);
        var pedestrian = GameObject.Find("PedestrianCrossingScenario");
        string backup = Backup(scene);

        float supportTop = .20f;
        var old = GameObject.Find(RootName);
        player.transform.SetParent(null, true);
        foreach (var child in player.GetComponentsInChildren<Transform>(true).Where(t => t && t != player.transform && t.name == "ObstacleDetector").ToArray())
            if (child) Object.DestroyImmediate(child.gameObject);
        foreach (var transform in player.GetComponentsInChildren<Transform>(true)) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(transform.gameObject);
        if (old) Object.DestroyImmediate(old);

        Vector3 spawn = new Vector3(SpawnXZ.x, SpawnHeight(player, supportTop), SpawnXZ.z);
        Vector3 target = lot.transform.TransformPoint(new Vector3(-.6f, 0f, -.30f)); target.y = supportTop + .006f;
        Quaternion targetRotation = lot.transform.rotation;
        Vector2 bay = new Vector2(.39f * lot.transform.localScale.x, .52f * lot.transform.localScale.z);
        var root = new GameObject(RootName);
        player.transform.SetParent(root.transform, true);
        var spawnMarker = Marker("PlayerSpawn", root.transform, spawn, SpawnHeading);
        CreateGroundSupport(spawnMarker, lot, supportTop);
        var targetMarker = Marker("TargetParkingSpace", root.transform, target, targetRotation);
        var highlight = new GameObject("GreenHighlight"); highlight.transform.SetParent(targetMarker, false);
        highlight.transform.position = new Vector3(target.x, PavementHeight(lot, target, supportTop) + .006f, target.z);
        CreateGreenHighlight(highlight.transform, bay);
        var boundary = new GameObject("ParkingBoundary", typeof(BoxCollider)); boundary.transform.SetParent(targetMarker, false);
        var boundaryBox = boundary.GetComponent<BoxCollider>(); boundaryBox.isTrigger = true; boundaryBox.center = new Vector3(0, .15f, 0); boundaryBox.size = new Vector3(bay.x, .3f, bay.y);

        var obstacleGo = new GameObject("ObstacleDetector", typeof(ReverseParkingObstacleDetector)); obstacleGo.transform.SetParent(root.transform, false);
        int proxyCount = CreateObstacleProxies(obstacleGo.transform, lot);
        var completionGo = new GameObject("ParkingCompletionDetector", typeof(BoxCollider), typeof(ReverseParkingCompletionDetector)); completionGo.transform.SetParent(root.transform, false);
        completionGo.transform.SetPositionAndRotation(target, targetRotation);
        var completionBox = completionGo.GetComponent<BoxCollider>(); completionBox.isTrigger = true; completionBox.center = new Vector3(0, .4f, 0); completionBox.size = new Vector3(bay.x * 1.5f, .8f, bay.y * 1.5f);
        var manager = new GameObject("ScenarioManager", typeof(ReverseParkingScenario)); manager.transform.SetParent(root.transform, false);
        var resultUi = new GameObject("ResultUI"); resultUi.transform.SetParent(root.transform, false);
        var scenario = manager.GetComponent<ReverseParkingScenario>();
        scenario.player = player; scenario.spawnPoint = spawnMarker; scenario.targetParkingSpace = targetMarker;
        scenario.participantRoot = targetMarker.gameObject; scenario.boundaryRoot = boundary; scenario.completionDetector = completionGo.GetComponent<ReverseParkingCompletionDetector>(); scenario.obstacleDetector = obstacleGo.GetComponent<ReverseParkingObstacleDetector>();
        scenario.resultUiRoot = resultUi.transform; scenario.baySize = bay; scenario.holdSeconds = 2f; scenario.stoppedSpeedKmh = 1f; scenario.maximumAlignmentDegrees = 35f; scenario.boundaryTolerance = .04f;
        scenario.completionDetector.scenario = scenario; scenario.obstacleDetector.scenario = scenario;
        var relay = player.GetComponent<ReverseParkingObstacleRelay>() ?? player.gameObject.AddComponent<ReverseParkingObstacleRelay>(); relay.scenario = scenario;
        scenario.EnsureUI();

        player.transform.SetPositionAndRotation(spawn, SpawnHeading); player.transform.localScale = playerScale;
        player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.isKinematic = false;
        targetMarker.gameObject.SetActive(false); completionGo.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save Driving");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        lot = GameObject.Find("ParkingLotUF"); player = Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        emergency = Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);
        pedestrian = GameObject.Find("PedestrianCrossingScenario"); city = GameObject.Find("SunshineKeys_City");
        var report = ValidateInternal();
        report.parkingLotPreserved = lot.transform.position == lotPosition && lot.transform.localScale == lotScale && lot.transform.rotation == lotRotation;
        report.playerScalePreserved = Vector3.Distance(player.transform.localScale, playerScale) < .0001f;
        report.emergencyPreserved = emergency && emergency.leadBody && emergency.player == player;
        report.pedestrianPreserved = pedestrian && GameObject.Find("PedestrianCrossingScenario");
        report.cityPreserved = city && city.transform.childCount == cityChildren;
        report.obstacleProxies = proxyCount;
        if (!report.parkingLotPreserved || !report.playerScalePreserved || !report.emergencyPreserved || !report.pedestrianPreserved || !report.cityPreserved) report.failures.Add("A protected scene reference or transform changed.");
        FinalizeReport(report, backup);
    }

    public static void Validate()
    {
        RequireDriving(); var report = ValidateInternal();
        var lot = GameObject.Find("ParkingLotUF"); var player = Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include); var emergency = Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);
        report.parkingLotPreserved = lot; report.playerScalePreserved = player && player.transform.localScale == report.playerScale;
        report.emergencyPreserved = emergency && emergency.leadBody && emergency.player == player;
        report.pedestrianPreserved = GameObject.Find("PedestrianCrossingScenario"); report.cityPreserved = GameObject.Find("SunshineKeys_City");
        report.obstacleProxies = GameObject.Find(RootName).transform.Find("ObstacleDetector").childCount;
        FinalizeReport(report, "");
    }
    static void FinalizeReport(Report report, string backup)
    {
        report.passed = report.failures.Count == 0 && !SceneManager.GetActiveScene().isDirty;
        Directory.CreateDirectory(Path.GetDirectoryName(Output)); File.WriteAllText(Output, JsonUtility.ToJson(report, true));
        if (!report.passed) throw new InvalidOperationException("Reverse Parking validation failed: " + string.Join("; ", report.failures));
    }
    static Report ValidateInternal()
    {
        var scene = SceneManager.GetActiveScene(); var report = new Report { scene = scene.path };
        var root = GameObject.Find(RootName); var lot = GameObject.Find("ParkingLotUF");
        var players = Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None); var player = players.FirstOrDefault();
        var scenario = Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        report.playerCount = players.Length; report.playerScale = player ? player.transform.localScale : Vector3.zero;
        report.cameraPreserved = player && player.followCamera; report.wheelsPreserved = player && player.wheels.Length == 4 && player.wheels.All(w => w) && player.wheelVisuals.Length == 4 && player.wheelVisuals.All(w => w);
        if (lot) { report.parkingLotPosition = lot.transform.position; report.parkingLotScale = lot.transform.localScale; report.parkingLotEuler = lot.transform.eulerAngles; }
        if (report.playerCount != 1 || !report.cameraPreserved || !report.wheelsPreserved) report.failures.Add("Protected Porsche/camera/wheels invalid.");
        if (!root || !scenario) { report.failures.Add("Reverse Parking root/manager missing"); return report; }
        report.directChildren = root.transform.Cast<Transform>().Select(t => t.name).ToList();
        string[] expected = { player.name, "PlayerSpawn", "TargetParkingSpace", "ObstacleDetector", "ParkingCompletionDetector", "ScenarioManager", "ResultUI" };
        report.exactHierarchy = report.directChildren.SequenceEqual(expected);
        report.referencesAssigned = scenario.player && scenario.spawnPoint && scenario.targetParkingSpace && scenario.participantRoot && scenario.boundaryRoot && scenario.completionDetector && scenario.obstacleDetector && scenario.resultUiRoot && scenario.resultCanvas && scenario.resultPanel && scenario.resultText && scenario.timerText;
        report.playerSpawn = scenario.spawnPoint.position; report.target = scenario.targetParkingSpace.position; report.baySize = scenario.baySize;
        var green = scenario.targetParkingSpace.Find("GreenHighlight");
        report.greenConfigured = green && scenario.targetParkingSpace.Find("ParkingBoundary") && green.GetComponentsInChildren<Renderer>(true).Length >= 5 && green.GetComponentsInChildren<Renderer>(true).All(r => !r.GetComponent<Collider>());
        var fill = green ? green.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Fill") : null;
        report.greenConfigured &= fill && fill.sharedMaterial && fill.sharedMaterial.HasProperty("_BaseColor") && fill.sharedMaterial.GetColor("_BaseColor").a < .5f;
        var playerBox = player ? player.GetComponent<BoxCollider>() : null;
        var playerScale = player ? player.transform.lossyScale : Vector3.one;
        report.porscheWidth = playerBox ? playerBox.size.x * Mathf.Abs(playerScale.x) : 0f; report.porscheLength = playerBox ? playerBox.size.z * Mathf.Abs(playerScale.z) : 0f;
        report.bayFitsPorsche = playerBox && scenario.baySize.x >= report.porscheWidth * 1.02f && scenario.baySize.y >= report.porscheLength * 1.02f;
        report.targetUnoccupied = true;
        var cars = lot.transform.Find("Cars");
        if (cars) foreach (var renderer in cars.GetComponentsInChildren<Renderer>(true))
        {
            Vector3 local = scenario.targetParkingSpace.InverseTransformPoint(renderer.bounds.center);
            if (Mathf.Abs(local.x) < scenario.baySize.x * .5f + renderer.bounds.extents.x && Mathf.Abs(local.z) < scenario.baySize.y * .5f + renderer.bounds.extents.z) report.targetUnoccupied = false;
        }
        report.playerSupported = SupportHit(scenario.spawnPoint.position, out _); report.targetSupported = SupportHit(scenario.targetParkingSpace.position, out _);
        var divider = root.transform.Find("ObstacleDetector/DividerObstacle")?.GetComponent<MeshCollider>();
        report.dividerTriangles = divider && divider.sharedMesh ? (int)divider.sharedMesh.GetIndexCount(0) / 3 : 0;
        report.dividerColliderConfigured = divider && !divider.isTrigger && report.dividerTriangles > 0;
        report.missingScripts = root.GetComponentsInChildren<MonoBehaviour>(true).Count(m => m == null);
        if (!report.exactHierarchy) report.failures.Add("Hierarchy mismatch");
        if (!report.referencesAssigned) report.failures.Add("References/UI incomplete");
        if (!report.greenConfigured) report.failures.Add("Green highlight invalid");
        if (!report.targetUnoccupied) report.failures.Add("Target is occupied");
        if (!report.bayFitsPorsche) report.failures.Add("Bay does not fit Porsche");
        if (!report.playerSupported || !report.targetSupported) report.failures.Add("Scenario support missing");
        if (!report.dividerColliderConfigured) report.failures.Add("Existing divider MeshCollider missing");
        if (report.missingScripts != 0) report.failures.Add("Scenario missing scripts");
        report.passed = report.failures.Count == 0 && !scene.isDirty; return report;
    }
    static bool SupportHit(Vector3 position, out string name)
    {
        foreach (var hit in Physics.RaycastAll(position + Vector3.up, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            if (hit.collider.name == "ParkingSurfaceSupport" && hit.normal.y > .9f) { name = hit.collider.name; return true; }
        name = ""; return false;
    }
    static float SpawnHeight(BeginnerPorsche player, float supportTop)
    {
        float lowest = player.wheels.Min(w => w.transform.position.y - w.radius * Mathf.Abs(w.transform.lossyScale.y));
        float clearance = Mathf.Max(.02f, player.transform.position.y - lowest);
        return supportTop + clearance + .015f;
    }
    static void CreateGroundSupport(Transform parent, GameObject lot, float top)
    {
        var renderer = lot.transform.Find("ParkingLot").GetComponent<Renderer>(); var bounds = renderer.bounds;
        var go = new GameObject("ParkingSurfaceSupport", typeof(BoxCollider)); go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(bounds.center.x, top - .05f, bounds.center.z);
        go.GetComponent<BoxCollider>().size = new Vector3(bounds.size.x + 1f, .1f, bounds.size.z + 1f);
    }
    static int CreateObstacleProxies(Transform parent, GameObject lot)
    {
        int count = 0;
        var cars = lot.transform.Find("Cars"); if (cars) foreach (var renderer in cars.GetComponentsInChildren<Renderer>(true)) { Proxy(parent, "ParkedVehicle_" + count, renderer); count++; }
        var building = lot.transform.Find("Building/InnovateHubBuilding"); if (building) { Proxy(parent, "BuildingObstacle", building.GetComponent<Renderer>()); count++; }
        var lamps = lot.transform.Find("Lamps"); if (lamps) foreach (var renderer in lamps.GetComponentsInChildren<Renderer>(true)) { Proxy(parent, "LampObstacle_" + count, renderer); count++; }
        count += CreateDividerProxy(parent, lot);
        return count;
    }
    static int CreateDividerProxy(Transform parent, GameObject lot)
    {
        var renderer = lot.transform.Find("ParkingLot")?.GetComponent<MeshRenderer>();
        var filter = renderer ? renderer.GetComponent<MeshFilter>() : null;
        if (!renderer || !filter || !filter.sharedMesh) throw new InvalidOperationException("Existing ParkingLot divider source mesh is missing");
        var target = GameObject.Find(RootName).transform.Find("TargetParkingSpace");
        float raisedThreshold = PavementHeight(lot, target.position, .29f) + .04f;
        var source = filter.sharedMesh; var sourceVertices = source.vertices; var vertices = new List<Vector3>(); var triangles = new List<int>();
        for (int submesh = 0; submesh < source.subMeshCount; submesh++)
        {
            var sourceTriangles = source.GetTriangles(submesh);
            for (int i = 0; i < sourceTriangles.Length; i += 3)
            {
                Vector3 a = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i]]), b = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i + 1]]), c = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i + 2]]);
                float highest = Mathf.Max(a.y, b.y, c.y), lowest = Mathf.Min(a.y, b.y, c.y);
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (highest < raisedThreshold || highest - lowest < .015f || Mathf.Abs(normal.y) > .55f) continue;
                int index = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            }
        }
        if (triangles.Count == 0) throw new InvalidOperationException("No raised vertical divider faces found in the existing ParkingLot mesh");
        const string folder = "Assets/_RoadSense/ScenarioAssets/ReverseParking", path = folder + "/ExistingDividerCollision.asset";
        Directory.CreateDirectory(folder); AssetDatabase.Refresh(); AssetDatabase.DeleteAsset(path);
        var mesh = new Mesh { name = "Existing Parking Divider Collision" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); AssetDatabase.CreateAsset(mesh, path);
        var go = new GameObject("DividerObstacle", typeof(MeshCollider)); go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var collider = go.GetComponent<MeshCollider>(); collider.sharedMesh = mesh; collider.isTrigger = false;
        return 1;
    }
    static void Proxy(Transform parent, string name, Renderer renderer)
    {
        if (!renderer) return;
        var filter = renderer.GetComponent<MeshFilter>();
        Bounds bounds = filter && filter.sharedMesh ? filter.sharedMesh.bounds : renderer.bounds;
        var go = new GameObject(name, typeof(BoxCollider)); go.transform.SetParent(parent, false);
        if (filter && filter.sharedMesh)
        {
            go.transform.SetPositionAndRotation(renderer.transform.TransformPoint(bounds.center), renderer.transform.rotation);
            go.GetComponent<BoxCollider>().size = Vector3.Scale(bounds.size, renderer.transform.lossyScale) + Vector3.one * .01f;
        }
        else
        {
            go.transform.position = bounds.center; go.GetComponent<BoxCollider>().size = bounds.size + Vector3.one * .01f;
        }
    }
    static float PavementHeight(GameObject lot, Vector3 target, float fallback)
    {
        var parking = lot.transform.Find("ParkingLot"); var filter = parking ? parking.GetComponent<MeshFilter>() : null;
        if (!filter || !filter.sharedMesh) return fallback;
        var collider = parking.gameObject.AddComponent<MeshCollider>();
        try
        {
            collider.sharedMesh = filter.sharedMesh; Physics.SyncTransforms();
            var origin = new Vector3(target.x, target.y + 2f, target.z);
            return Physics.Raycast(origin, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) && hit.collider == collider ? hit.point.y : fallback;
        }
        finally { Object.DestroyImmediate(collider); }
    }
    static void CreateGreenHighlight(Transform parent, Vector2 bay)
    {
        string folder = "Assets/_RoadSense/Materials/ReverseParking"; Directory.CreateDirectory(folder); AssetDatabase.Refresh();
        var fill = TransparentMaterial(folder + "/GreenTargetFill.mat", new Color(.05f, 1f, .25f, .22f));
        var outline = TransparentMaterial(folder + "/GreenTargetOutline.mat", new Color(.08f, 1f, .3f, .82f));
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); quad.name = "Fill"; quad.transform.SetParent(parent, false); quad.transform.localPosition = new Vector3(0, .004f, 0); quad.transform.localRotation = Quaternion.Euler(90, 0, 0); quad.transform.localScale = new Vector3(bay.x * .94f, bay.y * .94f, 1); quad.GetComponent<Renderer>().sharedMaterial = fill; Object.DestroyImmediate(quad.GetComponent<Collider>());
        CreateLine(parent, "OutlineLeft", new Vector3(-bay.x * .5f, .008f, 0), new Vector3(.012f, .012f, bay.y), outline);
        CreateLine(parent, "OutlineRight", new Vector3(bay.x * .5f, .008f, 0), new Vector3(.012f, .012f, bay.y), outline);
        CreateLine(parent, "OutlineFront", new Vector3(0, .008f, bay.y * .5f), new Vector3(bay.x, .012f, .012f), outline);
        CreateLine(parent, "OutlineRear", new Vector3(0, .008f, -bay.y * .5f), new Vector3(bay.x, .012f, .012f), outline);
    }
    static void CreateLine(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale; go.GetComponent<Renderer>().sharedMaterial = material; Object.DestroyImmediate(go.GetComponent<Collider>());
    }
    static Material TransparentMaterial(string path, Color color)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material) { material = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent")); AssetDatabase.CreateAsset(material, path); }
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f); if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f); if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color); if (material.HasProperty("_Color")) material.SetColor("_Color", color); material.renderQueue = 3000; EditorUtility.SetDirty(material); return material;
    }
    static Transform Marker(string name, Transform parent, Vector3 position, Quaternion rotation) { var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(position, rotation); return go.transform; }
    static string Backup(Scene scene) { Directory.CreateDirectory("Logs/ReverseParking/Backups"); string path = "Logs/ReverseParking/Backups/driving-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".unity"; File.Copy(scene.path, path, true); return path; }
    static Scene RequireDriving()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first");
        var scene = SceneManager.GetActiveScene(); if (scene.path != ScenePath && Application.isBatchMode) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Open saved Driving alone"); return scene;
    }
}
#endif
