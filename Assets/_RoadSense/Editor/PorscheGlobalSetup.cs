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

public static class PorscheGlobalSetup
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string ReportPath = "Logs/DrivingPorsche/setup-validation.json";
    [Serializable] sealed class Report
    {
        public string scene, status;
        public bool passed, singlePorsche, controllerConfigured, originalCameraPreserved, singleAudioListener, firstPersonMount, thirdPersonMount, referencesAssigned, sceneClean;
        public string firstPersonLocal, thirdPersonLocal;
        public List<string> errors = new List<string>();
    }

    public static void Build()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var car = FindCar();
        var first = EnsurePoint(car.transform, "FirstPersonCameraPoint", new Vector3(-.36f, 1.06f, -.35f));
        var third = EnsurePoint(car.transform, "ThirdPersonCameraPoint", new Vector3(0f, 3.2f, -7.6f));
        car.firstPersonCameraPoint = first; car.thirdPersonCameraPoint = third;
        EditorUtility.SetDirty(car); EditorUtility.SetDirty(first); EditorUtility.SetDirty(third);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save Driving scene");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Validate(false);
    }

    public static void Validate() { EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Validate(true); }

    static void Validate(bool exit)
    {
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var car = cars.FirstOrDefault();
        var cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(l => l.isActiveAndEnabled).ToArray();
        var report = new Report
        {
            scene = ScenePath, singlePorsche = cars.Length == 1,
            controllerConfigured = car && car.IsConfigured,
            originalCameraPreserved = car && car.followCamera && car.followCamera.name == "Main Camera",
            singleAudioListener = listeners.Length <= 1,
            firstPersonMount = car && car.firstPersonCameraPoint && car.firstPersonCameraPoint.parent == car.transform && car.firstPersonCameraPoint.name == "FirstPersonCameraPoint" && Vector3.Distance(car.firstPersonCameraPoint.localPosition, new Vector3(-.36f, 1.06f, -.35f)) < .001f,
            thirdPersonMount = car && car.thirdPersonCameraPoint && car.thirdPersonCameraPoint.parent == car.transform && car.thirdPersonCameraPoint.name == "ThirdPersonCameraPoint" && Vector3.Distance(car.thirdPersonCameraPoint.localPosition, new Vector3(0f, 3.2f, -7.6f)) < .001f,
            referencesAssigned = car && car.firstPersonCameraPoint && car.thirdPersonCameraPoint,
            sceneClean = !SceneManager.GetActiveScene().isDirty,
            firstPersonLocal = car && car.firstPersonCameraPoint ? car.firstPersonCameraPoint.localPosition.ToString() : "missing",
            thirdPersonLocal = car && car.thirdPersonCameraPoint ? car.thirdPersonCameraPoint.localPosition.ToString() : "missing"
        };
        foreach (var name in new[] { "singlePorsche", "controllerConfigured", "originalCameraPreserved", "singleAudioListener", "firstPersonMount", "thirdPersonMount", "referencesAssigned", "sceneClean" })
            if (!(bool)typeof(Report).GetField(name).GetValue(report)) report.errors.Add(name);
        report.passed = report.errors.Count == 0; report.status = report.passed ? "passed" : "failed";
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)); File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
        if (!report.passed && !exit) throw new InvalidOperationException("Porsche global setup validation failed: " + string.Join(", ", report.errors));
        if (exit) EditorApplication.Exit(report.passed ? 0 : 1);
    }

    static BeginnerPorsche FindCar()
    {
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (cars.Length != 1) throw new InvalidOperationException("Expected exactly one Porsche, found " + cars.Length);
        if (!cars[0].followCamera) throw new InvalidOperationException("Existing follow camera missing");
        return cars[0];
    }

    static Transform EnsurePoint(Transform parent, string name, Vector3 position)
    {
        var point = parent.Find(name);
        if (!point) { point = new GameObject(name).transform; point.SetParent(parent, false); }
        point.localPosition = position; point.localRotation = Quaternion.identity; point.localScale = Vector3.one;
        return point;
    }
}
#endif
