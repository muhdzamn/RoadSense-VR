#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class EmergencyBrakingScenarioBuilder
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string RootName = "EmergencyBrakingScenario";
    const string LegacyRootName = "Emergency Braking Scenario";
    const string OutputDir = "Logs/EmergencyBraking";
    const string SetupOutput = OutputDir + "/setup-validation.json";
    const string BmwFolder = "Assets/_RoadSense/Models/Vehicles/low-poly-car-bmw-e30-1985-white";
    const string BmwObj = BmwFolder + "/FullBody.obj";
    const string BmwZip = BmwFolder + "/source/FullBody.zip";
    static readonly Vector3 PlayerXZ = new Vector3(35.2337f, 0f, 110.3001f);
    static Vector3 Forward => new Vector3(50f, 0f, -41.961f).normalized;
    static Quaternion Heading => Quaternion.LookRotation(Forward, Vector3.up);

    [Serializable] sealed class SetupReport
    {
        public bool passed;
        public string scene, bmwAsset, backupPath;
        public Vector3 playerPosition, leadPosition;
        public float playerLeadDistance, supportedPathLength;
        public bool exactHierarchy, allReferencesAssigned, playerSupported, leadSupported;
        public bool protectedVehiclePreserved, protectedCameraPreserved, protectedWheelsPreserved;
        public bool cityChildCountPreserved, resultUiConfigured, resetConfigured, brakingZoneConfigured, bmwScaleCorrected, brakeLightsRear;
        public Vector3 redZonePosition, bmwLocalSize;
        public int playerCount, scenarioCount, missingScriptCount, cityChildCountBefore, cityChildCountAfter, roadSupportSegments;
        public List<string> directChildren = new List<string>();
        public List<string> missingScriptPaths = new List<string>();
        public List<string> pathSupport = new List<string>();
        public List<string> failures = new List<string>();
    }

    [MenuItem("Tools/RoadSense/Build Emergency Braking Scenario")]
    public static void Build()
    {
        var scene = RequireDriving();
        EnsureBmwAsset();
        var player = Object.FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        if (!player || !player.IsConfigured) throw new InvalidOperationException("The existing configured Porsche is required.");
        var players = Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (players.Length != 1) throw new InvalidOperationException("Driving must contain exactly one existing Porsche.");
        var city = GameObject.Find("SunshineKeys_City");
        if (!city) throw new InvalidOperationException("Existing city root missing.");
        int cityChildren = city.transform.childCount;
        string backup = BackupScene();

        var playerPosition = SupportedPlayerPosition(player, PlayerXZ + Heading * Vector3.right * FindSupportedLaneOffset());
        var leadPosition = SupportedLeadPosition(playerPosition + Forward * 18f);
        RequireStraightRoad(playerPosition);
        foreach (var name in new[] { RootName, LegacyRootName })
        {
            var old = GameObject.Find(name);
            if (old) Object.DestroyImmediate(old);
        }

        var root = new GameObject(RootName);
        var playerStart = Marker("PlayerSpawn", root.transform, playerPosition, Heading);
        var leadStart = Marker("BMW_StartPoint", root.transform, leadPosition, Heading);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BmwObj);
        if (!prefab) throw new InvalidOperationException("BMW model failed to import: " + BmwObj);
        var bmw = new GameObject("BMW_E30_LeadVehicle");
        bmw.transform.SetParent(root.transform, false);
        bmw.transform.SetPositionAndRotation(leadPosition, Heading);
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        visual.name = "BMW_E30_Visual";
        visual.transform.SetParent(bmw.transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        FitModel(visual, new Vector3(1.75f, 1.42f, 4.35f));
        var leadBody = bmw.AddComponent<Rigidbody>();
        leadBody.mass = 1200f; leadBody.useGravity = false; leadBody.isKinematic = true;
        leadBody.constraints = RigidbodyConstraints.FreezeRotation;
        leadBody.interpolation = RigidbodyInterpolation.Interpolate;
        leadBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var box = bmw.AddComponent<BoxCollider>(); box.center = new Vector3(0, .72f, 0); box.size = new Vector3(1.72f, 1.38f, 4.15f);
        var brakeLights = CreateBrakeLights(bmw.transform);

        var triggerGo = new GameObject("EmergencyBrakeTrigger", typeof(EmergencyBrakeTrigger));
        triggerGo.transform.SetParent(root.transform, false);
        CreateScenarioRoadSupport(triggerGo.transform, playerPosition);
        var brakingZone = CreateBrakingTargetZone(triggerGo.transform, leadPosition + Forward * 20.5f);
        var detectorGo = new GameObject("CollisionDetector", typeof(EmergencyBrakingCollisionDetector));
        detectorGo.transform.SetParent(root.transform, false);
        var managerGo = new GameObject("ScenarioManager", typeof(EmergencyBrakingScenario));
        managerGo.transform.SetParent(root.transform, false);
        var resultUi = new GameObject("ResultUI"); resultUi.transform.SetParent(root.transform, false);
        playerStart.SetSiblingIndex(0); bmw.transform.SetSiblingIndex(1); leadStart.SetSiblingIndex(2);
        triggerGo.transform.SetSiblingIndex(3); detectorGo.transform.SetSiblingIndex(4); managerGo.transform.SetSiblingIndex(5); resultUi.transform.SetSiblingIndex(6);

        var scenario = managerGo.GetComponent<EmergencyBrakingScenario>();
        scenario.player = player; scenario.leadBody = leadBody; scenario.playerStart = playerStart; scenario.leadStart = leadStart;
        scenario.emergencyBrakeTrigger = triggerGo.GetComponent<EmergencyBrakeTrigger>();
        scenario.collisionDetector = detectorGo.GetComponent<EmergencyBrakingCollisionDetector>();
        scenario.resultUiRoot = resultUi.transform; scenario.brakeLights = brakeLights; scenario.brakingZone = brakingZone;
        scenario.brakingZoneSize = new Vector2(2f, 6f); scenario.zoneBoundaryTolerance = .12f; scenario.evaluationDeadlineSeconds = 12f;
        scenario.targetSpeedKmh = 40f; scenario.leadBrakeDelay = 3f; scenario.leadEmergencyDeceleration = 11f;
        scenario.playerStopSpeedKmh = 1f; scenario.stoppedHoldSeconds = .6f; scenario.safeFollowingDistance = 7f;
        scenario.emergencyBrakeTrigger.scenario = scenario; scenario.collisionDetector.scenario = scenario;
        bmw.AddComponent<EmergencyBrakingLeadCollision>().detector = scenario.collisionDetector;
        scenario.EnsureResultUI();

        player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero;
        player.Body.position = playerPosition; player.Body.rotation = Heading;
        player.transform.SetPositionAndRotation(playerPosition, Heading);
        leadBody.gameObject.SetActive(false);
        triggerGo.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save Driving.");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var report = ValidateInternal(); report.backupPath = backup; report.cityChildCountBefore = cityChildren; report.cityChildCountAfter = GameObject.Find("SunshineKeys_City").transform.childCount;
        report.cityChildCountPreserved = report.cityChildCountBefore == report.cityChildCountAfter;
        if (!report.cityChildCountPreserved) report.failures.Add("City root child count changed.");
        report.passed = report.failures.Count == 0 && !SceneManager.GetActiveScene().isDirty;
        WriteJson(SetupOutput, report);
        if (!report.passed) throw new InvalidOperationException("Emergency braking validation failed: " + string.Join("; ", report.failures));
    }

    public static void Validate()
    {
        RequireDriving(); var report = ValidateInternal();
        var city = GameObject.Find("SunshineKeys_City");
        report.cityChildCountBefore = report.cityChildCountAfter = city ? city.transform.childCount : 0;
        report.cityChildCountPreserved = city;
        if (!city) report.failures.Add("Existing city root missing.");
        report.passed = report.failures.Count == 0 && !SceneManager.GetActiveScene().isDirty;
        WriteJson(SetupOutput, report);
        if (!report.passed) throw new InvalidOperationException(string.Join("; ", report.failures));
    }

    static SetupReport ValidateInternal()
    {
        var scene = SceneManager.GetActiveScene();
        var report = new SetupReport { scene = scene.path, bmwAsset = BmwObj };
        var root = GameObject.Find(RootName);
        var players = Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var scenarios = Object.FindObjectsByType<EmergencyBrakingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var player = players.FirstOrDefault(); var scenario = scenarios.FirstOrDefault();
        report.playerCount = players.Length; report.scenarioCount = scenarios.Length;
        report.protectedVehiclePreserved = players.Length == 1 && player && player.GetComponent<Rigidbody>();
        report.protectedCameraPreserved = player && player.followCamera;
        report.protectedWheelsPreserved = player && player.wheels.Length == 4 && player.wheels.All(w => w) && player.wheelVisuals.Length == 4 && player.wheelVisuals.All(w => w);
        if (!root) report.failures.Add("Exact scenario root missing.");
        if (report.playerCount != 1) report.failures.Add("Existing Porsche count changed.");
        if (report.scenarioCount != 1) report.failures.Add("Scenario manager count is not one.");
        if (!report.protectedCameraPreserved || !report.protectedWheelsPreserved) report.failures.Add("Protected Porsche camera/wheels invalid.");
        if (root && scenario)
        {
            report.directChildren = root.transform.Cast<Transform>().Select(t => t.name).ToList();
            string[] expected = { "PlayerSpawn", "BMW_E30_LeadVehicle", "BMW_StartPoint", "EmergencyBrakeTrigger", "CollisionDetector", "ScenarioManager", "ResultUI" };
            report.exactHierarchy = report.directChildren.SequenceEqual(expected);
            report.allReferencesAssigned = scenario.player && scenario.leadBody && scenario.playerStart && scenario.leadStart && scenario.emergencyBrakeTrigger && scenario.collisionDetector && scenario.resultUiRoot && scenario.resultCanvas && scenario.resultText && scenario.brakingZone && scenario.brakeLights.Length == 2 && scenario.brakeLights.All(g => g);
            report.resultUiConfigured = scenario.resultCanvas && scenario.resultText && scenario.resultCanvas.transform.IsChildOf(scenario.resultUiRoot);
            report.resetConfigured = scenario.emergencyBrakeTrigger.scenario == scenario && scenario.collisionDetector.scenario == scenario && scenario.leadBody.GetComponent<EmergencyBrakingLeadCollision>().detector == scenario.collisionDetector;
            var supportRoot = scenario.emergencyBrakeTrigger.transform.Find("ScenarioRoadSupport");
            report.roadSupportSegments = supportRoot ? supportRoot.childCount : 0;
            if (report.roadSupportSegments < 10) report.failures.Add("Scenario road support is incomplete.");
            if (!scenario.player) report.failures.Add("Reference missing: player");
            if (!scenario.leadBody) report.failures.Add("Reference missing: leadBody");
            if (!scenario.playerStart || !scenario.leadStart) report.failures.Add("Reference missing: spawn marker");
            if (!scenario.emergencyBrakeTrigger || !scenario.collisionDetector) report.failures.Add("Reference missing: trigger/detector");
            if (!scenario.resultUiRoot || !scenario.resultCanvas || !scenario.resultText) report.failures.Add("Reference missing: result UI");
            if (scenario.brakeLights.Length != 2 || scenario.brakeLights.Any(g => !g)) report.failures.Add("Reference missing: brake lights");
            if (scenario.leadBody && !scenario.leadBody.GetComponent<EmergencyBrakingLeadCollision>()) report.failures.Add("BMW collision relay missing");
            report.playerPosition = scenario.playerStart.position; report.leadPosition = scenario.leadStart.position;
            report.playerLeadDistance = Vector3.Distance(report.playerPosition, report.leadPosition);
            report.playerSupported = ProbeRoad(report.playerPosition, out var playerSupport);
            report.leadSupported = ProbeRoad(report.leadPosition, out var leadSupport);
            report.pathSupport.Add("Player: " + playerSupport); report.pathSupport.Add("BMW: " + leadSupport);
            report.supportedPathLength = MeasureStraightRoad(report.playerPosition, report.pathSupport);
            var bmwBounds = LocalBounds(scenario.leadBody.transform); report.bmwLocalSize = bmwBounds.size; report.redZonePosition = scenario.brakingZone.position;
            report.bmwScaleCorrected = bmwBounds.size.z >= 4.1f && bmwBounds.size.x >= 1.5f && bmwBounds.size.x <= 1.9f && bmwBounds.size.y >= 1.2f && bmwBounds.size.y <= 1.5f;
            report.brakeLightsRear = scenario.brakeLights.All(light =>
            {
                Vector3 local = scenario.leadBody.transform.InverseTransformPoint(light.transform.position);
                return local.z <= bmwBounds.min.z + .03f && local.y >= bmwBounds.min.y + .35f && local.y <= bmwBounds.max.y + .02f && !light.GetComponent<Light>() && light.transform.localScale.x <= .35f;
            });
            report.brakingZoneConfigured = scenario.brakingZone && scenario.brakingZoneSize == new Vector2(2f, 6f) && scenario.brakingZone.GetComponentsInChildren<Collider>(true).Length == 0 && ProbeRoad(scenario.brakingZone.position, out _);
            if (!report.exactHierarchy) report.failures.Add("Requested direct-child hierarchy mismatch.");
            if (!report.allReferencesAssigned || !report.resultUiConfigured || !report.resetConfigured) report.failures.Add("Scenario references/UI/reset wiring incomplete.");
            if (report.playerLeadDistance < 15f || report.playerLeadDistance > 20f) report.failures.Add("Player/BMW spacing is not 15–20 m.");
            if (!report.playerSupported || !report.leadSupported || report.supportedPathLength < 60f) report.failures.Add("Bridge road support is insufficient.");
            if (!report.brakingZoneConfigured) report.failures.Add("Red braking zone configuration/support invalid.");
            if (!report.bmwScaleCorrected) report.failures.Add("BMW local dimensions/orientation invalid: " + report.bmwLocalSize);
            if (!report.brakeLightsRear) report.failures.Add("BMW rear brake-light placement invalid.");
        }
        report.missingScriptCount = root ? root.GetComponentsInChildren<MonoBehaviour>(true).Count(m => m == null) : 0;
        foreach (var transform in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
            if (transform.GetComponents<MonoBehaviour>().Any(m => m == null))
            {
                string path = transform.name; for (var parent = transform.parent; parent; parent = parent.parent) path = parent.name + "/" + path;
                report.missingScriptPaths.Add(path);
            }
        if (report.missingScriptCount != 0) report.failures.Add("Missing scripts found in scene.");
        report.passed = report.failures.Count == 0 && !scene.isDirty;
        return report;
    }

    static void CreateScenarioRoadSupport(Transform parent, Vector3 start)
    {
        var supportRoot = new GameObject("ScenarioRoadSupport");
        supportRoot.transform.SetParent(parent, false);
        for (float d = 0f; d < 85f; d += 5f)
        {
            if (!TryRoadHit(start + Forward * d, out var roadA, out _) || !TryRoadHit(start + Forward * (d + 5f), out var roadB, out _))
                throw new InvalidOperationException("Cannot derive continuous scenario road support at " + d + " m.");
            Vector3 a = roadA.point + Vector3.up * .04f;
            Vector3 b = roadB.point + Vector3.up * .04f;
            Vector3 direction = b - a;
            var rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            var segment = new GameObject("RoadSupport_" + d.ToString("00"), typeof(BoxCollider));
            segment.transform.SetParent(supportRoot.transform, false);
            segment.transform.SetPositionAndRotation((a + b) * .5f - rotation * Vector3.up * .06f, rotation);
            var collider = segment.GetComponent<BoxCollider>();
            collider.size = new Vector3(3.4f, .12f, direction.magnitude + .12f);
        }
    }
    static float FindSupportedLaneOffset()
    {
        float bestOffset = 0f, bestLength = -1f;
        var lengths = new List<string>();
        foreach (float offset in new[] { 0f, 1f, 1.25f, 1.5f, 1.75f, -1f, 2f, -2f, 3f, -3f, 4f, -4f, -5f, -6f, -7f, 5f })
        {
            var start = PlayerXZ + Heading * Vector3.right * offset;
            float length = MeasureStraightRoad(start, new List<string>());
            int obstacleCount = CountPathObstacles(start, out string firstObstacle);
            lengths.Add(offset + " m: road=" + length + ", obstacles=" + obstacleCount + (obstacleCount > 0 ? " (" + firstObstacle + ")" : ""));
            if (length > bestLength) { bestLength = length; bestOffset = offset; }
            if (length >= 60f && obstacleCount == 0) { Debug.Log("Emergency bridge lane candidates: " + string.Join(", ", lengths)); return offset; }
        }
        throw new InvalidOperationException("No continuously supported bridge lane found. " + string.Join(", ", lengths) + "; best offset " + bestOffset);
    }
    static int CountPathObstacles(Vector3 start, out string firstObstacle)
    {
        var found = new HashSet<string>(); firstObstacle = "";
        for (float d = 2.5f; d <= 90f; d += 2.5f)
        {
            var xz = start + Forward * d;
            if (!TryRoadHit(xz, out var road, out _)) continue;
            var center = road.point + Vector3.up * .8f;
            foreach (var collider in Physics.OverlapBox(center, new Vector3(.72f, .55f, 1.65f), Heading, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!collider || collider.attachedRigidbody) continue;
                if (!collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City")) continue;
                var renderer = collider.GetComponent<Renderer>() ?? collider.GetComponentInChildren<Renderer>();
                string texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "";
                if (texture.StartsWith("FL_Road", StringComparison.OrdinalIgnoreCase)) continue;
                string item = collider.name + " at " + d + "m";
                if (found.Add(item) && found.Count == 1) firstObstacle = item;
            }
        }
        return found.Count;
    }
    static Vector3 SupportedPlayerPosition(BeginnerPorsche player, Vector3 playerXZ)
    {
        if (!TryRoadHit(playerXZ, out var road, out string detail)) throw new InvalidOperationException("Porsche bridge spawn lacks road support: " + detail);
        float lowest = player.wheels.Min(w => w.transform.position.y - w.radius * Mathf.Abs(w.transform.lossyScale.y));
        float clearance = Mathf.Max(.05f, player.transform.position.y - lowest);
        return new Vector3(playerXZ.x, road.point.y + clearance + .015f, playerXZ.z);
    }
    static Vector3 SupportedLeadPosition(Vector3 xz)
    {
        if (!TryRoadHit(xz, out var road, out string detail)) throw new InvalidOperationException("BMW bridge spawn lacks road support: " + detail);
        return new Vector3(xz.x, road.point.y + .03f, xz.z);
    }
    static void RequireStraightRoad(Vector3 start)
    {
        float length = MeasureStraightRoad(start, new List<string>());
        if (length < 60f) throw new InvalidOperationException("Only " + length + " m of supported straight bridge road remains from the proposed spawn.");
    }
    static float MeasureStraightRoad(Vector3 start, List<string> details)
    {
        float last = 0f;
        for (float d = 0f; d <= 90f; d += 5f)
        {
            var p = start + Forward * d;
            if (!ProbeRoad(p, out string support)) break;
            last = d; if (details.Count < 20) details.Add($"{d:0} m: {support}");
        }
        return last;
    }
    static bool ProbeRoad(Vector3 position, out string detail) => TryRoadHit(position, out _, out detail);
    static bool TryRoadHit(Vector3 position, out RaycastHit roadHit, out string detail)
    {
        var origin = new Vector3(position.x, 80f, position.z);
        foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 150f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (hit.normal.y <= .75f) continue;
            if (!hit.collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City")) continue;
            var renderer = hit.collider.GetComponent<Renderer>() ?? hit.collider.GetComponentInChildren<Renderer>();
            string texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "";
            if (!texture.StartsWith("FL_Road", StringComparison.OrdinalIgnoreCase)) continue;
            detail = hit.collider.name + " / " + texture; roadHit = hit; return true;
        }
        detail = "no upward city road hit"; roadHit = default; return false;
    }
    static Transform Marker(string name, Transform parent, Vector3 position, Quaternion rotation)
    { var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(position, rotation); return go.transform; }
    static Transform CreateBrakingTargetZone(Transform parent, Vector3 center)
    {
        const float width = 2f, length = 6f;
        if (!TryRoadHit(center, out var road, out string detail)) throw new InvalidOperationException("Red braking zone lacks road support: " + detail);
        foreach (float side in new[] { -1f, 1f })
        {
            if (!TryRoadHit(center + Heading * Vector3.right * (side * width * .5f), out _, out detail)) throw new InvalidOperationException("Red braking zone extends beyond the road lane at side " + side + ": " + detail + " center=" + center);
            if (!TryRoadHit(center + Forward * (side * length * .5f), out _, out detail)) throw new InvalidOperationException("Red braking zone end at side " + side + " lacks road support: " + detail + " center=" + center);
        }
        var zone = Marker("BrakingTargetZone", parent, road.point + Vector3.up * .012f, Heading);
        const string folder = "Assets/_RoadSense/Materials/EmergencyBraking"; Directory.CreateDirectory(folder); AssetDatabase.Refresh();
        var fill = ZoneMaterial(folder + "/RedTargetFill.mat", new Color(.9f, .025f, .02f, .42f));
        var outline = ZoneMaterial(folder + "/RedTargetOutline.mat", new Color(1f, .035f, .02f, .92f));
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); quad.name = "RedZoneSurface"; quad.transform.SetParent(zone, false); quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); quad.transform.localScale = new Vector3(width, length, 1f); quad.GetComponent<Renderer>().sharedMaterial = fill; Object.DestroyImmediate(quad.GetComponent<Collider>());
        ZoneLine(zone, "ZoneOutlineLeft", new Vector3(-width * .5f, .006f, 0f), new Vector3(.025f, .012f, length), outline);
        ZoneLine(zone, "ZoneOutlineRight", new Vector3(width * .5f, .006f, 0f), new Vector3(.025f, .012f, length), outline);
        ZoneLine(zone, "ZoneOutlineFront", new Vector3(0f, .006f, length * .5f), new Vector3(width, .012f, .025f), outline);
        ZoneLine(zone, "ZoneOutlineRear", new Vector3(0f, .006f, -length * .5f), new Vector3(width, .012f, .025f), outline);
        return zone;
    }
    static void ZoneLine(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale; go.GetComponent<Renderer>().sharedMaterial = material; Object.DestroyImmediate(go.GetComponent<Collider>());
    }
    static Material ZoneMaterial(string path, Color color)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path); if (!material) { material = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(material, path); }
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f); if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f); if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.SetColor("_BaseColor", color); material.renderQueue = 3000; material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); EditorUtility.SetDirty(material); return material;
    }
    static GameObject[] CreateBrakeLights(Transform parent)
    {
        var bounds = LocalBounds(parent);
        const string folder = "Assets/_RoadSense/Materials/EmergencyBraking", path = folder + "/BMW_BrakeLight.mat"; Directory.CreateDirectory(folder); AssetDatabase.Refresh();
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path); if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", new Color(.65f, .012f, .008f)); mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", new Color(1f, .015f, .005f) * .9f); EditorUtility.SetDirty(mat);
        var result = new GameObject[2]; float x = Mathf.Min(.56f, bounds.size.x * .32f), y = Mathf.Clamp(bounds.min.y + .68f, bounds.min.y + .45f, bounds.max.y - .12f), z = bounds.min.z - .012f;
        for (int i = 0; i < 2; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = i == 0 ? "Brake Light Left" : "Brake Light Right";
            go.transform.SetParent(parent, false); go.transform.localPosition = new Vector3(i == 0 ? -x : x, y, z); go.transform.localScale = new Vector3(.32f, .11f, .025f);
            go.GetComponent<Renderer>().sharedMaterial = mat; Object.DestroyImmediate(go.GetComponent<Collider>()); go.SetActive(false); result[i] = go;
        }
        return result;
    }
    static void FitModel(GameObject go, Vector3 target)
    {
        if (!go.transform.parent) throw new InvalidOperationException("BMW visual requires a vehicle parent before fitting.");
        var parent = go.transform.parent; var bounds = LocalBounds(parent); var dims = bounds.size;
        float scale = Mathf.Min(target.x / Mathf.Max(.001f, dims.x), target.y / Mathf.Max(.001f, dims.y), target.z / Mathf.Max(.001f, dims.z));
        go.transform.localScale = Vector3.one * scale;
        bounds = LocalBounds(parent);
        go.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }
    static Bounds LocalBounds(Transform root)
    {
        bool first = true; var bounds = new Bounds();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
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
    static void EnsureBmwAsset()
    {
        if (!File.Exists(BmwObj))
            using (var archive = ZipFile.OpenRead(BmwZip)) { var entry = archive.GetEntry("FullBody.obj") ?? throw new InvalidOperationException("FullBody.obj missing."); entry.ExtractToFile(BmwObj, true); }
        AssetDatabase.ImportAsset(BmwObj, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
    }
    static string BackupScene()
    {
        var folder = OutputDir + "/Backups"; Directory.CreateDirectory(folder);
        var path = folder + "/driving-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".unity";
        File.Copy(ScenePath, path, false); return path;
    }
    static Scene RequireDriving()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath && Application.isBatchMode) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (scene.path != ScenePath || SceneManager.sceneCount != 1) throw new InvalidOperationException("Open Driving alone.");
        if (scene.isDirty) throw new InvalidOperationException("Save or discard unrelated Edit-mode changes before building.");
        return scene;
    }
    static void WriteJson(string path, object data) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, JsonUtility.ToJson(data, true)); }
}
#endif
