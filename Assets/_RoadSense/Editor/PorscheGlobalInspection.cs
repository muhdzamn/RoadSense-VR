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
using UnityEngine.XR;

public static class PorscheGlobalInspection
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Output = "Logs/DrivingPorsche/global-inspection.json";
    [Serializable] sealed class WheelInfo { public string name; public float radius, suspensionDistance, spring, damper, targetPosition, forwardStiffness, sidewaysStiffness, wheelDampingRate; }
    [Serializable] sealed class Report
    {
        public string scene, controller, camera, cameraPosition, cameraRotation, xrDevice;
        public bool xrEnabled, xrDevicePresent, activeVrRig, followCameraEnabled, audioListenerConflict;
        public int cameraCount, audioListenerCount;
        public float mass, centerOfMassY, centerOfMassZ, linearDamping, angularDamping, maxAngularVelocity, antiRollStiffness, motorTorqueScale;
        public Vector3 centerOfMass;
        public string bodyConstraints;
        public List<string> hierarchy = new List<string>(), xrComponents = new List<string>(), cameraMounts = new List<string>();
        public List<WheelInfo> wheels = new List<WheelInfo>();
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var car = UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include) ?? throw new InvalidOperationException("Porsche missing");
        var camera = car.followCamera;
        var report = new Report
        {
            scene = ScenePath, controller = car.GetType().FullName, camera = camera ? Path(camera.transform) : "missing", cameraPosition = camera ? camera.transform.position.ToString() : "", cameraRotation = camera ? camera.transform.eulerAngles.ToString() : "",
            xrEnabled = XRSettings.enabled, xrDevicePresent = XRSettings.enabled && !string.IsNullOrEmpty(XRSettings.loadedDeviceName), xrDevice = XRSettings.loadedDeviceName, followCameraEnabled = camera && camera.isActiveAndEnabled,
            cameraCount = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            audioListenerCount = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled),
            mass = car.Body.mass, centerOfMass = car.Body.centerOfMass, centerOfMassY = car.Body.centerOfMass.y, centerOfMassZ = car.Body.centerOfMass.z,
            linearDamping = car.Body.linearDamping, angularDamping = car.Body.angularDamping, maxAngularVelocity = car.Body.maxAngularVelocity,
            bodyConstraints = car.Body.constraints.ToString(), antiRollStiffness = car.antiRollStiffness, motorTorqueScale = car.motorTorqueScale
        };
        report.audioListenerConflict = report.audioListenerCount > 1;
        foreach (var t in car.GetComponentsInChildren<Transform>(true))
        {
            report.hierarchy.Add(Path(t) + " [" + string.Join(",", t.GetComponents<Component>().Where(c => c).Select(c => c.GetType().Name)) + "]");
            string lower = t.name.ToLowerInvariant(); if (lower.Contains("camera") || lower.Contains("cockpit") || lower.Contains("driver") || lower.Contains("steering") || lower.Contains("dashboard")) report.cameraMounts.Add(Path(t) + " local=" + t.localPosition + " euler=" + t.localEulerAngles);
            foreach (var component in t.GetComponents<MonoBehaviour>())
            {
                if (!component) continue; string type = component.GetType().FullName;
                if (type.IndexOf("XR", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("TrackedPose", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("OVR", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("VR", StringComparison.OrdinalIgnoreCase) >= 0) report.xrComponents.Add(Path(t) + ": " + type);
            }
        }
        if (camera) foreach (var component in camera.GetComponents<MonoBehaviour>()) if (component) { string type = component.GetType().FullName; if (type.IndexOf("XR", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("TrackedPose", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("OVR", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("VR", StringComparison.OrdinalIgnoreCase) >= 0) report.xrComponents.Add("FollowCamera: " + type); }
        report.activeVrRig = report.xrEnabled || report.xrComponents.Count > 0;
        foreach (var wheel in car.wheels)
        {
            var spring = wheel.suspensionSpring; report.wheels.Add(new WheelInfo { name = wheel.name, radius = wheel.radius, suspensionDistance = wheel.suspensionDistance, spring = spring.spring, damper = spring.damper, targetPosition = spring.targetPosition, forwardStiffness = wheel.forwardFriction.stiffness, sidewaysStiffness = wheel.sidewaysFriction.stiffness, wheelDampingRate = wheel.wheelDampingRate });
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Output)); File.WriteAllText(Output, JsonUtility.ToJson(report, true));
    }
    static string Path(Transform t) { string path = t.name; while (t.parent) { t = t.parent; path = t.name + "/" + path; } return path; }
}
#endif
