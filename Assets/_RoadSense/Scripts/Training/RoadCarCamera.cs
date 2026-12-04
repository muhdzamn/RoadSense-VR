using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Training
{
    [RequireComponent(typeof(Camera))]
    public class RoadCarCamera : MonoBehaviour
    {
        [Header("Target & View Settings")]
        public RoadCarController target;
        public Vector3 chaseOffset = new Vector3(0f, 2.2f, -5.8f);
        public Vector3 driverOffset = new Vector3(0.36f, 0.95f, -0.05f);
        public bool driverView;
        public bool showDashboard = true;

        [Header("Camera Dynamics")]
        public float positionSmoothSpeed = 12f;
        public float rotationSmoothSpeed = 10f;
        public float baseFov = 60f;
        public float maxFov = 78f;
        public float fovSpeedScale = 240f; // km/h for max FOV

        private Camera viewCamera;
        private readonly RaycastHit[] cameraHits = new RaycastHit[24];
        private Vector3 currentVelocity;
        private float shakeIntensity;
        private Texture2D whiteTexture;

        private void Awake()
        {
            viewCamera = GetComponent<Camera>();
            if (viewCamera != null)
            {
                viewCamera.fieldOfView = baseFov;
                viewCamera.nearClipPlane = 0.1f;
            }

            whiteTexture = new Texture2D(1, 1);
            whiteTexture.SetPixel(0, 0, Color.white);
            whiteTexture.Apply();

            if (target != null) PlaceCamera(true);
        }

        private void LateUpdate()
        {
            if (target == null || viewCamera == null || viewCamera.stereoEnabled) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.cKey.wasPressedThisFrame)
            {
                driverView = !driverView;
                PlaceCamera(true);
            }

            PlaceCamera(false);
            UpdateDynamicFov();
        }

        private void PlaceCamera(bool snap)
        {
            Transform vehicle = target.transform;

            if (driverView)
            {
                Vector3 driverWorldPos = vehicle.TransformPoint(driverOffset);
                transform.SetPositionAndRotation(driverWorldPos, vehicle.rotation);
                return;
            }

            // Chase View with Environment Collision Occlusion & Look-Ahead
            Quaternion heading = Quaternion.Euler(0f, vehicle.eulerAngles.y, 0f);
            Vector3 focusPoint = vehicle.position + Vector3.up * 0.9f;
            Vector3 targetPosition = vehicle.position + heading * chaseOffset;

            Vector3 direction = targetPosition - focusPoint;
            float maxDistance = direction.magnitude;

            // Spherecast to prevent clipping through buildings or road props
            int hits = Physics.SphereCastNonAlloc(focusPoint, 0.25f, direction.normalized, cameraHits, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            float actualDistance = maxDistance;
            for (int i = 0; i < hits; i++)
            {
                if (cameraHits[i].collider.transform.IsChildOf(vehicle)) continue;
                actualDistance = Mathf.Min(actualDistance, Mathf.Max(0.5f, cameraHits[i].distance - 0.2f));
            }

            Vector3 finalDesiredPos = focusPoint + direction.normalized * actualDistance;

            // High-RPM / high-speed camera shake
            if (target.SpeedKmh > 120f || target.RevLimiterBouncing)
            {
                shakeIntensity = Mathf.Lerp(shakeIntensity, Mathf.Clamp01((target.SpeedKmh - 100f) / 200f) * 0.03f, Time.deltaTime * 6f);
                finalDesiredPos += Random.insideUnitSphere * shakeIntensity;
            }
            else
            {
                shakeIntensity = Mathf.MoveTowards(shakeIntensity, 0f, Time.deltaTime * 0.1f);
            }

            if (snap)
            {
                transform.position = finalDesiredPos;
                Vector3 lookTarget = focusPoint + heading * Vector3.forward * 2.0f;
                transform.rotation = Quaternion.LookRotation(lookTarget - finalDesiredPos, Vector3.up);
            }
            else
            {
                transform.position = Vector3.SmoothDamp(transform.position, finalDesiredPos, ref currentVelocity, 1f / positionSmoothSpeed);
                Vector3 lookTarget = focusPoint + vehicle.forward * (1.5f + target.SpeedKmh * 0.02f);
                Quaternion desiredRot = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Time.deltaTime * rotationSmoothSpeed);
            }
        }

        private void UpdateDynamicFov()
        {
            if (viewCamera == null) return;
            float targetFov = Mathf.Lerp(baseFov, maxFov, Mathf.Clamp01(target.SpeedKmh / fovSpeedScale));
            viewCamera.fieldOfView = Mathf.Lerp(viewCamera.fieldOfView, targetFov, Time.deltaTime * 4f);
        }

        private void OnGUI()
        {
            if (!showDashboard || target == null || viewCamera == null || viewCamera.stereoEnabled) return;

            DrawTelemetryHUD();
        }

        private void DrawTelemetryHUD()
        {
            float screenW = Screen.width;
            float screenH = Screen.height;

            // Main Dashboard Container (Bottom-Right)
            float hudW = 340f;
            float hudH = 180f;
            float hudX = screenW - hudW - 24f;
            float hudY = screenH - hudH - 24f;

            DrawRect(new Rect(hudX, hudY, hudW, hudH), new Color(0.06f, 0.08f, 0.12f, 0.85f));
            DrawRectBorder(new Rect(hudX, hudY, hudW, hudH), new Color(0.18f, 0.45f, 0.85f, 0.8f), 2);

            // Gear Indicator (Large)
            string gearText = target.Gear < 0 ? "R" : (target.Gear == 0 ? "N" : target.Gear.ToString());
            GUIStyle gearStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 44,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = target.Gear < 0 ? new Color(1f, 0.4f, 0.4f) : new Color(0.2f, 0.9f, 1f) }
            };
            GUI.Label(new Rect(hudX + 16f, hudY + 12f, 70f, 60f), gearText, gearStyle);

            GUIStyle subGearStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.6f, 0.7f, 0.8f) }
            };
            GUI.Label(new Rect(hudX + 16f, hudY + 66f, 70f, 18f), target.manualTransmission ? "MANUAL" : "AUTO 7-DCT", subGearStyle);

            // Speedometer (Digital km/h & mph)
            GUIStyle speedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 38,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = Color.white }
            };
            GUI.Label(new Rect(hudX + 90f, hudY + 12f, 140f, 44f), $"{target.SpeedKmh:0}", speedStyle);

            GUIStyle unitStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.4f, 0.8f, 1f) }
            };
            GUI.Label(new Rect(hudX + 236f, hudY + 22f, 70f, 24f), "KM/H", unitStyle);

            GUIStyle mphStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = new Color(0.7f, 0.7f, 0.7f) }
            };
            GUI.Label(new Rect(hudX + 90f, hudY + 54f, 140f, 20f), $"{target.SpeedMph:0.0} MPH", mphStyle);

            // Tachometer / RPM Bar
            float rpmProgress = Mathf.Clamp01(target.EngineRpm / target.maxRpm);
            float rpmBarW = hudW - 32f;
            float rpmBarH = 14f;
            float rpmBarX = hudX + 16f;
            float rpmBarY = hudY + 92f;

            DrawRect(new Rect(rpmBarX, rpmBarY, rpmBarW, rpmBarH), new Color(0.15f, 0.18f, 0.22f, 1f));
            Color rpmColor = target.EngineRpm >= target.redlineRpm ? new Color(1f, 0.2f, 0.2f) : (target.EngineRpm > 5200f ? new Color(1f, 0.8f, 0.1f) : new Color(0.2f, 0.8f, 1f));
            DrawRect(new Rect(rpmBarX, rpmBarY, rpmBarW * rpmProgress, rpmBarH), rpmColor);

            GUIStyle rpmTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                normal = { textColor = target.RevLimiterBouncing ? Color.red : Color.white }
            };
            GUI.Label(new Rect(rpmBarX, rpmBarY - 18f, 180f, 16f), $"ENGINE: {target.EngineRpm:0} RPM", rpmTextStyle);
            GUI.Label(new Rect(rpmBarX + rpmBarW - 120f, rpmBarY - 18f, 120f, 16f), $"BOOST: {target.TurboBoost:0.00} BAR", new GUIStyle(rpmTextStyle) { alignment = TextAnchor.MiddleRight });

            // Active Assist Badges (ABS, TCS, ESC)
            float badgeY = hudY + 116f;
            DrawAssistBadge(new Rect(hudX + 16f, badgeY, 64f, 22f), "ABS", target.antiLockBrakes, target.AbsTriggered);
            DrawAssistBadge(new Rect(hudX + 86f, badgeY, 64f, 22f), "TCS", target.tractionControl, target.TcsTriggered);
            DrawAssistBadge(new Rect(hudX + 156f, badgeY, 64f, 22f), "ESC", target.stabilityControl, target.EscTriggered);

            // Headlights & G-Force Indicator
            DrawAssistBadge(new Rect(hudX + 226f, badgeY, 98f, 22f), target.HeadlightsOn ? "LIGHTS ON" : "LIGHTS OFF", target.HeadlightsOn, false);

            // Throttle and Brake Pedals
            float pedalY = hudY + 146f;
            float pedalW = 145f;
            DrawPedalBar(new Rect(hudX + 16f, pedalY, pedalW, 18f), "THROTTLE", target.ThrottleInput, new Color(0.2f, 0.9f, 0.3f));
            DrawPedalBar(new Rect(hudX + 175f, pedalY, pedalW, 18f), target.HandbrakeActive ? "HANDBRAKE" : "BRAKE", target.HandbrakeActive ? 1f : target.BrakeInput, new Color(1f, 0.25f, 0.25f));

            // Controls Quick Help (Bottom-Left)
            DrawControlsHelp(screenW, screenH);
        }

        private void DrawAssistBadge(Rect rect, string name, bool enabled, bool activeIntervention)
        {
            Color bgColor = !enabled ? new Color(0.2f, 0.2f, 0.2f, 0.6f) : (activeIntervention ? new Color(1f, 0.6f, 0f, 0.9f) : new Color(0.12f, 0.3f, 0.5f, 0.7f));
            Color textColor = !enabled ? new Color(0.5f, 0.5f, 0.5f) : (activeIntervention ? Color.black : Color.white);

            DrawRect(rect, bgColor);
            DrawRectBorder(rect, enabled ? new Color(0.3f, 0.7f, 1f, 0.8f) : new Color(0.3f, 0.3f, 0.3f, 0.5f), 1);

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = textColor }
            };
            GUI.Label(rect, name, style);
        }

        private void DrawPedalBar(Rect rect, string label, float value, Color fill)
        {
            DrawRect(rect, new Color(0.15f, 0.18f, 0.22f, 0.9f));
            if (value > 0.01f)
            {
                DrawRect(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value), rect.height), fill);
            }
            DrawRectBorder(rect, new Color(0.3f, 0.35f, 0.45f, 0.6f), 1);

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            GUI.Label(rect, $"{label}: {(value * 100f):0}%", style);
        }

        private void DrawControlsHelp(float screenW, float screenH)
        {
            float helpW = 380f;
            float helpH = 110f;
            float helpX = 24f;
            float helpY = screenH - helpH - 24f;

            DrawRect(new Rect(helpX, helpY, helpW, helpH), new Color(0.06f, 0.08f, 0.12f, 0.8f));
            DrawRectBorder(new Rect(helpX, helpY, helpW, helpH), new Color(0.2f, 0.5f, 0.9f, 0.6f), 1);

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.3f, 0.85f, 1f) }
            };
            GUI.Label(new Rect(helpX + 12f, helpY + 8f, helpW - 24f, 20f), "ROADSENSE VEHICLE CONTROLS", titleStyle);

            GUIStyle bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(0.85f, 0.9f, 0.95f) }
            };
            GUI.Label(new Rect(helpX + 12f, helpY + 30f, helpW - 24f, 18f), "[W / S] Throttle / Brake & Reverse     [A / D] Steer", bodyStyle);
            GUI.Label(new Rect(helpX + 12f, helpY + 48f, helpW - 24f, 18f), "[Space] Handbrake (Drift)     [Shift] Foot Brake", bodyStyle);
            GUI.Label(new Rect(helpX + 12f, helpY + 66f, helpW - 24f, 18f), "[C] Camera (Chase/Cockpit)     [R] Reset Car Position", bodyStyle);
            GUI.Label(new Rect(helpX + 12f, helpY + 84f, helpW - 24f, 18f), "[T] TCS Toggle   [B] ABS/ESC Toggle   [L] Headlights", bodyStyle);
        }

        private void DrawRect(Rect rect, Color color)
        {
            if (whiteTexture == null) return;
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, whiteTexture);
            GUI.color = prev;
        }

        private void DrawRectBorder(Rect rect, Color color, int thickness)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y + rect.height - thickness, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            DrawRect(new Rect(rect.x + rect.width - thickness, rect.y, thickness, rect.height), color);
        }
    }
}

