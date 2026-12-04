#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class PedestrianCrossingScenarioBuilder
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string RootName = "Pedestrian Crossing Scenario";
    const string NathanPath = "Assets/_RoadSense/Models/Characters/nathan-animated-003-walking-3d-man/source/rp_nathan_animated_003_walking.fbx";
    const string ControllerPath = "Assets/_RoadSense/Animations/NathanPedestrian.controller";
    const string MaterialPath = "Assets/_RoadSense/Materials/PedestrianCrossing/ZebraWhite.mat";
    const string OutputDir = "Logs/PedestrianCrossing";
    static readonly Vector3 PlayerPosition = new Vector3(27.57368f, .9736337f, 116.7301f);
    static readonly Vector3 ExistingLeadPosition = new Vector3(45f, 2.05f, 100f);
    static Vector3 Travel => Vector3.ProjectOnPlane(ExistingLeadPosition - PlayerPosition, Vector3.up).normalized;
    static Vector3 Right => Vector3.Cross(Vector3.up, Travel).normalized;
    static Quaternion TravelRotation => Quaternion.LookRotation(Travel, Vector3.up);

    [Serializable] sealed class SetupReport
    {
        public bool passed; public string scene, nathanAsset, animationClip; public Vector3 playerPosition, crossingCenter, pedestrianStart, pedestrianEnd;
        public float crossingDistance, crossingAngle, pedestrianHeight; public bool playerPreserved, cameraPreserved, referencesAssigned, walkAnimationConfigured, roadSupported, cleanScene;
        public int stripeCount, scenarioCount, missingScripts; public List<string> failures = new List<string>();
    }

    [MenuItem("Tools/RoadSense/Build Pedestrian Crossing Scenario")]
    public static void Build()
    {
        var scene = RequireDriving();
        var player = Object.FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        if (!player || !player.IsConfigured) throw new InvalidOperationException("Existing configured Porsche Player is required.");
        var preservedCamera = player.followCamera;
        string backupFolder = "Assets/_RoadSense/Scenes/Backups"; Directory.CreateDirectory(backupFolder);
        string backup = $"{backupFolder}/driving_before_pedestrian_crossing_{DateTime.Now:yyyyMMdd_HHmmss}.unity";
        if (!AssetDatabase.CopyAsset(ScenePath, backup)) throw new IOException("Could not back up driving scene.");

        var old = GameObject.Find(RootName); if (old) Object.DestroyImmediate(old);
        Directory.CreateDirectory("Assets/_RoadSense/Animations");
        Directory.CreateDirectory("Assets/_RoadSense/Materials/PedestrianCrossing");
        Directory.CreateDirectory(OutputDir); AssetDatabase.Refresh();

        var clip = ConfigureNathanAnimation();
        var controller = CreateController(clip);
        var root = new GameObject(RootName);
        var participant = new GameObject("Pedestrian Scenario Participants"); participant.transform.SetParent(root.transform, false);
        Vector3 center = FindCrossingCenter();
        Vector3 start = center - Right * 3.2f + Vector3.up * .01f;
        Vector3 end = center + Right * 3.2f + Vector3.up * .01f;
        center = Ground(center, "crossing center") + Vector3.up * .035f;

        var playerStart = Marker("Porsche Start", root.transform, PlayerPosition, TravelRotation);
        var crossing = Marker("Crossing Center", root.transform, center, TravelRotation);
        var stopLine = Marker("Safe Stop Line", root.transform, center - Travel * 3.2f, TravelRotation);
        var pedStart = Marker("Nathan Start", root.transform, start, Quaternion.LookRotation(end - start, Vector3.up));
        var pedEnd = Marker("Nathan Destination", root.transform, end, pedStart.rotation);

        var material = GetWhiteMaterial();
        for (int i = -5; i <= 5; i++)
        {
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube); stripe.name = $"Zebra Stripe {i + 6:00}"; stripe.transform.SetParent(participant.transform, false);
            stripe.transform.SetPositionAndRotation(center + Travel * (i * .55f), TravelRotation); stripe.transform.localScale = new Vector3(6.2f, .035f, .32f);
            stripe.GetComponent<Renderer>().sharedMaterial = material; Object.DestroyImmediate(stripe.GetComponent<Collider>());
        }

        var nathanAsset = AssetDatabase.LoadAssetAtPath<GameObject>(NathanPath);
        if (!nathanAsset) throw new InvalidOperationException("Nathan FBX is missing: " + NathanPath);
        var pedRoot = new GameObject("Nathan Pedestrian", typeof(Rigidbody), typeof(CapsuleCollider), typeof(PedestrianCrossingCollisionRelay));
        pedRoot.transform.SetParent(participant.transform, false); pedRoot.transform.SetPositionAndRotation(start, pedStart.rotation);
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(nathanAsset, scene); visual.name = "Nathan Animated Visual"; visual.transform.SetParent(pedRoot.transform, false); visual.transform.localPosition = Vector3.zero; visual.transform.localRotation = Quaternion.identity;
        float fittedHeight = FitHumanVisual(visual, 1.8f);
        var animator = visual.GetComponent<Animator>() ?? visual.AddComponent<Animator>(); animator.runtimeAnimatorController = controller; animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var body = pedRoot.GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false; body.interpolation = RigidbodyInterpolation.Interpolate; body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var capsule = pedRoot.GetComponent<CapsuleCollider>(); capsule.height = 1.75f; capsule.radius = .3f; capsule.center = new Vector3(0, .875f, 0);

        var approachGo = new GameObject("Approach Trigger", typeof(BoxCollider), typeof(PedestrianCrossingApproachTrigger)); approachGo.transform.SetParent(participant.transform, false); approachGo.transform.SetPositionAndRotation(center - Travel * 10f + Vector3.up * 1.5f, TravelRotation);
        var approach = approachGo.GetComponent<BoxCollider>(); approach.isTrigger = true; approach.size = new Vector3(6f, 3f, 7f);
        var conflictGo = new GameObject("Pedestrian Conflict Zone", typeof(BoxCollider), typeof(PedestrianCrossingConflictZone)); conflictGo.transform.SetParent(participant.transform, false); conflictGo.transform.SetPositionAndRotation(center + Vector3.up * 1.5f, TravelRotation);
        var conflict = conflictGo.GetComponent<BoxCollider>(); conflict.isTrigger = true; conflict.size = new Vector3(8.5f, 3f, 3.4f);

        var scenario = root.AddComponent<PedestrianCrossingScenario>(); scenario.player = player; scenario.playerStart = playerStart; scenario.crossingCenter = crossing; scenario.stopLine = stopLine; scenario.pedestrianStart = pedStart; scenario.pedestrianEnd = pedEnd; scenario.pedestrianBody = body; scenario.pedestrianAnimator = animator; scenario.approachTrigger = approach; scenario.conflictZone = conflict; scenario.participantRoot = participant;
        approachGo.GetComponent<PedestrianCrossingApproachTrigger>().scenario = scenario; conflictGo.GetComponent<PedestrianCrossingConflictZone>().scenario = scenario; pedRoot.GetComponent<PedestrianCrossingCollisionRelay>().scenario = scenario;

        player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.position = PlayerPosition; player.Body.rotation = TravelRotation; player.transform.SetPositionAndRotation(PlayerPosition, TravelRotation);
        if (preservedCamera) { Vector3 p = PlayerPosition - Travel * 8f + Vector3.up * 4f; preservedCamera.transform.SetPositionAndRotation(p, Quaternion.LookRotation(center + Vector3.up - p)); }
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save driving scene.");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var report = ValidateInternal(fittedHeight, clip.name); WriteReport(report); Capture();
        if (!report.passed) throw new InvalidOperationException("Pedestrian Crossing validation failed: " + string.Join("; ", report.failures));
    }

    public static void Validate() { RequireDriving(); var report = ValidateInternal(1.8f, FindWalkClip()?.name ?? ""); WriteReport(report); if (!report.passed) throw new InvalidOperationException(string.Join("; ", report.failures)); }

    public static void Capture()
    {
        RequireDriving(); Directory.CreateDirectory(OutputDir); var scenario = Object.FindFirstObjectByType<PedestrianCrossingScenario>(FindObjectsInactive.Include); if (!scenario) return;
        var go = new GameObject("Pedestrian Crossing Review Camera", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave;
        try { var cam = go.GetComponent<Camera>(); var center = scenario.crossingCenter.position; cam.transform.position = center - Travel * 17f + Right * 13f + Vector3.up * 10f; cam.transform.rotation = Quaternion.LookRotation(center + Vector3.up - cam.transform.position); cam.fieldOfView = 55f; var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); File.WriteAllBytes(OutputDir + "/review.png", tex.EncodeToPNG()); Object.DestroyImmediate(tex); RenderTexture.active = null; rt.Release(); Object.DestroyImmediate(rt); }
        finally { Object.DestroyImmediate(go); }
    }

    static AnimationClip ConfigureNathanAnimation()
    {
        var importer = AssetImporter.GetAtPath(NathanPath) as ModelImporter ?? throw new InvalidOperationException("Nathan ModelImporter unavailable.");
        if (!importer.importAnimation) { importer.importAnimation = true; importer.SaveAndReimport(); }
        var defaults = importer.defaultClipAnimations;
        if (defaults == null || defaults.Length == 0) throw new InvalidOperationException("Nathan FBX contains no animation take.");
        var clips = defaults; bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
        if (!changed) clips = importer.clipAnimations;
        for (int i = 0; i < clips.Length; i++) { clips[i].loopTime = true; clips[i].loopPose = true; }
        importer.clipAnimations = clips; importer.animationType = ModelImporterAnimationType.Human; importer.SaveAndReimport();
        return FindWalkClip() ?? throw new InvalidOperationException("Nathan imported no usable walking AnimationClip.");
    }

    static AnimationClip FindWalkClip() => AssetDatabase.LoadAllAssetsAtPath(NathanPath).OfType<AnimationClip>().FirstOrDefault(c => c && !c.name.StartsWith("__preview__") && c.length > .05f);
    static AnimatorController CreateController(AnimationClip clip)
    {
        AssetDatabase.DeleteAsset(ControllerPath); var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath); var state = controller.layers[0].stateMachine.AddState("Walk"); state.motion = clip; controller.layers[0].stateMachine.defaultState = state; EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets(); return controller;
    }

    static Vector3 FindCrossingCenter()
    {
        for (float distance = 20f; distance <= 36f; distance += 2f)
        {
            Vector3 candidate = PlayerPosition + Travel * distance;
            try { return Ground(candidate, "candidate"); } catch (InvalidOperationException) { }
        }
        throw new InvalidOperationException("No supported straight-road crossing location found 20-36 m ahead of the Porsche.");
    }

    static Vector3 Ground(Vector3 p, string label)
    {
        foreach (var h in Physics.RaycastAll(p + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (h.normal.y < .75f) continue;
            bool city = h.collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City");
            if (city) return h.point;
        }
        throw new InvalidOperationException(label + " has no upward SunshineKeys_City support.");
    }

    static float FitHumanVisual(GameObject visual, float desired)
    {
        var rs = visual.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) throw new InvalidOperationException("Nathan has no renderers."); var b = rs[0].bounds; foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds); float scale = desired / Mathf.Max(.001f, b.size.y); visual.transform.localScale *= scale;
        b = rs[0].bounds; foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds); visual.transform.position += visual.transform.position - new Vector3(b.center.x, b.min.y, b.center.z); return b.size.y;
    }
    static Transform Marker(string name, Transform parent, Vector3 p, Quaternion q) { var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(p, q); return go.transform; }
    static Material GetWhiteMaterial() { var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath); if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Zebra White" }; AssetDatabase.CreateAsset(m, MaterialPath); } m.color = Color.white; EditorUtility.SetDirty(m); return m; }

    static SetupReport ValidateInternal(float fittedHeight, string clipName)
    {
        var scene = SceneManager.GetActiveScene(); var report = new SetupReport { scene = scene.path, nathanAsset = NathanPath, animationClip = clipName, pedestrianHeight = fittedHeight };
        var scenarios = Object.FindObjectsByType<PedestrianCrossingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None); report.scenarioCount = scenarios.Length; var s = scenarios.FirstOrDefault(); var player = Object.FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        report.playerPreserved = player && player.IsConfigured; report.cameraPreserved = player && player.followCamera; report.referencesAssigned = s && s.player && s.playerStart && s.crossingCenter && s.stopLine && s.pedestrianStart && s.pedestrianEnd && s.pedestrianBody && s.pedestrianAnimator && s.approachTrigger && s.conflictZone && s.participantRoot;
        if (s) { report.playerPosition = s.playerStart.position; report.crossingCenter = s.crossingCenter.position; report.pedestrianStart = s.pedestrianStart.position; report.pedestrianEnd = s.pedestrianEnd.position; report.crossingDistance = Vector3.Distance(s.playerStart.position, s.crossingCenter.position); report.crossingAngle = Vector3.Angle(s.crossingCenter.forward, s.pedestrianEnd.position - s.pedestrianStart.position); report.stripeCount = s.participantRoot.transform.Cast<Transform>().Count(t => t.name.StartsWith("Zebra Stripe")); report.walkAnimationConfigured = s.pedestrianAnimator.runtimeAnimatorController && !s.pedestrianAnimator.applyRootMotion && FindWalkClip(); try { Ground(s.crossingCenter.position, "crossing"); report.roadSupported = true; } catch { report.roadSupported = false; } }
        report.missingScripts = scene.GetRootGameObjects().Sum(go => go.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject))); report.cleanScene = !scene.isDirty;
        if (report.scenarioCount != 1) report.failures.Add("Exactly one pedestrian scenario is required"); if (!report.playerPreserved) report.failures.Add("Porsche configuration was not preserved"); if (!report.cameraPreserved) report.failures.Add("Porsche camera was not preserved"); if (!report.referencesAssigned) report.failures.Add("Scenario references are incomplete"); if (!report.walkAnimationConfigured) report.failures.Add("Nathan walk animation is not configured"); if (!report.roadSupported) report.failures.Add("Crossing or endpoints lack road support"); if (report.stripeCount != 11) report.failures.Add("Expected 11 zebra stripes"); if (report.crossingDistance < 20f || report.crossingDistance > 38f) report.failures.Add("Crossing approach distance is unsafe"); if (Mathf.Abs(report.crossingAngle - 90f) > 3f) report.failures.Add("Nathan path is not perpendicular to the road"); if (report.missingScripts != 0) report.failures.Add("Scene contains missing scripts"); if (!report.cleanScene) report.failures.Add("Saved scene is dirty"); report.passed = report.failures.Count == 0; return report;
    }
    static void WriteReport(SetupReport report) { Directory.CreateDirectory(OutputDir); File.WriteAllText(OutputDir + "/setup-validation.json", JsonUtility.ToJson(report, true)); }
    static Scene RequireDriving() { if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode first."); var scene = SceneManager.GetActiveScene(); if (scene.path != ScenePath && Application.isBatchMode) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Open saved driving scene alone."); return scene; }
}
#endif
