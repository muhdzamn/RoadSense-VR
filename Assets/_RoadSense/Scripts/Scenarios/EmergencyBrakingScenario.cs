using System;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class EmergencyBrakingScenario : MonoBehaviour
    {
        public enum Phase { Waiting, Following, EmergencyBraking, Result }
        [Header("Scene References")]
        public BeginnerPorsche player;
        public Rigidbody leadBody;
        public Transform playerStart, leadStart;
        public EmergencyBrakeTrigger emergencyBrakeTrigger;
        public EmergencyBrakingCollisionDetector collisionDetector;
        public Transform resultUiRoot, brakingZone;
        public GameObject[] brakeLights = Array.Empty<GameObject>();
        public Canvas resultCanvas;
        public Text resultText;
        [Header("Scenario Tuning")]
        public float targetSpeedKmh = 40f, leadBrakeDelay = 3f, leadEmergencyDeceleration = 11f;
        public float playerStopSpeedKmh = 1f, stoppedHoldSeconds = .6f, safeFollowingDistance = 7f;
        public Vector2 brakingZoneSize = new Vector2(2f, 6f);
        public float zoneBoundaryTolerance = .12f, evaluationDeadlineSeconds = 12f;
        public Key resetKey = Key.T;
        public Phase CurrentPhase { get; private set; } = Phase.Waiting;
        public float ReactionTime { get; private set; }
        public float InitialSpeedKmh { get; private set; }
        public float BrakingResponseSpeedKmh { get; private set; }
        public float StoppingDistance { get; private set; }
        public float FollowingDistance { get; private set; }
        public bool Collision { get; private set; }
        public bool PlayerReacted { get; private set; }
        public bool Passed { get; private set; }
        public bool BrakeLightsActive { get; private set; }
        public bool TargetPositionCorrect { get; private set; }
        public bool PlayerInTargetZone { get; private set; }
        public int InsideTargetCornerCount { get; private set; }
        public string FailureReason { get; private set; } = "";
        public bool IsArmed { get; private set; }
        public float LeadSpeedKmh { get; private set; }
        public float FollowElapsed => stableFollowStarted < 0f || CurrentPhase != Phase.Following ? 0f : Mathf.Max(0f, Time.time - stableFollowStarted);
        Vector3 leadInitialPosition, playerInitialPosition, playerBrakeEventPosition;
        Quaternion leadInitialRotation, playerInitialRotation;
        float stableFollowStarted, brakeStarted, stoppedSince, leadCommandedSpeed, scenarioStartedAt = -1f;
        bool initialized, playerWasKinematic, resetHeld;

        void Awake() { Initialize(); if (initialized) DisarmScenario(); }
        void Initialize()
        {
            if (initialized) return;
            if (!player) player = FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!player || !leadBody || !playerStart || !leadStart || !emergencyBrakeTrigger || !collisionDetector || !brakingZone)
            { Debug.LogError("Emergency braking scenario references are incomplete.", this); enabled = false; return; }
            leadInitialPosition = leadStart.position; leadInitialRotation = leadStart.rotation;
            playerInitialPosition = playerStart.position; playerInitialRotation = playerStart.rotation;
            playerWasKinematic = player.Body.isKinematic; EnsureResultUI(); initialized = true;
        }
        void Update()
        {
            if (!initialized) return;
            var keyboard = Keyboard.current;
            bool pressed = keyboard != null && keyboard[resetKey].wasPressedThisFrame;
            if (pressed && !resetHeld && CurrentPhase != Phase.Waiting) StartScenario();
            resetHeld = pressed;
            if (CurrentPhase == Phase.Following)
            {
                FollowingDistance = Vector3.Dot(leadBody.position - player.Body.position, leadStart.forward);
                if (stableFollowStarted < 0f && player.SpeedKmh >= 5f) stableFollowStarted = Time.time;
                if (stableFollowStarted >= 0f && Time.time - stableFollowStarted >= leadBrakeDelay) emergencyBrakeTrigger.RequestEmergencyBraking();
            }
            if (CurrentPhase != Phase.EmergencyBraking) return;
            FollowingDistance = Vector3.Dot(leadBody.position - player.Body.position, leadStart.forward);
            if (!PlayerReacted && player.BrakeInputActive)
            { PlayerReacted = true; ReactionTime = Mathf.Max(0f, Time.time - brakeStarted); BrakingResponseSpeedKmh = player.SpeedKmh; }
            StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position);
            EvaluateTargetZone();
            if (Time.time - brakeStarted >= evaluationDeadlineSeconds) { FinishScenario(false, "NoStop"); return; }
            if (player.SpeedKmh <= playerStopSpeedKmh)
            {
                if (stoppedSince < 0f) stoppedSince = Time.time;
                if (Time.time - stoppedSince >= stoppedHoldSeconds && LeadSpeedKmh <= 1f)
                    FinishScenario(PlayerReacted && !Collision && TargetPositionCorrect && FollowingDistance >= safeFollowingDistance);
            }
            else stoppedSince = -1f;
        }
        void FixedUpdate()
        {
            if (!initialized || !leadBody || (CurrentPhase != Phase.Following && CurrentPhase != Phase.EmergencyBraking)) return;
            Vector3 forward = leadStart.forward;
            if (CurrentPhase == Phase.Following)
            {
                float playerKmh = Mathf.Max(0f, player.ForwardSpeed * 3.6f);
                float gap = Vector3.Dot(leadBody.position - player.Body.position, forward);
                float desiredKmh;
                if (playerKmh < 3f && gap > 21f) desiredKmh = 0f;
                else if (gap > 21f) desiredKmh = Mathf.Min(targetSpeedKmh, playerKmh);
                else if (gap < 17f) desiredKmh = Mathf.Min(60f, Mathf.Max(targetSpeedKmh, playerKmh + 2f));
                else desiredKmh = Mathf.Min(60f, playerKmh);
                leadCommandedSpeed = Mathf.MoveTowards(leadCommandedSpeed, Mathf.Max(0f, desiredKmh) / 3.6f, 8f * Time.fixedDeltaTime);
            }
            else leadCommandedSpeed = Mathf.MoveTowards(leadCommandedSpeed, 0f, leadEmergencyDeceleration * Time.fixedDeltaTime);
            leadBody.MovePosition(leadBody.position + forward * leadCommandedSpeed * Time.fixedDeltaTime);
            LeadSpeedKmh = leadCommandedSpeed * 3.6f;
            CheckVehicleOverlap();
        }
        void EvaluateTargetZone()
        {
            TargetPositionCorrect = PlayerInTargetZone = false; InsideTargetCornerCount = 0;
            if (!brakingZone) return;
            var collider = player.GetComponent<BoxCollider>(); if (!collider) return;
            Vector3 c = collider.center, e = collider.size * .5f;
            Vector3 center = brakingZone.InverseTransformPoint(collider.transform.TransformPoint(c));
            bool centerInside = Mathf.Abs(center.x) <= brakingZoneSize.x * .5f + zoneBoundaryTolerance && Mathf.Abs(center.z) <= brakingZoneSize.y * .5f + zoneBoundaryTolerance;
            PlayerInTargetZone = centerInside;
            Vector3[] corners = { c + new Vector3(-e.x, 0, -e.z), c + new Vector3(-e.x, 0, e.z), c + new Vector3(e.x, 0, -e.z), c + new Vector3(e.x, 0, e.z) };
            foreach (var corner in corners)
            {
                Vector3 local = brakingZone.InverseTransformPoint(collider.transform.TransformPoint(corner));
                if (Mathf.Abs(local.x) <= brakingZoneSize.x * .5f + zoneBoundaryTolerance && Mathf.Abs(local.z) <= brakingZoneSize.y * .5f + zoneBoundaryTolerance) InsideTargetCornerCount++;
            }
            TargetPositionCorrect = centerInside && InsideTargetCornerCount >= 3;
        }
        void CheckVehicleOverlap()
        {
            Vector3 offset = leadStart.InverseTransformVector(player.Body.position - leadBody.position);
            if (Mathf.Abs(offset.x) <= 1.78f && Mathf.Abs(offset.y) <= 1.5f && Mathf.Abs(offset.z) <= 4.45f)
                RegisterPlayerCollision(player.Body);
        }
        public void StartScenario()
        {
            Initialize(); if (!initialized) return;
            emergencyBrakeTrigger.gameObject.SetActive(true);
            leadBody.gameObject.SetActive(true); ResetStateAndVehicles(); IsArmed = true;
            CurrentPhase = Phase.Following; stableFollowStarted = -1f; scenarioStartedAt = Time.time;
            leadCommandedSpeed = targetSpeedKmh / 3.6f; LeadSpeedKmh = targetSpeedKmh;
        }
        public void ResetScenario() => StartScenario();
        public void ArmScenario()
        {
            Initialize(); if (!initialized) return;
            emergencyBrakeTrigger.gameObject.SetActive(true);
            leadBody.gameObject.SetActive(true); ResetStateAndVehicles(); CurrentPhase = Phase.Waiting; IsArmed = true;
        }
        public void ActivateScenario() { if (CurrentPhase == Phase.Waiting && IsArmed) StartScenario(); }
        public void DisarmScenario()
        {
            if (!initialized) return;
            IsArmed = false; CurrentPhase = Phase.Waiting; StopLead(); SetBrakeLights(false);
            if (resultCanvas) resultCanvas.gameObject.SetActive(false); leadBody.gameObject.SetActive(false);
            if (player && player.Body)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
            }
            emergencyBrakeTrigger.gameObject.SetActive(false);
        }
        public void BeginEmergencyBraking()
        {
            if (CurrentPhase != Phase.Following) return;
            CurrentPhase = Phase.EmergencyBraking; brakeStarted = Time.time; stoppedSince = -1f;
            InitialSpeedKmh = player.SpeedKmh; playerBrakeEventPosition = player.Body.position; StoppingDistance = 0f; SetBrakeLights(true);
        }
        public void RegisterPlayerCollision(Rigidbody otherBody)
        {
            if (!otherBody || otherBody != player.Body) return;
            if (CurrentPhase != Phase.Following && CurrentPhase != Phase.EmergencyBraking) return;
            Collision = true; StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position); FinishScenario(false);
        }
        public void RegisterCollision(GameObject other)
        {
            if (other) RegisterPlayerCollision(other.GetComponentInParent<Rigidbody>());
        }
        void FinishScenario(bool pass, string failure = "")
        {
            if (CurrentPhase == Phase.Result) return;
            Passed = pass && PlayerReacted && !Collision && TargetPositionCorrect;
            if (Passed) FailureReason = "";
            else if (!string.IsNullOrEmpty(failure)) FailureReason = failure;
            else if (Collision) FailureReason = "Collision";
            else if (!PlayerReacted) FailureReason = "NoReaction";
            else if (!TargetPositionCorrect) FailureReason = "OutsideTarget";
            else FailureReason = "UnsafeDistance";
            CurrentPhase = Phase.Result; IsArmed = false;
            StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position);
            StopLead(); player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.isKinematic = true; player.enabled = false; ShowResult();
            TrainingResultReporter.ReportCompleted("Emergency Braking", Passed ? "PASS" : "FAIL", scenarioStartedAt >= 0f ? Mathf.Max(0f, Time.time - scenarioStartedAt) : -1f);
        }
        void ResetStateAndVehicles()
        {
            CurrentPhase = Phase.Waiting; Passed = Collision = PlayerReacted = BrakeLightsActive = false;
            TargetPositionCorrect = PlayerInTargetZone = false; InsideTargetCornerCount = 0; FailureReason = "";
            ReactionTime = InitialSpeedKmh = BrakingResponseSpeedKmh = StoppingDistance = FollowingDistance = 0f;
            stableFollowStarted = stoppedSince = -1f; scenarioStartedAt = -1f; playerBrakeEventPosition = playerInitialPosition;
            player.enabled = false; player.Body.isKinematic = playerWasKinematic;
            player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero;
            player.Body.position = playerInitialPosition; player.Body.rotation = playerInitialRotation;
            player.transform.SetPositionAndRotation(playerInitialPosition, playerInitialRotation);
            foreach (var wheel in player.wheels) if (wheel) { wheel.motorTorque = 0f; wheel.brakeTorque = 2200f; wheel.steerAngle = 0f; }
            leadBody.isKinematic = true;
            leadBody.position = leadInitialPosition; leadBody.rotation = leadInitialRotation;
            leadBody.transform.SetPositionAndRotation(leadInitialPosition, leadInitialRotation);
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f; SetBrakeLights(false);
            if (resultCanvas) resultCanvas.gameObject.SetActive(false);
            Physics.SyncTransforms(); player.enabled = true;
        }
        void StopLead()
        {
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f; if (!leadBody) return;
            leadBody.isKinematic = true;
        }
        void SetBrakeLights(bool active) { BrakeLightsActive = active; foreach (var light in brakeLights) if (light) light.SetActive(active); }
        static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        public void EnsureResultUI()
        {
            if (resultCanvas && resultText) { WireResultButtons(); return; }
            var parent = resultUiRoot ? resultUiRoot : transform;
            var existing = parent.Find("Emergency Braking Result Canvas"); if (existing) DestroyImmediate(existing.gameObject);
            var go = new GameObject("Emergency Braking Result Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false); resultCanvas = go.GetComponent<Canvas>();
            resultCanvas.renderMode = RenderMode.ScreenSpaceOverlay; resultCanvas.sortingOrder = 730;
            var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var panel = new GameObject("Result Panel", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(go.transform, false);
            var panelRect = panel.GetComponent<RectTransform>(); panelRect.anchorMin = panelRect.anchorMax = new Vector2(.5f, .5f); panelRect.sizeDelta = new Vector2(860, 690);
            panel.GetComponent<Image>().color = new Color(.025f, .04f, .075f, .97f);
            var textGo = new GameObject("Result Text", typeof(RectTransform), typeof(Text)); textGo.transform.SetParent(panel.transform, false);
            var textRect = textGo.GetComponent<RectTransform>(); textRect.anchorMin = new Vector2(.05f, .22f); textRect.anchorMax = new Vector2(.95f, .96f); textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            resultText = textGo.GetComponent<Text>(); resultText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); resultText.fontSize = 30; resultText.lineSpacing = 1.12f; resultText.alignment = TextAnchor.MiddleCenter; resultText.color = Color.white;
            MakeButton(panel.transform, "TRY AGAIN (T)", new Vector2(-190, -280), StartScenario);
            MakeButton(panel.transform, "CHANGE SCENARIO", new Vector2(190, -280), ChangeScenario); go.SetActive(false);
        }
        void WireResultButtons()
        {
            foreach (var button in resultCanvas.GetComponentsInChildren<Button>(true))
            {
                if (button.name == "TRY AGAIN (T) Button") { button.onClick.RemoveListener(StartScenario); button.onClick.AddListener(StartScenario); }
                else if (button.name == "CHANGE SCENARIO Button") { button.onClick.RemoveListener(ChangeScenario); button.onClick.AddListener(ChangeScenario); }
            }
        }
        static Button MakeButton(Transform parent, string label, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = new Vector2(350, 76);
            go.GetComponent<Image>().color = new Color(.16f, .43f, .82f); var button = go.GetComponent<Button>(); button.onClick.AddListener(action);
            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text)); labelGo.transform.SetParent(go.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>(); labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one; labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            var text = labelGo.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = label; text.fontSize = 23; text.fontStyle = FontStyle.Bold; text.alignment = TextAnchor.MiddleCenter; text.color = Color.white;
            return button;
        }
        void ShowResult()
        {
            EnsureResultUI();
            string outcome = Passed ? "SAFE STOP" : FailureReason switch
            {
                "Collision" => "COLLISION DETECTED",
                "NoStop" => "NO STOP BEFORE DEADLINE",
                "OutsideTarget" => "STOPPED OUTSIDE TARGET ZONE",
                "NoReaction" => "NO BRAKING RESPONSE",
                _ => "UNSAFE FOLLOWING DISTANCE"
            };
            string reaction = PlayerReacted ? $"{ReactionTime:0.00} seconds" : "NOT APPLIED";
            string responseSpeed = PlayerReacted ? $"{BrakingResponseSpeedKmh:0.0} km/h" : "N/A";
            resultText.text = $"EMERGENCY BRAKING TEST\n{outcome}\n\nInitial Speed: {InitialSpeedKmh:0.0} km/h\nReaction Time: {reaction}\nSpeed at Brake Response: {responseSpeed}\nStopping Distance: {StoppingDistance:0.00} m\nTarget Zone: {(TargetPositionCorrect ? "SUCCESS" : "FAILED")}\nCollision: {(Collision ? "YES" : "NO")}\n\n{(Passed ? "PASS" : "FAIL")}";
            resultText.color = Passed ? new Color(.3f, 1f, .55f) : new Color(1f, .38f, .38f); resultCanvas.gameObject.SetActive(true);
        }
        public void ChangeScenario()
        {
            DisarmScenario(); var menu = FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include); if (menu) menu.ReturnToScenarioSelection();
        }
    }
}
