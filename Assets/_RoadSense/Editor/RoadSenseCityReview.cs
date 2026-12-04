#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RoadSense.Training;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RoadSense.CityDesign.Editor
{
    /// <summary>Read-only checks and disposable review cameras for the generated city.</summary>
    public static class RoadSenseCityReview
    {
        private const string SceneFileName = "RoadSenseCityRedesign.unity";
        private const string CityRootName = "RoadSense_City_Redesign";
        private const string RoadsRootName = "02 Roads";
        private const float RoadTop = 0.12f;
        private const float HeightTolerance = 0.03f; // Deliberately cannot accept ground at y = 0.
        private const int ImageWidth = 1600;
        private const int ImageHeight = 1000;

        [MenuItem("Tools/RoadSense/City Redesign/Validate Active Scene")]
        private static void ValidateMenu()
        {
            Validate();
        }

        /// <summary>
        /// Returns and writes a report, including failures; does not repair or save anything.
        /// A wrong active scene is a usage error and throws before inspecting scene content.
        /// </summary>
        public static string Validate()
        {
            Scene scene = RequireReviewScene();
            var report = new ReviewReport();
            var objects = new List<GameObject>();
            var cars = new List<RoadCarController>();
            var carCameras = new List<RoadCarCamera>();
            var probeColliders = new List<Collider>();
            GameObject cityRoot = null;
            Transform roadsRoot = null;
            int rootMatches = 0;
            int inactiveObjects = 0;
            int missingScripts = 0;
            int rendererCount = 0;
            int enabledRenderers = 0;
            int badRenderers = 0;
            int colliderCount = 0;
            int enabledColliders = 0;
            int triggerColliders = 0;
            int roadColliders = 0;
            int cameraCount = 0;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == CityRootName)
                {
                    cityRoot = root;
                    rootMatches++;
                }

                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                {
                    if (child.gameObject.activeInHierarchy)
                        objects.Add(child.gameObject);
                    else
                        inactiveObjects++;
                }
            }

            report.Check(rootMatches == 1, "Hierarchy", "Expected exactly one scene root '" + CityRootName + "'; found " + rootMatches + ".");
            if (cityRoot != null)
            {
                report.Check(cityRoot.activeInHierarchy, "Hierarchy", CityRootName + " must be active.");
                int roadsMatches = 0;
                foreach (Transform child in cityRoot.transform)
                {
                    if (child.name != RoadsRootName) continue;
                    roadsRoot = child;
                    roadsMatches++;
                }
                report.Check(roadsMatches == 1, "Hierarchy", "Expected exactly one direct child '" + RoadsRootName + "'; found " + roadsMatches + ".");
                if (roadsRoot != null)
                    report.Check(roadsRoot.gameObject.activeInHierarchy, "Hierarchy", ObjectPath(roadsRoot) + " must be active.");
            }

            foreach (GameObject go in objects)
            {
                string path = ObjectPath(go.transform);
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                missingScripts += missing;
                if (missing > 0) report.Fail("Missing scripts", path + ": " + missing + " missing script(s).");

                foreach (Renderer renderer in go.GetComponents<Renderer>())
                {
                    rendererCount++;
                    if (renderer.enabled) enabledRenderers++;
                    Material[] materials = renderer.sharedMaterials; // Never instantiate materials.
                    bool bad = materials.Length == 0;
                    if (bad) report.Fail("Materials", path + " (" + renderer.GetType().Name + "): no material slots.");
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] != null) continue;
                        bad = true;
                        report.Fail("Materials", path + ": material slot " + i + " is unassigned.");
                    }
                    if (bad) badRenderers++;
                }

                foreach (Collider collider in go.GetComponents<Collider>())
                {
                    colliderCount++;
                    if (collider.isTrigger) triggerColliders++;
                    if (!collider.enabled) continue;
                    enabledColliders++;
                    if (collider is MeshCollider mesh && mesh.sharedMesh == null)
                        report.Fail("Colliders", path + ": enabled MeshCollider has no mesh.");
                    if (collider.isTrigger) continue;
                    if (roadsRoot != null && collider.transform.IsChildOf(roadsRoot)) roadColliders++;
                    // The parked review car must not hide asphalt from a support probe.
                    if (collider.GetComponentInParent<RoadCarController>() == null)
                        probeColliders.Add(collider);
                }

                cameraCount += go.GetComponents<Camera>().Length;
                cars.AddRange(go.GetComponents<RoadCarController>());
                carCameras.AddRange(go.GetComponents<RoadCarCamera>());
            }

            report.Check(enabledRenderers > 0, "Renderers", "No enabled renderers on active GameObjects.");
            report.Check(enabledColliders > 0, "Colliders", "No enabled colliders on active GameObjects.");
            report.Check(roadColliders > 0, "Colliders", "No enabled non-trigger colliders beneath '02 Roads'.");
            report.Check(cars.Count > 0, "Car", "No RoadCarController on an active GameObject.");
            report.Check(carCameras.Count > 0, "Camera", "No RoadCarCamera on an active GameObject.");
            foreach (RoadCarController car in cars) ValidateCar(car, scene, report);
            foreach (RoadCarCamera camera in carCameras) ValidateCarCamera(camera, scene, report);
            foreach (RoadCarController car in cars)
            {
                bool followed = carCameras.Exists(c => c.enabled && c.target == car &&
                    c.TryGetComponent<Camera>(out var view) && view.enabled);
                report.Check(followed, "Camera", ObjectPath(car.transform) + ": no enabled RoadCarCamera/Camera pair targets this car.");
            }

            // Collider.Raycast is intentionally scene-scoped via this list. A global Physics
            // raycast can accidentally accept objects from another additively loaded scene.
            Physics.SyncTransforms();
            var probeLog = new StringBuilder();
            int probes = 0;
            int passedProbes = 0;
            foreach (RoadProbe probe in BuildRoadProbes())
            {
                probes++;
                if (CheckRoadProbe(probe, roadsRoot, probeColliders, report, probeLog)) passedProbes++;
            }

            var text = new StringBuilder();
            text.AppendLine("RoadSense City Redesign - static validation");
            text.AppendLine("UTC: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            text.AppendLine("Scene: " + scene.path);
            text.AppendLine("Scene dirty (unsaved edits included): " + scene.isDirty);
            text.AppendLine("Result: " + (report.Failures == 0 ? "PASS" : "FAIL") + " | failures=" + report.Failures + " | warnings=" + report.Warnings);
            text.AppendLine();
            text.AppendLine("COUNTS (components on active-in-hierarchy GameObjects only)");
            text.AppendLine("GameObjects: active=" + objects.Count + ", inactive/skipped=" + inactiveObjects);
            text.AppendLine("Missing scripts=" + missingScripts);
            text.AppendLine("Renderers=" + rendererCount + ", enabled=" + enabledRenderers + ", missing material(s)=" + badRenderers);
            text.AppendLine("Colliders=" + colliderCount + ", enabled=" + enabledColliders + ", triggers (including disabled)=" + triggerColliders);
            text.AppendLine("Enabled non-trigger road colliders=" + roadColliders + ", static support candidates=" + probeColliders.Count);
            text.AppendLine("RoadCarController=" + cars.Count + ", RoadCarCamera=" + carCameras.Count + ", Camera=" + cameraCount);
            text.AppendLine("Road probes=" + probes + ", passed=" + passedProbes + ", failed=" + (probes - passedProbes));
            text.AppendLine();
            text.AppendLine("SCOPE / ASSUMPTIONS");
            text.AppendLine("Road top y=0.12 +/-0.03m; ground top y=0.00 must not count as road. Required upward normal.y >=0.98.");
            text.AppendLine("Main axes x/z=0, lane offsets +/-4m, distance 60..360m (outside central radius 40m).");
            text.AppendLine("Perimeter centerlines x/z=+/-390m, corner radius 65m; sample straight coordinates -300..300m at +/-4m lane offsets.");
            text.AppendLine("Main/perimeter width assumed 16m. Collector intersections near z=+/-175 and x=+/-195 are skipped.");
            text.AppendLine("Local/collector widths 8..10m, rounded corners, and roundabout annulus r=25..36m are NOT exhaustively tested.");
            text.AppendLine("Probes run downward from y=5 to y=-1, all layers, ignoring triggers and RoadCarController descendants.");
            text.AppendLine("Nearest remaining collider must belong to 02 Roads; a ground hit or obstruction is a failure.");
            text.AppendLine("Disabled components on active objects are counted; inactive hierarchies and other scenes are excluded.");
            text.AppendLine("Optional car brake visuals and FX may be absent; assigned references must be in this scene.");
            text.AppendLine("This is sampled structural/physics validation, NOT visual verification or a driving test.");
            text.AppendLine();
            text.AppendLine("FINDINGS");
            text.Append(report.Findings.Length == 0 ? "None.\n" : report.Findings.ToString());
            text.AppendLine();
            text.AppendLine("ROAD PROBE DETAILS");
            text.Append(probeLog);

            string result = text.ToString();
            try
            {
                Directory.CreateDirectory(OutputDirectory);
                File.WriteAllText(Path.Combine(OutputDirectory, "validation.txt"), result, new UTF8Encoding(false));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Even a report-output failure should not prevent a caller from proceeding to Capture.
                result += "\nFAIL [Output] Could not write validation.txt: " + exception.Message + "\n";
                Debug.LogError(result);
                return result;
            }

            if (report.Failures > 0) Debug.LogWarning(result);
            else Debug.Log(result);
            return result;
        }

        private static void ValidateCar(RoadCarController car, Scene scene, ReviewReport report)
        {
            string path = ObjectPath(car.transform);
            report.Check(car.enabled, "Car", path + ": controller is disabled.");
            Rigidbody body = car.GetComponent<Rigidbody>();
            report.Check(body != null, "Car", path + ": missing Rigidbody.");
            if (body != null) report.Check(!body.isKinematic, "Car", path + ": Rigidbody is kinematic.");
            CheckReferences(car.wheels, 4, true, "wheels", path, scene, report);
            CheckReferences(car.wheelVisuals, 4, true, "wheelVisuals", path, scene, report);
            CheckReferences(car.brakeVisuals, 4, false, "brakeVisuals", path, scene, report);
            CheckReferences(car.headlights, -1, false, "headlights", path, scene, report);
            CheckReferences(car.brakeLights, -1, false, "brakeLights", path, scene, report);
            CheckReferences(car.reverseLights, -1, false, "reverseLights", path, scene, report);
            CheckReferences(car.exhaustFlames, -1, false, "exhaustFlames", path, scene, report);
            CheckReferences(car.tireSmokeParticles, -1, false, "tireSmokeParticles", path, scene, report);
            CheckReferences(car.skidmarkTrails, -1, false, "skidmarkTrails", path, scene, report);
            // The runtime indexes wheels using the two following effect-array indices.
            report.Check(car.tireSmokeParticles == null || car.tireSmokeParticles.Length <= 4,
                "Car", path + ": tireSmokeParticles has more than four entries.");
            report.Check(car.skidmarkTrails == null || car.skidmarkTrails.Length <= 4,
                "Car", path + ": skidmarkTrails has more than four entries.");
            if (car.wheels != null)
            {
                var assigned = new HashSet<WheelCollider>();
                foreach (WheelCollider wheel in car.wheels)
                {
                    if (wheel == null) continue;
                    report.Check(assigned.Add(wheel), "Car", path + ": duplicate WheelCollider assignment " + wheel.name + ".");
                    report.Check(wheel.enabled && wheel.gameObject.activeInHierarchy, "Car", path + ": wheel " + wheel.name + " is disabled/inactive.");
                    report.Check(body != null && wheel.attachedRigidbody == body, "Car", path + ": wheel " + wheel.name + " is not attached to this car's Rigidbody.");
                }
            }
            bool validGears = car.gearRatios != null && car.gearRatios.Length > 0;
            if (car.gearRatios != null)
                foreach (float ratio in car.gearRatios) validGears &= ratio > 0f && !float.IsInfinity(ratio);
            report.Check(validGears, "Car", path + ": gearRatios must contain finite positive values.");
        }

        private static void CheckReferences<T>(T[] references, int expectedLength, bool required,
            string field, string owner, Scene scene, ReviewReport report) where T : Component
        {
            string label = owner + "." + field;
            if (required)
                report.Check(references != null && references.Length == expectedLength,
                    "Assignments", label + ": expected " + expectedLength + " assigned entries (FL, FR, RL, RR).");
            if (references == null || references.Length == 0) return;
            if (!required && expectedLength > 0 && references.Length != expectedLength)
                report.Warn("Assignments", label + ": optional array length is " + references.Length + ", expected " + expectedLength + " when used.");
            for (int i = 0; i < references.Length; i++)
            {
                T reference = references[i];
                if (reference == null)
                {
                    if (required) report.Fail("Assignments", label + "[" + i + "] is unassigned.");
                    continue;
                }
                report.Check(reference.gameObject.scene == scene, "Assignments", label + "[" + i + "] references an object outside the active scene.");
                if (required)
                    report.Check(reference.gameObject.activeInHierarchy, "Assignments", label + "[" + i + "] references an inactive GameObject.");
            }
        }

        private static void ValidateCarCamera(RoadCarCamera camera, Scene scene, ReviewReport report)
        {
            string path = ObjectPath(camera.transform);
            report.Check(camera.enabled, "Camera", path + ": RoadCarCamera is disabled.");
            Camera view = camera.GetComponent<Camera>();
            report.Check(view != null && view.enabled, "Camera", path + ": missing or disabled Camera component.");
            report.Check(camera.target != null, "Camera", path + ": target is unassigned.");
            if (camera.target == null) return;
            report.Check(camera.target.gameObject.scene == scene, "Camera", path + ": target is outside the active scene.");
            report.Check(camera.target.isActiveAndEnabled, "Camera", path + ": target controller is inactive/disabled.");
        }

        private struct RoadProbe
        {
            public string Label;
            public Vector3 Origin;
            public RoadProbe(string label, float x, float z)
            {
                Label = label;
                Origin = new Vector3(x, 5f, z);
            }
        }

        private static IEnumerable<RoadProbe> BuildRoadProbes()
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int lane = -1; lane <= 1; lane += 2)
                {
                    for (int distance = 60; distance <= 360; distance += 20)
                    {
                        if (NearIntersection(distance)) continue;
                        yield return new RoadProbe("Main N/S", lane * 4f, sign * distance);
                        yield return new RoadProbe("Main E/W", sign * distance, lane * 4f);
                    }
                    // Straight tangencies are at +/-325 (=390-65); stay clear of joins.
                    for (int along = -300; along <= 300; along += 25)
                    {
                        if (NearIntersection(along)) continue;
                        yield return new RoadProbe("Perimeter E/W side", sign * 390f + lane * 4f, along);
                        yield return new RoadProbe("Perimeter N/S side", along, sign * 390f + lane * 4f);
                    }
                }
            }
        }

        private static bool NearIntersection(float coordinate)
        {
            float distance = Mathf.Abs(coordinate);
            return distance < 12f || Mathf.Abs(distance - 175f) < 12f || Mathf.Abs(distance - 195f) < 12f;
        }

        private static bool CheckRoadProbe(RoadProbe probe, Transform roadsRoot,
            List<Collider> colliders, ReviewReport report, StringBuilder log)
        {
            var ray = new Ray(probe.Origin, Vector3.down);
            RaycastHit nearest = default;
            Collider nearestCollider = null;
            float nearestDistance = 6f;
            foreach (Collider collider in colliders)
            {
                Bounds bounds = collider.bounds;
                if (probe.Origin.x < bounds.min.x || probe.Origin.x > bounds.max.x ||
                    probe.Origin.z < bounds.min.z || probe.Origin.z > bounds.max.z) continue;
                if (!collider.Raycast(ray, out RaycastHit hit, nearestDistance)) continue;
                nearest = hit;
                nearestCollider = collider;
                nearestDistance = hit.distance;
            }

            string label = string.Format(CultureInfo.InvariantCulture, "{0} x={1:0.00}, z={2:0.00}",
                probe.Label, probe.Origin.x, probe.Origin.z);
            bool passed = nearestCollider != null && roadsRoot != null &&
                nearestCollider.transform.IsChildOf(roadsRoot) &&
                Mathf.Abs(nearest.point.y - RoadTop) <= HeightTolerance && nearest.normal.y >= 0.98f;
            string detail = nearestCollider == null ? "no non-trigger support hit" :
                string.Format(CultureInfo.InvariantCulture, "hit {0}, y={1:0.000}, normal.y={2:0.000}",
                    ObjectPath(nearestCollider.transform), nearest.point.y, nearest.normal.y);
            log.AppendLine((passed ? "PASS " : "FAIL ") + label + ": " + detail);
            if (!passed) report.Fail("Road support", label + ": " + detail + "; expected flat asphalt beneath 02 Roads at y=0.12.");
            return passed;
        }

        /// <summary>
        /// Captures four perspectives using URP's single-camera request, never Camera.Render.
        /// Uses authored daylight; adds a disposable daylight key only if there is no active
        /// directional light. Does not alter RenderSettings, existing lights/cameras, or assets.
        /// </summary>
        [MenuItem("Tools/RoadSense/City Redesign/Capture Review PNGs")]
        public static void Capture()
        {
            Scene scene = RequireReviewScene();
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
                throw new InvalidOperationException("City review capture requires the active Universal Render Pipeline.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("City review capture needs a graphics device; -nographics is not supported.");

            Directory.CreateDirectory(OutputDirectory);
            GameObject cameraObject = null;
            GameObject daylightObject = null;
            RenderTexture target = null;
            Texture2D pixels = null;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                // HideAndDontSave objects are never serialized; no gameplay camera scripts
                // or AudioListener are copied or added. The only extra component is URP data.
                cameraObject = new GameObject("RoadSense Review Camera (temporary)");
                cameraObject.hideFlags = HideFlags.HideAndDontSave;
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.scene = scene; // Restrict rendering even when other scenes are loaded.
                camera.cameraType = CameraType.Game;
                camera.orthographic = false;
                camera.fieldOfView = 60f;
                camera.aspect = (float)ImageWidth / ImageHeight;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 3000f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.57f, 0.75f, 0.91f, 1f);
                camera.cullingMask = ~0;
                camera.useOcclusionCulling = false;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.allowDynamicResolution = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;

                UniversalAdditionalCameraData data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
                data.renderType = CameraRenderType.Base;
                data.renderShadows = true;
                data.renderPostProcessing = false; // No scene exposure, grading, or night volumes.
                data.allowXRRendering = false;
                data.antialiasing = AntialiasingMode.None;
                data.volumeLayerMask = 0;
                data.requiresColorOption = CameraOverrideOption.Off;
                data.requiresDepthOption = CameraOverrideOption.Off;
                data.SetRenderer(-1);

                if (!HasDaylight(scene))
                {
                    Debug.LogWarning("City review: no enabled directional light with positive intensity; using a temporary daylight key. Existing ambient/fog settings are retained.");
                    daylightObject = new GameObject("RoadSense Review Daylight (temporary)");
                    daylightObject.hideFlags = HideFlags.HideAndDontSave;
                    Light daylight = daylightObject.AddComponent<Light>();
                    daylight.type = LightType.Directional;
                    daylight.color = new Color(1f, 0.96f, 0.89f);
                    daylight.intensity = 1.2f;
                    daylight.shadows = LightShadows.Soft;
                    daylight.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                }

                target = new RenderTexture(ImageWidth, ImageHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "RoadSense Review Target (temporary)",
                    hideFlags = HideFlags.HideAndDontSave,
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                if (!target.Create()) throw new InvalidOperationException("Could not allocate the city review RenderTexture.");
                pixels = new Texture2D(ImageWidth, ImageHeight, TextureFormat.RGB24, false, false)
                {
                    name = "RoadSense Review Pixels (temporary)",
                    hideFlags = HideFlags.HideAndDontSave
                };
                camera.targetTexture = target;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new NotSupportedException("The active pipeline does not support UniversalRenderPipeline.SingleCameraRequest.");

                CaptureView(camera, request, pixels, "overview", new Vector3(650f, 650f, -740f), Vector3.zero);
                CaptureView(camera, request, pixels, "boulevard", new Vector3(4f, 5f, -140f), new Vector3(0f, 4f, 60f));
                CaptureView(camera, request, pixels, "commercial", new Vector3(125f, 6f, -178f), new Vector3(25f, 6f, -178f));
                CaptureView(camera, request, pixels, "park", new Vector3(30f, 10f, 110f), new Vector3(170f, 5f, 220f));
                Debug.Log("City review: saved four 1600x1000 PNGs to " + OutputDirectory + ". Image creation is not visual verification.");
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (cameraObject != null)
                {
                    Camera camera = cameraObject.GetComponent<Camera>();
                    if (camera != null) camera.targetTexture = null;
                }
                if (pixels != null) Object.DestroyImmediate(pixels);
                if (target != null)
                {
                    target.Release();
                    Object.DestroyImmediate(target);
                }
                if (cameraObject != null) Object.DestroyImmediate(cameraObject);
                if (daylightObject != null) Object.DestroyImmediate(daylightObject);
            }
        }

        private static void CaptureView(Camera camera, UniversalRenderPipeline.SingleCameraRequest request,
            Texture2D pixels, string name, Vector3 position, Vector3 lookAt)
        {
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position, Vector3.up));
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = request.destination;
                pixels.ReadPixels(new Rect(0, 0, ImageWidth, ImageHeight), 0, 0, false);
                pixels.Apply(false, false);
                byte[] png = pixels.EncodeToPNG();
                if (png == null || png.Length == 0) throw new IOException("PNG encoding failed for " + name + ".");
                File.WriteAllBytes(Path.Combine(OutputDirectory, name + ".png"), png);
            }
            finally
            {
                RenderTexture.active = previousActive;
            }
        }

        private static bool HasDaylight(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Light light in root.GetComponentsInChildren<Light>(false))
                    if (light.gameObject.activeInHierarchy && light.enabled &&
                        light.type == LightType.Directional && light.intensity > 0f) return true;
            return false;
        }

        private static Scene RequireReviewScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(scene.path) ||
                !scene.path.EndsWith(SceneFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Open " + SceneFileName + " as the active scene before reviewing. Active path: " + scene.path);
            return scene;
        }

        private static string OutputDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "CityRedesign"));

        private static string ObjectPath(Transform transform)
        {
            string path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }

        private sealed class ReviewReport
        {
            public readonly StringBuilder Findings = new StringBuilder();
            public int Failures { get; private set; }
            public int Warnings { get; private set; }
            public void Check(bool condition, string category, string message)
            {
                if (!condition) Fail(category, message);
            }
            public void Fail(string category, string message)
            {
                Failures++;
                Findings.AppendLine("FAIL [" + category + "] " + message);
            }
            public void Warn(string category, string message)
            {
                Warnings++;
                Findings.AppendLine("WARN [" + category + "] " + message);
            }
        }
    }
}
#endif
