#if !UNITY_WEBGL
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;

namespace RoadSense.Sim
{
    /// <summary>
    /// Makes the existing game usable in a VR headset without changing the scene:
    ///  1. puts the camera at the driver's seat and lets the headset move it (the seat follows the car);
    ///  2. turns the screen-overlay menus / result screens into head-locked screens that show in the headset.
    /// It creates itself at runtime and does nothing unless a headset is active, so the laptop and
    /// browser versions are not affected. Press V to recenter the view.
    /// </summary>
    public sealed class VRRig : MonoBehaviour
    {
        [Tooltip("Distance of menus and result screens in front of the head (metres).")]
        public float uiDistance = 1.6f;
        [Tooltip("World size of one UI pixel. 0.001 = a 1920 px wide screen is 1.92 m wide.")]
        public float uiPixelSize = 0.001f;
        [Tooltip("How quickly the menus follow where you look (higher = stiffer).")]
        public float uiFollowSpeed = 8f;

        BeginnerPorsche vehicle;
        Camera cam;
        bool active, hasOrigin;
        Vector3 originPosition;
        Quaternion yawCorrection = Quaternion.identity;
        float activeSince, nextCanvasScan, nextDiagnostic;
        Vector3 uiForward = Vector3.forward;
        readonly List<Canvas> converted = new List<Canvas>();
        Material uiMaterial, textMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindAnyObjectByType<VRRig>(FindObjectsInactive.Include)) return;
            new GameObject("VR Rig").AddComponent<VRRig>();
            Debug.Log("[VRRig] Started. Waiting for a headset...");
        }

        void OnEnable() { Application.onBeforeRender += OnBeforeRender; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; }

        void Update()
        {
            if (!active)
            {
                if (!XRSettings.isDeviceActive)
                {
                    Diagnose("No active headset. XR device loaded: '" + XRSettings.loadedDeviceName + "'. " +
                             "If this is empty, XR did not start: check Project Settings > XR Plug-in Management > PC tab (OpenXR and Initialize XR on Startup ticked), and that Link is running before pressing Play.");
                    return;
                }
                if (!vehicle) vehicle = FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
                if (!vehicle || !vehicle.followCamera)
                {
                    Diagnose("Headset is active, but the Porsche (BeginnerPorsche) or its camera was not found in this scene.");
                    return;
                }
                cam = vehicle.followCamera;
                active = true;
                activeSince = Time.unscaledTime;
                Debug.Log("[VRRig] Headset detected: camera attached to the driver seat.");
            }

            var keyboard = Keyboard.current;
            var wheel = RoadSense.Hardware.WheelInput.Current;
            if (keyboard != null && keyboard[Key.V].wasPressedThisFrame || wheel && wheel.RecenterPressed) Recenter();
            if (!hasOrigin && Time.unscaledTime - activeSince > 1f) Recenter();   // first-time centering

            if (Time.unscaledTime >= nextCanvasScan)
            {
                nextCanvasScan = Time.unscaledTime + .5f;
                ConvertCanvases();
            }
        }

        // Prints the reason the rig is not attached, at most once every 3 seconds.
        void Diagnose(string message)
        {
            if (Time.unscaledTime < nextDiagnostic) return;
            nextDiagnostic = Time.unscaledTime + 3f;
            Debug.LogWarning("[VRRig] " + message);
        }

        void LateUpdate() { PlaceCamera(); PlaceCanvases(); }
        void OnBeforeRender() { PlaceCamera(); PlaceCanvases(); }

        // ---------- head tracking ----------
        static bool TryReadHead(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            foreach (var node in new[] { XRNode.CenterEye, XRNode.Head })
            {
                var device = InputDevices.GetDeviceAtXRNode(node);
                if (!device.isValid) continue;
                if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out position) &&
                    device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out rotation)) return true;
                if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position) &&
                    device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation)) return true;
            }
            return false;
        }

        /// <summary>Makes your current head position and direction the "sitting in the driver seat, looking forward" pose.</summary>
        public void Recenter()
        {
            if (!TryReadHead(out var position, out var rotation)) return;
            originPosition = position;
            yawCorrection = Quaternion.Euler(0f, -rotation.eulerAngles.y, 0f);
            hasOrigin = true;
        }

        void PlaceCamera()
        {
            if (!active || !cam || !vehicle) return;
            if (!TryReadHead(out var position, out var rotation)) return;
            Transform car = vehicle.transform;
            Vector3 seat = vehicle.firstPersonCameraPoint
                ? vehicle.firstPersonCameraPoint.position
                : car.TransformPoint(new Vector3(-.36f, 1.06f, -.35f));
            Vector3 headOffset = hasOrigin ? yawCorrection * (position - originPosition) : Vector3.zero;
            Quaternion headRotation = hasOrigin ? yawCorrection * rotation : rotation;
            cam.transform.SetPositionAndRotation(seat + car.rotation * headOffset, car.rotation * headRotation);
        }

        // ---------- menus and result screens ----------
        void ConvertCanvases()
        {
            if (!active) return;
            EnsureMaterials();
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas || !canvas.isRootCanvas) continue;
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay && !converted.Contains(canvas))
                {
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.worldCamera = cam;
                    var rect = (RectTransform)canvas.transform;
                    rect.sizeDelta = new Vector2(1920f, 1080f);
                    rect.localScale = Vector3.one * uiPixelSize;
                    converted.Add(canvas);
                }
                if (converted.Contains(canvas)) ApplyMaterials(canvas);
            }
            converted.RemoveAll(c => !c);
        }

        void EnsureMaterials()
        {
            if (uiMaterial) return;
            // Same UI shaders, but drawn on top of the cabin so the screens are never hidden by the dashboard.
            uiMaterial = new Material(Canvas.GetDefaultCanvasMaterial());
            uiMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            textMaterial = new Material(Canvas.GetDefaultCanvasTextMaterial());
            textMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        }

        void ApplyMaterials(Canvas canvas)
        {
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
            {
                var wanted = graphic is Text ? textMaterial : uiMaterial;
                if (graphic.material != wanted) graphic.material = wanted;
            }
        }

        void PlaceCanvases()
        {
            if (!active || !cam || converted.Count == 0) return;
            uiForward = Vector3.Slerp(uiForward, cam.transform.forward, 1f - Mathf.Exp(-uiFollowSpeed * Time.unscaledDeltaTime));
            Vector3 position = cam.transform.position + uiForward * uiDistance;
            Quaternion rotation = Quaternion.LookRotation(uiForward, Vector3.up);
            foreach (var canvas in converted)
                if (canvas) canvas.transform.SetPositionAndRotation(position, rotation);
        }
    }
}
#endif