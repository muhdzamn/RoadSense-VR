#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DrivingPorscheRepair
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/DrivingPorsche/repair-validation.json";
    static readonly Vector3 RoadSpawn = new Vector3(-49.531f, .694f, 205.712f);
    static readonly Quaternion RoadHeading = Quaternion.Euler(0f, 50f, 0f);
    static readonly string[] Names = { "FL", "FR", "RL", "RR" };
    static readonly Vector3[] Centers = {
        new Vector3(-.7250617f,.3475015f,1.2014425f), new Vector3(.7250913f,.3475015f,1.2014425f),
        new Vector3(-.7210678f,.347495f,-1.2506215f), new Vector3(.7211305f,.347495f,-1.2506215f)
    };

    [Serializable] sealed class Report
    {
        public bool passed; public int porscheCount, wheelCount, visualCount, groundedSupportProbes, missingScripts;
        public Vector3 rootPosition, rootScale, bodyLocalPosition; public Quaternion rootRotation;
        public bool controllerEnabled, rigidbodyDynamic, cameraPreserved, referencesComplete, hierarchyAligned, roadSupported, sceneClean;
        public List<string> failures = new();
    }

    public static void Repair()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (scene.isDirty) throw new InvalidOperationException("Driving must be saved before Porsche repair.");
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include);
        if (cars.Length != 1) throw new InvalidOperationException("Expected exactly one Porsche Player; found " + cars.Length);
        var car = cars[0]; var root = car.transform; var camera = car.followCamera;
        if (!camera) throw new InvalidOperationException("Existing Porsche camera is missing.");

        Directory.CreateDirectory("Assets/_RoadSense/Scenes/Backups");
        AssetDatabase.CopyAsset(ScenePath, $"Assets/_RoadSense/Scenes/Backups/driving_before_porsche_repair_{DateTime.Now:yyyyMMdd_HHmmss}.unity");

        root.localScale = Vector3.one;
        root.SetPositionAndRotation(RoadSpawn, RoadHeading);
        var bodyVisual = root.Find("Body") ?? throw new InvalidOperationException("Porsche Body visual missing.");
        bodyVisual.localPosition = Vector3.zero; bodyVisual.localRotation = Quaternion.identity; bodyVisual.localScale = Vector3.one;

        for (int i = 0; i < 4; i++)
        {
            var visual = root.Find(Names[i]) ?? throw new InvalidOperationException("Visual wheel missing: " + Names[i]);
            var wheelObject = root.Find("WheelCollider " + Names[i]) ?? throw new InvalidOperationException("WheelCollider missing: " + Names[i]);
            visual.localPosition = Centers[i]; visual.localRotation = Quaternion.identity; visual.localScale = Vector3.one;
            wheelObject.localPosition = Centers[i] + Vector3.up * .1f; wheelObject.localRotation = Quaternion.identity; wheelObject.localScale = Vector3.one;
            var wheel = wheelObject.GetComponent<WheelCollider>();
            wheel.radius = i < 2 ? .3483535f : .348137f; wheel.suspensionDistance = .2f; wheel.mass = 25f; wheel.forceAppPointDistance = .1f;
            var spring = wheel.suspensionSpring; spring.spring = 35000f; spring.damper = 4500f; spring.targetPosition = .5f; wheel.suspensionSpring = spring;
            var sideways = wheel.sidewaysFriction; sideways.stiffness = 1.4f; wheel.sidewaysFriction = sideways;
            car.wheels[i] = wheel; car.wheelVisuals[i] = visual;
        }

        var cabin = root.Find("Cabin collider");
        if (cabin) { cabin.localPosition = Vector3.zero; cabin.localRotation = Quaternion.identity; cabin.localScale = Vector3.one; }
        var bodyCollider = root.GetComponent<BoxCollider>(); bodyCollider.center = new Vector3(0,.49f,-.04f); bodyCollider.size = new Vector3(1.78f,.65f,4.35f); bodyCollider.enabled = true;
        var rb = car.Body; rb.isKinematic = false; rb.useGravity = true; rb.mass = 1450f; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; rb.constraints = RigidbodyConstraints.None;
        car.enabled = true; car.followCamera = camera;
        var cameraPosition = RoadSpawn + RoadHeading * new Vector3(0,3,-7); camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(RoadSpawn + Vector3.up - cameraPosition)); camera.enabled = true;
        Physics.SyncTransforms();

        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save repaired Porsche.");
        scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Validate(scene);
    }

    static void Validate(Scene scene)
    {
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include); var report = new Report { porscheCount = cars.Length, sceneClean = !scene.isDirty };
        if (cars.Length == 1)
        {
            var car = cars[0]; var root = car.transform; report.rootPosition = root.position; report.rootRotation = root.rotation; report.rootScale = root.localScale; report.controllerEnabled = car.enabled; report.rigidbodyDynamic = car.Body && !car.Body.isKinematic; report.cameraPreserved = car.followCamera;
            report.wheelCount = car.wheels?.Count(w => w) ?? 0; report.visualCount = car.wheelVisuals?.Count(w => w) ?? 0; report.referencesComplete = car.IsConfigured && report.wheelCount == 4 && report.visualCount == 4;
            var body = root.Find("Body"); report.bodyLocalPosition = body ? body.localPosition : new Vector3(999,999,999);
            report.hierarchyAligned = body && body.localPosition.sqrMagnitude < .000001f && Vector3.Distance(root.localScale,Vector3.one)<.0001f;
            for(int i=0;i<4&&report.hierarchyAligned;i++) report.hierarchyAligned &= Vector3.Distance(car.wheelVisuals[i].localPosition,Centers[i])<.002f && Vector3.Distance(car.wheels[i].transform.localPosition,Centers[i]+Vector3.up*.1f)<.002f;
            Physics.SyncTransforms(); foreach(var wheel in car.wheels) if(Physics.Raycast(wheel.transform.position+Vector3.up*2,Vector3.down,out var hit,5f,~0,QueryTriggerInteraction.Ignore)&&hit.normal.y>.6f)report.groundedSupportProbes++;
            report.roadSupported = report.groundedSupportProbes == 4;
        }
        report.missingScripts = scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        if(report.porscheCount!=1)report.failures.Add("Porsche count");if(!report.controllerEnabled||!report.rigidbodyDynamic||!report.cameraPreserved)report.failures.Add("controller/body/camera");if(!report.referencesComplete)report.failures.Add("wheel references");if(!report.hierarchyAligned)report.failures.Add("visual/physics hierarchy remains offset");if(!report.roadSupported)report.failures.Add("spawn lacks road support");if(report.missingScripts!=0)report.failures.Add("missing scripts");if(!report.sceneClean)report.failures.Add("scene dirty");report.passed=report.failures.Count==0;
        Directory.CreateDirectory("Logs/DrivingPorsche");File.WriteAllText(Output,JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
    }
}
#endif
