using System.Collections.Generic;
using RoadSense.Sim;
using RoadSense.XRBridge;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;

namespace RoadSense.VR
{
    /// <summary>
    /// VR camera for the browser (WebXR, Meta Quest via Link) while you drive the Porsche.
    ///
    /// Idea: a virtual "rig" (anchor position + yaw) follows the car. The headset pose
    /// (read from the XR head device that WebXR Export registers) is added on top, so the
    /// player can still look around freely.
    ///   First Person : anchor = FirstPersonCameraPoint, locked to the car (cabin never wobbles).
    ///   Third Person : anchor = ThirdPersonCameraPoint, smoothed position + yaw (no jitter).
    /// Only yaw follows the car, never pitch/roll: tilting the horizon makes people VR-sick.
    ///
    /// Also, ONLY while immersive VR is active:
    ///   - short black fade when switching camera or when the car is teleported (scenario reset)
    ///   - recenter (wheel button / V key, plus automatically after entering VR)
    ///   - Screen Space canvases -> World Space panel in front of the player (restored after VR)
    ///   - cheaper mirror cameras (smaller RenderTexture, slower refresh)
    /// Outside VR this script does nothing, so the normal browser game is unchanged.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after BeginnerPorsche.LateUpdate
    public sealed class WebXRCarRig : MonoBehaviour
    {
        [Header("Third person")]
        public float thirdPersonPositionSmoothing = .25f; // seconds (SmoothDamp)
        public float thirdPersonYawFollow = 3f;           // higher = turns with the car faster
        [Header("Comfort")]
        public float fadeHoldSeconds = .08f, fadeOutSeconds = .3f;
        public float teleportDistance = 4f;               // car jumped further than this in one frame -> fade
        [Header("Menus in VR")]
        public float uiDistance = 1.6f, uiPixelSize = .001f, uiFollowSpeed = 4f;
        [Header("Mirrors in VR")]
        public int vrMirrorWidth = 256, vrMirrorHeight = 128;
        public float vrMirrorRefreshSeconds = .3f;

        BeginnerPorsche car;
        Camera cam;
        bool active, hasOrigin, lastFirstPerson;
        float activeSince;
        Vector3 anchorPos, anchorVelocity, lastCarPos, headOrigin;
        float anchorYaw;
        Quaternion yawCorrection = Quaternion.identity;
        float fadeAlpha, fadeTimer;
        Canvas fadeCanvas; CanvasGroup fadeGroup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindAnyObjectByType<WebXRCarRig>()) return;
            var go = new GameObject("WebXR Car Rig");
            DontDestroyOnLoad(go);
            go.AddComponent<WebXRCarRig>();
        }

        void OnEnable() => Application.onBeforeRender += OnBeforeRender;
        void OnDisable() { Application.onBeforeRender -= OnBeforeRender; if (active) Exit(); }

        void Update()
        {
            bool wantVR = WebXRBridge.InImmersiveVR;
            if (wantVR && !active) Enter();
            else if (!wantVR && active) Exit();
            if (!active) return;

            var k = Keyboard.current; var wheel = RoadSense.Hardware.WheelInput.Current;
            if ((k != null && k.vKey.wasPressedThisFrame) || (wheel && wheel.RecenterPressed)) Recenter();
            if (!hasOrigin && Time.unscaledTime - activeSince > 1f) Recenter(); // first automatic recenter

            ConvertCanvases();
            UpdateFade();
        }

        // ------------------------------------------------------------------ enter / exit
        void Enter()
        {
            car = FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!car || !car.followCamera) { Debug.LogWarning("[WebXRCarRig] VR started, but no BeginnerPorsche camera found."); return; }
            cam = car.followCamera;
            active = true; hasOrigin = false; activeSince = Time.unscaledTime;
            lastFirstPerson = car.IsFirstPerson;
            SnapAnchor();
            car.mirrorsInHeadset = true;              // let the car keep updating its mirrors in VR
            car.mirrorRefreshSeconds = vrMirrorRefreshSeconds;
            ResizeMirrors(true);
            EnsureFade(); Fade();
            Debug.Log("[WebXRCarRig] VR camera attached to the Porsche (" + (lastFirstPerson ? "first" : "third") + " person).");
        }

        void Exit()
        {
            active = false;
            if (car) { car.mirrorsInHeadset = false; car.mirrorRefreshSeconds = .15f; }
            ResizeMirrors(false);
            RestoreCanvases();
            if (fadeCanvas) fadeCanvas.gameObject.SetActive(false);
            Debug.Log("[WebXRCarRig] VR ended: normal screen camera restored.");
        }

        // ------------------------------------------------------------------ camera
        // Reads the headset pose (local to the WebXR reference space).
        static readonly List<UnityEngine.XR.InputDevice> heads = new List<UnityEngine.XR.InputDevice>();
        static bool TryReadHead(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero; rotation = Quaternion.identity;
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeadMounted, heads);
            foreach (var d in heads)
            {
                if (d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out position) &&
                    d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out rotation)) return true;
                if (d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position) &&
                    d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation)) return true;
            }
            return false;
        }

        /// <summary>Current head position/direction becomes "seated in the driver seat, looking forward".</summary>
        public void Recenter()
        {
            if (!TryReadHead(out var p, out var r)) { Debug.LogWarning("[WebXRCarRig] Recenter: no head pose yet."); return; }
            headOrigin = p;
            yawCorrection = Quaternion.Euler(0f, -r.eulerAngles.y, 0f);
            hasOrigin = true;
            Debug.Log("[WebXRCarRig] Recentered.");
        }

        Vector3 TargetPoint(bool firstPerson)
        {
            var t = car.transform;
            if (firstPerson) return car.firstPersonCameraPoint ? car.firstPersonCameraPoint.position : t.TransformPoint(new Vector3(-.36f, 1.06f, -.35f));
            return car.thirdPersonCameraPoint ? car.thirdPersonCameraPoint.position : t.position + Quaternion.Euler(0, t.eulerAngles.y, 0) * new Vector3(0, 3.2f, -7.6f);
        }

        void SnapAnchor()
        {
            anchorPos = TargetPoint(car.IsFirstPerson); anchorVelocity = Vector3.zero;
            anchorYaw = car.transform.eulerAngles.y; lastCarPos = car.transform.position;
        }

        void LateUpdate()
        {
            if (!active || !car || !cam) return;
            bool firstPerson = car.IsFirstPerson;
            bool teleported = (car.transform.position - lastCarPos).sqrMagnitude > teleportDistance * teleportDistance;
            lastCarPos = car.transform.position;
            if (firstPerson != lastFirstPerson || teleported) { lastFirstPerson = firstPerson; SnapAnchor(); Fade(); }

            float carYaw = car.transform.eulerAngles.y;
            if (firstPerson)
            {   // rigid: the cabin must stay exactly where your body is
                anchorPos = TargetPoint(true); anchorYaw = carYaw;
            }
            else
            {   // smooth chase camera; unscaledDeltaTime so it also settles in paused menus
                float dt = Time.unscaledDeltaTime;
                anchorPos = Vector3.SmoothDamp(anchorPos, TargetPoint(false), ref anchorVelocity, thirdPersonPositionSmoothing, Mathf.Infinity, dt);
                anchorYaw = Mathf.LerpAngle(anchorYaw, carYaw, 1f - Mathf.Exp(-thirdPersonYawFollow * dt));
            }
            ApplyHead();
            PlaceCanvases();
        }

        // Called again just before rendering with the newest head pose (less latency).
        void OnBeforeRender() { if (active && car && cam) ApplyHead(); }

        void ApplyHead()
        {
            if (!TryReadHead(out var p, out var r)) return;
            Vector3 offset = hasOrigin ? yawCorrection * (p - headOrigin) : Vector3.zero;
            Quaternion look = hasOrigin ? yawCorrection * r : r;
            Quaternion anchorRot = Quaternion.Euler(0f, anchorYaw, 0f);
            cam.transform.SetPositionAndRotation(anchorPos + anchorRot * offset, anchorRot * look);
        }

        // ------------------------------------------------------------------ fade
        void EnsureFade()
        {
            if (fadeCanvas) return;
            var go = new GameObject("VR Fade", typeof(Canvas), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            fadeCanvas = go.GetComponent<Canvas>();
            fadeCanvas.renderMode = RenderMode.WorldSpace; fadeCanvas.sortingOrder = 32000;
            fadeGroup = go.GetComponent<CanvasGroup>(); fadeGroup.blocksRaycasts = false; fadeGroup.interactable = false;
            ((RectTransform)go.transform).sizeDelta = new Vector2(100, 100);
            var img = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(go.transform, false);
            var rt = (RectTransform)img.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero;
            img.color = Color.black; img.raycastTarget = false;
            img.material = OnTopMaterial(false);
        }

        void Fade() { fadeAlpha = 1f; fadeTimer = 0f; }

        void UpdateFade()
        {
            if (!fadeCanvas) return;
            fadeTimer += Time.unscaledDeltaTime;
            if (fadeTimer > fadeHoldSeconds) fadeAlpha = Mathf.MoveTowards(fadeAlpha, 0f, Time.unscaledDeltaTime / fadeOutSeconds);
            fadeGroup.alpha = fadeAlpha;
            bool show = fadeAlpha > .001f && cam;
            if (fadeCanvas.gameObject.activeSelf != show) fadeCanvas.gameObject.SetActive(show);
            if (!show) return;
            // A 1 m wide black square 0.15 m in front of the eyes covers the whole view.
            fadeCanvas.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * .15f, cam.transform.rotation);
            fadeCanvas.transform.localScale = Vector3.one * .01f;
        }

        // ------------------------------------------------------------------ mirrors
        int savedW, savedH;
        void ResizeMirrors(bool vr)
        {
            if (!car) return;
            foreach (var tex in new[] { car.leftMirrorTexture, car.rightMirrorTexture })
            {
                if (!tex) continue;
                if (vr && savedW == 0) { savedW = tex.width; savedH = tex.height; }
                int w = vr ? vrMirrorWidth : savedW, h = vr ? vrMirrorHeight : savedH;
                if (w <= 0 || (tex.width == w && tex.height == h)) continue;
                // Same RenderTexture object -> cameras and UI RawImages keep their reference.
                tex.Release(); tex.width = w; tex.height = h; tex.Create();
            }
        }

        // ------------------------------------------------------------------ menus / UI
        // Screen Space Overlay canvases are not drawn inside the headset, so in VR we turn them
        // into a World Space panel that lazily follows where you look, and undo it after VR.
        class SavedCanvas { public Canvas canvas; public RenderMode mode; public Camera camera; public Vector2 size; public Vector3 scale; public readonly Dictionary<Graphic, Material> materials = new Dictionary<Graphic, Material>(); }
        readonly List<SavedCanvas> converted = new List<SavedCanvas>();
        float nextCanvasScan;
        Vector3 uiForward = Vector3.forward;
        Material uiMaterial, textMaterial;

        Material OnTopMaterial(bool text)
        {
            // Same UI shader, but always drawn on top so the dashboard never hides a menu.
            if (!uiMaterial)
            {
                uiMaterial = new Material(Canvas.GetDefaultCanvasMaterial());
                uiMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                textMaterial = new Material(Canvas.GetDefaultCanvasTextMaterial());
                textMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            }
            return text ? textMaterial : uiMaterial;
        }

        void ConvertCanvases()
        {
            if (Time.unscaledTime < nextCanvasScan) return;
            nextCanvasScan = Time.unscaledTime + .5f; // new result screens appear at runtime
            converted.RemoveAll(s => !s.canvas);
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!canvas || !canvas.isRootCanvas || canvas == fadeCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                var rect = (RectTransform)canvas.transform;
                var saved = new SavedCanvas { canvas = canvas, mode = canvas.renderMode, camera = canvas.worldCamera, size = rect.sizeDelta, scale = rect.localScale };
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = cam; // lets GraphicRaycaster work with this camera
                rect.sizeDelta = new Vector2(1920f, 1080f);
                rect.localScale = Vector3.one * uiPixelSize;
                foreach (var g in canvas.GetComponentsInChildren<Graphic>(true))
                {
                    // Only built-in uGUI graphics: TextMeshPro needs its own font material.
                    if (!(g is Image || g is RawImage || g is Text)) continue;
                    saved.materials[g] = g.material;
                    g.material = OnTopMaterial(g is Text);
                }
                converted.Add(saved);
            }
        }

        void PlaceCanvases()
        {
            if (converted.Count == 0) return;
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < .01f) flatForward = uiForward;
            uiForward = Vector3.Slerp(uiForward, flatForward.normalized, 1f - Mathf.Exp(-uiFollowSpeed * Time.unscaledDeltaTime));
            Vector3 position = cam.transform.position + uiForward * uiDistance;
            Quaternion rotation = Quaternion.LookRotation(uiForward, Vector3.up);
            foreach (var s in converted)
            {
                if (!s.canvas) continue;
                // tiny depth offset by sorting order so overlapping panels keep their order
                s.canvas.transform.SetPositionAndRotation(position - uiForward * (s.canvas.sortingOrder * .00001f), rotation);
            }
        }

        void RestoreCanvases()
        {
            foreach (var s in converted)
            {
                if (!s.canvas) continue;
                s.canvas.renderMode = s.mode; s.canvas.worldCamera = s.camera;
                var rect = (RectTransform)s.canvas.transform; rect.sizeDelta = s.size; rect.localScale = s.scale;
                foreach (var pair in s.materials) if (pair.Key) pair.Key.material = pair.Value;
            }
            converted.Clear();
        }
    }
}
