using System;
<<<<<<< HEAD
=======
using System.Linq;
>>>>>>> parent of 2b12e44 (Revert "Updates")
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class EmergencyBrakingScenario : MonoBehaviour
    {
        public enum Phase { Waiting, Following, EmergencyBraking, Result }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
        [Header("Scenario Tuning")]
        public float targetSpeedKmh = 40f, leadBrakeDelay = 3f, leadEmergencyDeceleration = 11f;
        public float playerStopSpeedKmh = 1f, stoppedHoldSeconds = .6f, safeFollowingDistance = 7f;
        public Vector2 brakingZoneSize = new Vector2(2f, 6f);
        public float zoneBoundaryTolerance = .12f, evaluationDeadlineSeconds = 12f;
        public Key resetKey = Key.T;
<<<<<<< HEAD
=======

        // ---- NEW: unpredictable events ----
        [Header("Randomisation (unpredictable events)")]
        [Tooltip("When on, every run uses a random brake moment and brake force instead of the fixed values above.")]
        public bool randomizeEvent = true;
        [Tooltip("Seconds of steady following before the lead car brakes hard (min, max).")]
        public Vector2 brakeDelayRange = new Vector2(2f, 4.5f);          // was (3, 10)
        [Tooltip("Lead car deceleration in m/s2 (min = firm, max = very hard).")]
        public Vector2 emergencyDecelerationRange = new Vector2(7f, 12f);
        [Range(0f, 1f), Tooltip("Chance of a harmless 'false alarm' slow-down before the real emergency.")]
        public float falseAlarmChance = .35f;
        public float falseAlarmDuration = 1.4f;
        [Range(.3f, 1f)] public float falseAlarmSpeedFactor = .7f;
        [Tooltip("Place the target (red) zone behind the point where the lead car will actually stop.")]
        public bool moveZoneToSafeStop = true;
        [Tooltip("Hide the zone's renderers until the emergency starts.")]
        public bool revealZoneOnBraking = true;

        [Header("Hard Mode")]
        [Tooltip("The random brake timer only runs while the driver is going at least this fast, so every run is a real emergency.")]
        public float minFollowSpeedKmh = 30f;
        [Tooltip("Shows an on-screen hint until the driver is up to speed.")]
        public bool showSpeedHint = true;
        [Tooltip("Gap in metres the lead car tries to keep to the driver while following (centre to centre).")]
        public float desiredFollowGap = 12f;                              // was 19
        [Tooltip("Lead car starts this many metres ahead of the player (centre to centre). Keep at 10 m or more.")]
        public float startGap = 12f;                                      // NEW

        [Header("Lead Car Road Following")]
        [Tooltip("Keeps the lead car on the road surface (follows slopes and bridges) instead of driving at a fixed height.")]
        public bool snapLeadToGround = true;
        public LayerMask groundLayers = ~0;

        [Header("Lead Car Road Keeping")]
        [Tooltip("Empty objects placed along the CENTRE of the road, in driving order (first = nearest the lead car start). The lead car steers through them so it stays on curves and bridges. Leave empty to drive straight.")]
        public Transform[] leadWaypoints = Array.Empty<Transform>();
        [Tooltip("Distance in metres at which a waypoint counts as reached.")]
        public float waypointReachDistance = 3f;
        [Tooltip("How fast the lead car can turn towards the next waypoint.")]
        public float leadTurnRateDegPerSec = 60f;
        [Tooltip("Lead car stops instead of driving off the edge when there is no ground ahead (needs Snap Lead To Ground).")]
        public bool stopAtRoadEnd = true;

        [Header("Driver Alert (forward-collision warning)")]
        [Tooltip("Flashing warning + live distance to the lead car when it brakes hard.")]
        public bool showEmergencyAlert = true;
        public bool alertSound = true;
        public float alertBeepInterval = .4f;

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
        Vector3 leadInitialPosition, playerInitialPosition, playerBrakeEventPosition;
        Quaternion leadInitialRotation, playerInitialRotation;
        float stableFollowStarted, brakeStarted, stoppedSince, leadCommandedSpeed, scenarioStartedAt = -1f;
        bool initialized, playerWasKinematic, resetHeld;

        void Awake() { Initialize(); if (initialized) DisarmScenario(); }
=======

        Vector3 leadInitialPosition, playerInitialPosition, playerBrakeEventPosition, zoneInitialPosition;
        Quaternion leadInitialRotation, playerInitialRotation;
        float stableFollowStarted, brakeStarted, stoppedSince, leadCommandedSpeed, scenarioStartedAt = -1f;
        bool initialized, playerWasKinematic, resetHeld;
        Vector3 leadHeading = Vector3.forward;
        int waypointIndex;
        Quaternion zoneInitialRotation;

        // random event state
        float activeBrakeDelay, activeDeceleration, falseAlarmAt = -1f, falseAlarmEnd = -1f;
        bool falseAlarmActive, falseAlarmDone = true;
        Renderer[] zoneRenderers = new Renderer[0];
        float leadGroundOffset;
        bool leadGroundKnown;
        Canvas alertCanvas;
        Text alertTitle, alertDetail;
        Image alertFlash;
        AudioSource alertAudio;
        AudioClip beepClip;
        float nextBeep;
        Canvas hintCanvas;
        Text speedHint;

        void Awake() { Initialize(); if (initialized) DisarmScenario(); }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void Initialize()
        {
            if (initialized) return;
            if (!player) player = FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!player || !leadBody || !playerStart || !leadStart || !emergencyBrakeTrigger || !collisionDetector || !brakingZone)
<<<<<<< HEAD
            { Debug.LogError("Emergency braking scenario references are incomplete.", this); enabled = false; return; }
            leadInitialPosition = leadStart.position; leadInitialRotation = leadStart.rotation;
            playerInitialPosition = playerStart.position; playerInitialRotation = playerStart.rotation;
            playerWasKinematic = player.Body.isKinematic; EnsureResultUI(); initialized = true;
        }
=======
            {
                Debug.LogError("Emergency braking scenario references are incomplete.", this);
                enabled = false;
                return;
            }

            // Lead car spawn point is moved so it begins exactly 'startGap' metres ahead of the player.
            Vector3 leadFwd = leadStart.forward;
            float currentGap = Vector3.Dot(leadStart.position - playerStart.position, leadFwd);
            leadInitialPosition = leadStart.position - leadFwd * (currentGap - startGap);
            leadInitialRotation = leadStart.rotation;

            playerInitialPosition = playerStart.position; playerInitialRotation = playerStart.rotation;
            zoneInitialPosition = brakingZone.position; zoneInitialRotation = brakingZone.rotation;
            zoneRenderers = brakingZone.GetComponentsInChildren<Renderer>(true)
                .Where(r => r && !r.transform.IsChildOf(leadBody.transform) && !r.transform.IsChildOf(player.transform))
                .ToArray();
            playerWasKinematic = player.Body.isKinematic;
            EnsureResultUI();
            initialized = true;
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void Update()
        {
            if (!initialized) return;
            var keyboard = Keyboard.current;
            bool pressed = keyboard != null && keyboard[resetKey].wasPressedThisFrame;
            if (pressed && !resetHeld && CurrentPhase != Phase.Waiting) StartScenario();
            resetHeld = pressed;
<<<<<<< HEAD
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
=======

            if (CurrentPhase == Phase.Following)
            {
                FollowingDistance = Vector3.Dot(leadBody.position - player.Body.position, leadHeading);

                // the timer only runs while the driver is up to speed
                float needed = Mathf.Max(5f, minFollowSpeedKmh);
                if (stableFollowStarted < 0f && player.SpeedKmh >= needed) stableFollowStarted = Time.time;
                else if (stableFollowStarted >= 0f && player.SpeedKmh < needed * .6f) stableFollowStarted = -1f;
                UpdateSpeedHint(stableFollowStarted < 0f);

                // end of a false alarm (kept outside the timer check so it can never get stuck)
                if (falseAlarmActive && Time.time >= falseAlarmEnd)
                {
                    falseAlarmActive = false;
                    falseAlarmDone = true;
                    SetBrakeLights(false);
                }

                if (stableFollowStarted >= 0f)
                {
                    float elapsed = Time.time - stableFollowStarted;

                    // false alarm: lead slows briefly with brake lights, then carries on
                    if (!falseAlarmDone && !falseAlarmActive && elapsed >= falseAlarmAt)
                    {
                        falseAlarmActive = true;
                        falseAlarmEnd = Time.time + falseAlarmDuration;
                        SetBrakeLights(true);
                    }

                    if (elapsed >= activeBrakeDelay)
                    {
                        emergencyBrakeTrigger.RequestEmergencyBraking();
                        // the trigger script may ignore the request, so start the emergency directly if it did
                        if (CurrentPhase == Phase.Following)
                        {
                            Debug.LogWarning("[EmergencyBraking] EmergencyBrakeTrigger ignored the request - starting emergency braking directly.", this);
                            BeginEmergencyBraking();
                        }
                    }
                }
            }

            if (CurrentPhase != Phase.EmergencyBraking) return;
            FollowingDistance = Vector3.Dot(leadBody.position - player.Body.position, leadHeading);
            if (!PlayerReacted && player.BrakeInputActive)
            {
                PlayerReacted = true;
                ReactionTime = Mathf.Max(0f, Time.time - brakeStarted);
                BrakingResponseSpeedKmh = player.SpeedKmh;
            }
            StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position);
            EvaluateTargetZone();
            UpdateEmergencyAlert();
>>>>>>> parent of 2b12e44 (Revert "Updates")
            if (Time.time - brakeStarted >= evaluationDeadlineSeconds) { FinishScenario(false, "NoStop"); return; }
            if (player.SpeedKmh <= playerStopSpeedKmh)
            {
                if (stoppedSince < 0f) stoppedSince = Time.time;
                if (Time.time - stoppedSince >= stoppedHoldSeconds && LeadSpeedKmh <= 1f)
                    FinishScenario(PlayerReacted && !Collision && TargetPositionCorrect && FollowingDistance >= safeFollowingDistance);
            }
            else stoppedSince = -1f;
        }
<<<<<<< HEAD
        void FixedUpdate()
        {
            if (!initialized || !leadBody || (CurrentPhase != Phase.Following && CurrentPhase != Phase.EmergencyBraking)) return;
            Vector3 forward = leadStart.forward;
=======

        void FixedUpdate()
        {
            if (!initialized || !leadBody || (CurrentPhase != Phase.Following && CurrentPhase != Phase.EmergencyBraking)) return;
            UpdateLeadHeading();
            Vector3 forward = leadHeading;
>>>>>>> parent of 2b12e44 (Revert "Updates")
            if (CurrentPhase == Phase.Following)
            {
                float playerKmh = Mathf.Max(0f, player.ForwardSpeed * 3.6f);
                float gap = Vector3.Dot(leadBody.position - player.Body.position, forward);
<<<<<<< HEAD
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
=======
                // keep a steady gap: match the driver's speed, drift slower if too far ahead, faster if too close
                float desiredKmh;
                if (playerKmh < 3f && gap >= desiredFollowGap - 2f) desiredKmh = 0f;      // driver not moving yet: lead waits
                else desiredKmh = Mathf.Clamp(playerKmh + Mathf.Clamp((desiredFollowGap - gap) * .8f, -10f, 10f), 0f, 60f);
                if (falseAlarmActive) desiredKmh *= falseAlarmSpeedFactor;
                leadCommandedSpeed = Mathf.MoveTowards(leadCommandedSpeed, Mathf.Max(0f, desiredKmh) / 3.6f, 8f * Time.fixedDeltaTime);
            }
            else leadCommandedSpeed = Mathf.MoveTowards(leadCommandedSpeed, 0f, activeDeceleration * Time.fixedDeltaTime);
            Vector3 next = leadBody.position + forward * leadCommandedSpeed * Time.fixedDeltaTime;
            bool groundAhead = TryGetGround(next, out var ground);
            if (stopAtRoadEnd && snapLeadToGround && leadGroundKnown && !groundAhead)
            {
                // road ends ahead: never drive off it
                leadCommandedSpeed = 0f; LeadSpeedKmh = 0f;
                CheckVehicleOverlap();
                return;
            }
            if (snapLeadToGround && leadGroundKnown && groundAhead)
            {
                next.y = ground.point.y + leadGroundOffset;
                Quaternion target = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, ground.normal), ground.normal);
                leadBody.MoveRotation(Quaternion.Slerp(leadBody.rotation, target, 8f * Time.fixedDeltaTime));
            }
            else leadBody.MoveRotation(Quaternion.Slerp(leadBody.rotation, Quaternion.LookRotation(forward, Vector3.up), 8f * Time.fixedDeltaTime));
            leadBody.MovePosition(next);
            LeadSpeedKmh = leadCommandedSpeed * 3.6f;
            CheckVehicleOverlap();
        }

        // Steers the lead car's heading through the road waypoints so it follows curves.
        void UpdateLeadHeading()
        {
            if (leadWaypoints == null || leadWaypoints.Length == 0) return;
            while (waypointIndex < leadWaypoints.Length)
            {
                var wp = leadWaypoints[waypointIndex];
                if (!wp) { waypointIndex++; continue; }
                Vector3 to = wp.position - leadBody.position; to.y = 0f;
                if (to.magnitude < waypointReachDistance)
                {
                    if (waypointIndex < leadWaypoints.Length - 1) { waypointIndex++; continue; }
                    break;   // last waypoint: keep the current heading
                }
                leadHeading = Vector3.RotateTowards(leadHeading, to.normalized, leadTurnRateDegPerSec * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
                leadHeading.y = 0f; leadHeading.Normalize();
                break;
            }
        }

        // A point 'distance' metres ahead of the lead car measured along the waypoint path.
        Vector3 PointAlongPath(float distance)
        {
            Vector3 pos = leadBody.position, heading = leadHeading;
            if (leadWaypoints != null)
                for (int i = waypointIndex; i < leadWaypoints.Length && distance > 0f; i++)
                {
                    if (!leadWaypoints[i]) continue;
                    Vector3 to = leadWaypoints[i].position - pos; to.y = 0f;
                    float len = to.magnitude;
                    if (len < .01f) continue;
                    heading = to / len;
                    float step = Mathf.Min(len, distance);
                    pos += heading * step; distance -= step;
                }
            return pos + heading * distance;
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
        void CheckVehicleOverlap()
        {
            Vector3 offset = leadStart.InverseTransformVector(player.Body.position - leadBody.position);
            if (Mathf.Abs(offset.x) <= 1.78f && Mathf.Abs(offset.y) <= 1.5f && Mathf.Abs(offset.z) <= 4.45f)
                RegisterPlayerCollision(player.Body);
        }
=======

        void CheckVehicleOverlap()
        {
            Vector3 offset = Quaternion.Inverse(Quaternion.LookRotation(leadHeading, Vector3.up)) * (player.Body.position - leadBody.position);
            if (Mathf.Abs(offset.x) <= 1.78f && Mathf.Abs(offset.y) <= 1.5f && Mathf.Abs(offset.z) <= 4.45f)
                RegisterPlayerCollision(player.Body);
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void StartScenario()
        {
            Initialize(); if (!initialized) return;
            emergencyBrakeTrigger.gameObject.SetActive(true);
            leadBody.gameObject.SetActive(true); ResetStateAndVehicles(); IsArmed = true;
<<<<<<< HEAD
            CurrentPhase = Phase.Following; stableFollowStarted = -1f; scenarioStartedAt = Time.time;
            leadCommandedSpeed = targetSpeedKmh / 3.6f; LeadSpeedKmh = targetSpeedKmh;
        }
        public void ResetScenario() => StartScenario();
=======
            ApplyRandomization();
            CurrentPhase = Phase.Following; stableFollowStarted = -1f; scenarioStartedAt = Time.time;
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f;          // lead waits until the driver is moving
            Debug.Log($"[EmergencyBraking] started. Lead active={leadBody.gameObject.activeInHierarchy}, lead pos={leadBody.position}, player pos={player.Body.position}, gap={Vector3.Dot(leadBody.position - player.Body.position, leadHeading):0.0} m", this);
            EnsureLeadVisible();
            leadGroundKnown = false;
            if (snapLeadToGround && TryGetGround(leadBody.position, out var startGround))
            {
                leadGroundOffset = leadBody.position.y - startGround.point.y;
                leadGroundKnown = true;
            }
        }

        // Finds the road surface under a point (ignores triggers, the lead car and the player).
        bool TryGetGround(Vector3 pos, out RaycastHit best)
        {
            best = default;
            bool found = false;
            float bestDist = float.MaxValue;
            var hits = Physics.RaycastAll(pos + Vector3.up * 2f, Vector3.down, 12f, groundLayers, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(leadBody.transform) || h.collider.transform.IsChildOf(player.transform)) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
            return found;
        }

        // Diagnoses (and repairs) a lead car that exists but is not drawn.
        void EnsureLeadVisible()
        {
            var renderers = leadBody.GetComponentsInChildren<Renderer>(true);
            int enabledCount = renderers.Count(r => r && r.enabled && r.gameObject.activeInHierarchy);
            string layer = LayerMask.LayerToName(leadBody.gameObject.layer);
            var cam = Camera.main;
            bool camSeesLayer = !cam || (cam.cullingMask & (1 << leadBody.gameObject.layer)) != 0;
            Vector3 scale = leadBody.transform.lossyScale;

            Debug.Log($"[EmergencyBraking] lead renderers: total={renderers.Length}, drawn={enabledCount}, layer='{layer}', mainCameraShowsLayer={camSeesLayer}, scale={scale}", this);

            if (renderers.Length == 0)
                Debug.LogWarning("[EmergencyBraking] The lead car has NO renderers (no visible model under Lead Body).", this);
            else if (enabledCount == 0)
            {
                Debug.LogWarning("[EmergencyBraking] All lead car renderers were disabled - enabling them.", this);
                foreach (var r in renderers) if (r) r.enabled = true;
            }
            if (!camSeesLayer)
                Debug.LogWarning($"[EmergencyBraking] Main Camera does not render layer '{layer}', so the lead car is invisible. Put the lead car on the Default layer or add this layer to the camera's Culling Mask.", this);
        }

        // Rolls this run's random brake moment, brake force and (maybe) a false alarm.
        void ApplyRandomization()
        {
            float lo = Mathf.Min(brakeDelayRange.x, brakeDelayRange.y), hi = Mathf.Max(brakeDelayRange.x, brakeDelayRange.y);
            float dlo = Mathf.Min(emergencyDecelerationRange.x, emergencyDecelerationRange.y), dhi = Mathf.Max(emergencyDecelerationRange.x, emergencyDecelerationRange.y);

            activeBrakeDelay = randomizeEvent ? UnityEngine.Random.Range(lo, hi) : leadBrakeDelay;
            activeDeceleration = randomizeEvent ? UnityEngine.Random.Range(dlo, dhi) : leadEmergencyDeceleration;

            falseAlarmActive = false;
            falseAlarmDone = true;
            falseAlarmAt = -1f;
            // threshold lowered from 5 to 4 so false alarms still happen with the shorter delays
            if (randomizeEvent && activeBrakeDelay >= 4f && UnityEngine.Random.value < falseAlarmChance)
            {
                falseAlarmDone = false;
                falseAlarmAt = UnityEngine.Random.Range(.25f, .45f) * activeBrakeDelay;   // always ends well before the real emergency
            }
        }

        public void ResetScenario() => StartScenario();

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void ArmScenario()
        {
            Initialize(); if (!initialized) return;
            emergencyBrakeTrigger.gameObject.SetActive(true);
            leadBody.gameObject.SetActive(true); ResetStateAndVehicles(); CurrentPhase = Phase.Waiting; IsArmed = true;
        }
<<<<<<< HEAD
        public void ActivateScenario() { if (CurrentPhase == Phase.Waiting && IsArmed) StartScenario(); }
=======

        public void ActivateScenario() { if (CurrentPhase == Phase.Waiting && IsArmed) StartScenario(); }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void DisarmScenario()
        {
            if (!initialized) return;
            IsArmed = false; CurrentPhase = Phase.Waiting; StopLead(); SetBrakeLights(false);
<<<<<<< HEAD
=======
            falseAlarmActive = false; HideHint(); HideAlert();
>>>>>>> parent of 2b12e44 (Revert "Updates")
            if (resultCanvas) resultCanvas.gameObject.SetActive(false); leadBody.gameObject.SetActive(false);
            if (player && player.Body)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
            }
            emergencyBrakeTrigger.gameObject.SetActive(false);
        }
<<<<<<< HEAD
        public void BeginEmergencyBraking()
        {
            if (CurrentPhase != Phase.Following) return;
            CurrentPhase = Phase.EmergencyBraking; brakeStarted = Time.time; stoppedSince = -1f;
            InitialSpeedKmh = player.SpeedKmh; playerBrakeEventPosition = player.Body.position; StoppingDistance = 0f; SetBrakeLights(true);
        }
=======

        public void BeginEmergencyBraking()
        {
            if (CurrentPhase != Phase.Following) return;
            falseAlarmActive = false; falseAlarmDone = true; HideHint(); nextBeep = 0f;
            CurrentPhase = Phase.EmergencyBraking; brakeStarted = Time.time; stoppedSince = -1f;
            InitialSpeedKmh = player.SpeedKmh; playerBrakeEventPosition = player.Body.position; StoppingDistance = 0f; SetBrakeLights(true);

            if (moveZoneToSafeStop) PlaceZoneBehindLeadStop();
            SetZoneVisible(true);
        }

        // Puts the target zone where a safe stop is: behind the lead's final stopping point.
        void PlaceZoneBehindLeadStop()
        {
            if (!brakingZone || !leadBody) return;
            float v = Mathf.Max(0f, leadCommandedSpeed);
            float a = Mathf.Max(1f, activeDeceleration);
            float stopDistance = v * v / (2f * a);
            float along = stopDistance - (safeFollowingDistance + brakingZoneSize.y * .5f);
            Vector3 center = along >= 0f ? PointAlongPath(along) : leadBody.position + leadHeading * along;
            center.y = brakingZone.position.y;
            if (along >= 0f && leadWaypoints != null && leadWaypoints.Length > 0)
            {
                Vector3 h = PointAlongPath(along + 1f) - center; h.y = 0f;
                if (h.sqrMagnitude > .01f) brakingZone.rotation = Quaternion.LookRotation(h.normalized, Vector3.up);
            }
            brakingZone.position = center;
        }

        void SetZoneVisible(bool visible)
        {
            foreach (var r in zoneRenderers) if (r) r.enabled = visible;
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void RegisterPlayerCollision(Rigidbody otherBody)
        {
            if (!otherBody || otherBody != player.Body) return;
            if (CurrentPhase != Phase.Following && CurrentPhase != Phase.EmergencyBraking) return;
            Collision = true; StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position); FinishScenario(false);
        }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void RegisterCollision(GameObject other)
        {
            if (other) RegisterPlayerCollision(other.GetComponentInParent<Rigidbody>());
        }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
            CurrentPhase = Phase.Result; IsArmed = false;
=======
            CurrentPhase = Phase.Result; IsArmed = false; HideHint(); HideAlert();
>>>>>>> parent of 2b12e44 (Revert "Updates")
            StoppingDistance = HorizontalDistance(playerBrakeEventPosition, player.Body.position);
            StopLead(); player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.isKinematic = true; player.enabled = false; ShowResult();
            TrainingResultReporter.ReportCompleted("Emergency Braking", Passed ? "PASS" : "FAIL", scenarioStartedAt >= 0f ? Mathf.Max(0f, Time.time - scenarioStartedAt) : -1f);
        }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void ResetStateAndVehicles()
        {
            CurrentPhase = Phase.Waiting; Passed = Collision = PlayerReacted = BrakeLightsActive = false;
            TargetPositionCorrect = PlayerInTargetZone = false; InsideTargetCornerCount = 0; FailureReason = "";
            ReactionTime = InitialSpeedKmh = BrakingResponseSpeedKmh = StoppingDistance = FollowingDistance = 0f;
            stableFollowStarted = stoppedSince = -1f; scenarioStartedAt = -1f; playerBrakeEventPosition = playerInitialPosition;
<<<<<<< HEAD
=======
            falseAlarmActive = false; falseAlarmDone = true; HideHint(); HideAlert();
            activeBrakeDelay = leadBrakeDelay; activeDeceleration = leadEmergencyDeceleration;
>>>>>>> parent of 2b12e44 (Revert "Updates")
            player.enabled = false; player.Body.isKinematic = playerWasKinematic;
            player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero;
            player.Body.position = playerInitialPosition; player.Body.rotation = playerInitialRotation;
            player.transform.SetPositionAndRotation(playerInitialPosition, playerInitialRotation);
            foreach (var wheel in player.wheels) if (wheel) { wheel.motorTorque = 0f; wheel.brakeTorque = 2200f; wheel.steerAngle = 0f; }
            leadBody.isKinematic = true;
            leadBody.position = leadInitialPosition; leadBody.rotation = leadInitialRotation;
            leadBody.transform.SetPositionAndRotation(leadInitialPosition, leadInitialRotation);
<<<<<<< HEAD
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f; SetBrakeLights(false);
            if (resultCanvas) resultCanvas.gameObject.SetActive(false);
            Physics.SyncTransforms(); player.enabled = true;
        }
=======
            leadHeading = leadStart.forward; leadHeading.y = 0f;
            leadHeading = leadHeading.sqrMagnitude > .001f ? leadHeading.normalized : Vector3.forward;
            waypointIndex = 0;
            if (leadWaypoints != null)
                while (waypointIndex < leadWaypoints.Length - 1 &&
                       (!leadWaypoints[waypointIndex] || Vector3.Dot(leadWaypoints[waypointIndex].position - leadInitialPosition, leadHeading) < 1f))
                    waypointIndex++;
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f; SetBrakeLights(false);
            if (brakingZone) { brakingZone.position = zoneInitialPosition; brakingZone.rotation = zoneInitialRotation; }
            SetZoneVisible(!revealZoneOnBraking);
            if (resultCanvas) resultCanvas.gameObject.SetActive(false);
            Physics.SyncTransforms(); player.enabled = true;
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void StopLead()
        {
            leadCommandedSpeed = 0f; LeadSpeedKmh = 0f; if (!leadBody) return;
            leadBody.isKinematic = true;
        }
<<<<<<< HEAD
        void SetBrakeLights(bool active) { BrakeLightsActive = active; foreach (var light in brakeLights) if (light) light.SetActive(active); }
        static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

=======

        void SetBrakeLights(bool active) { BrakeLightsActive = active; foreach (var light in brakeLights) if (light) light.SetActive(active); }
        static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        // ---------- Driver alert ----------
        void UpdateEmergencyAlert()
        {
            if (!showEmergencyAlert) return;
            EnsureAlert();
            alertCanvas.gameObject.SetActive(true);

            float gap = FollowingDistance;
            float pulse = Mathf.PingPong(Time.time * 3f, 1f);
            bool stopped = player.SpeedKmh <= playerStopSpeedKmh;

            Color red = new Color(1f, .25f, .25f), yellow = new Color(1f, .85f, .25f), green = new Color(.35f, 1f, .55f);

            if (stopped && PlayerReacted)
            {
                bool safe = gap >= safeFollowingDistance;
                alertTitle.text = safe ? "STOPPED — SAFE DISTANCE" : "STOPPED TOO CLOSE TO THE BMW";
                alertTitle.color = safe ? green : red;
                alertFlash.color = new Color(1f, 0f, 0f, 0f);
            }
            else if (PlayerReacted)
            {
                alertTitle.text = "BRAKING — STOP SAFELY";
                alertTitle.color = yellow;
                alertFlash.color = new Color(1f, 0f, 0f, 0f);
            }
            else
            {
                alertTitle.text = "EMERGENCY!  BRAKE NOW!";
                alertTitle.color = Color.Lerp(red, Color.white, pulse * .35f);
                alertFlash.color = new Color(1f, 0f, 0f, .08f + .17f * pulse);

                if (alertSound && Time.time >= nextBeep)
                {
                    EnsureAlertAudio();
                    alertAudio.PlayOneShot(beepClip, .8f);
                    nextBeep = Time.time + Mathf.Max(.15f, alertBeepInterval);
                }
            }

            alertDetail.text = $"Distance to BMW: {Mathf.Max(0f, gap):0.0} m    |    Keep at least {safeFollowingDistance:0} m";
            alertDetail.color = gap >= safeFollowingDistance * 1.3f ? green : gap >= safeFollowingDistance ? yellow : red;
        }

        void HideAlert()
        {
            if (alertCanvas) alertCanvas.gameObject.SetActive(false);
        }

        void EnsureAlert()
        {
            if (alertCanvas) return;
            var parent = resultUiRoot ? resultUiRoot : transform;
            var go = new GameObject("Emergency Braking Alert", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            alertCanvas = go.GetComponent<Canvas>();
            alertCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            alertCanvas.sortingOrder = 725;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var flashGo = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            flashGo.transform.SetParent(go.transform, false);
            var flashRect = flashGo.GetComponent<RectTransform>();
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.offsetMin = flashRect.offsetMax = Vector2.zero;
            alertFlash = flashGo.GetComponent<Image>();
            alertFlash.color = new Color(1f, 0f, 0f, 0f);
            alertFlash.raycastTarget = false;

            alertTitle = MakeAlertText(go.transform, "Alert Title", 66, new Vector2(0f, 300f), new Vector2(1600f, 110f));
            alertDetail = MakeAlertText(go.transform, "Alert Detail", 40, new Vector2(0f, 215f), new Vector2(1600f, 70f));
            go.SetActive(false);
        }

        static Text MakeAlertText(Transform parent, string name, int size, Vector2 pos, Vector2 dims)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = dims;
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.raycastTarget = false;
            go.GetComponent<Outline>().effectColor = Color.black;
            return t;
        }

        void EnsureAlertAudio()
        {
            if (!alertAudio)
            {
                alertAudio = GetComponent<AudioSource>();
                if (!alertAudio) alertAudio = gameObject.AddComponent<AudioSource>();
                alertAudio.playOnAwake = false;
                alertAudio.spatialBlend = 0f;
            }
            if (!beepClip)
            {
                const int rate = 44100;
                int n = (int)(rate * .18f);
                var data = new float[n];
                for (int i = 0; i < n; i++)
                    data[i] = Mathf.Sin(2f * Mathf.PI * 880f * (i / (float)rate)) * .35f * (1f - i / (float)n);
                beepClip = AudioClip.Create("EmergencyBeep", n, 1, rate, false);
                beepClip.SetData(data, 0);
            }
        }

        void UpdateSpeedHint(bool show)
        {
            if (!showSpeedHint || !show) { HideHint(); return; }
            EnsureHint();
            string leadInfo = !leadBody ? "NOT ASSIGNED"
                : !leadBody.gameObject.activeInHierarchy ? "NOT ACTIVE"
                : $"{Vector3.Dot(leadBody.position - player.Body.position, leadHeading):0} m ahead";
            speedHint.text = $"SPEED UP TO {Mathf.Max(5f, minFollowSpeedKmh):0} km/h AND FOLLOW THE CAR AHEAD\nYour speed: {player.SpeedKmh:0} km/h   |   Lead car: {leadInfo}";
            hintCanvas.gameObject.SetActive(true);
        }

        void HideHint()
        {
            if (hintCanvas) hintCanvas.gameObject.SetActive(false);
        }

        void EnsureHint()
        {
            if (hintCanvas) return;
            var parent = resultUiRoot ? resultUiRoot : transform;
            var go = new GameObject("Emergency Braking Hint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            hintCanvas = go.GetComponent<Canvas>();
            hintCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hintCanvas.sortingOrder = 720;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var textGo = new GameObject("Hint Text", typeof(RectTransform), typeof(Text), typeof(Outline));
            textGo.transform.SetParent(go.transform, false);
            var rect = textGo.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(0f, 230f);
            rect.sizeDelta = new Vector2(1400f, 120f);
            speedHint = textGo.GetComponent<Text>();
            speedHint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            speedHint.fontSize = 44;
            speedHint.fontStyle = FontStyle.Bold;
            speedHint.alignment = TextAnchor.MiddleCenter;
            speedHint.color = new Color(1f, .85f, .25f);
            textGo.GetComponent<Outline>().effectColor = Color.black;
            go.SetActive(false);
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void WireResultButtons()
        {
            foreach (var button in resultCanvas.GetComponentsInChildren<Button>(true))
            {
                if (button.name == "TRY AGAIN (T) Button") { button.onClick.RemoveListener(StartScenario); button.onClick.AddListener(StartScenario); }
                else if (button.name == "CHANGE SCENARIO Button") { button.onClick.RemoveListener(ChangeScenario); button.onClick.AddListener(ChangeScenario); }
            }
        }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
=======

        // Score out of 100: reaction speed (35), came to a stop (35), target zone (20), safe gap (10). Collision = 0.
        int ComputeScore()
        {
            if (Collision) return 0;
            float score = 0f;
            if (PlayerReacted) score += 35f * Mathf.Clamp01((2f - ReactionTime) / 1.5f);   // full marks at 0.5 s or faster, none at 2 s or slower
            if (FailureReason != "NoStop" && PlayerReacted) score += 35f;
            if (TargetPositionCorrect) score += 20f;
            if (FollowingDistance >= safeFollowingDistance) score += 10f;
            return Mathf.Clamp(Mathf.RoundToInt(score), 0, 100);
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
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
<<<<<<< HEAD
            string responseSpeed = PlayerReacted ? $"{BrakingResponseSpeedKmh:0.0} km/h" : "N/A";
            resultText.text = $"EMERGENCY BRAKING TEST\n{outcome}\n\nInitial Speed: {InitialSpeedKmh:0.0} km/h\nReaction Time: {reaction}\nSpeed at Brake Response: {responseSpeed}\nStopping Distance: {StoppingDistance:0.00} m\nTarget Zone: {(TargetPositionCorrect ? "SUCCESS" : "FAILED")}\nCollision: {(Collision ? "YES" : "NO")}\n\n{(Passed ? "PASS" : "FAIL")}";
            resultText.color = Passed ? new Color(.3f, 1f, .55f) : new Color(1f, .38f, .38f); resultCanvas.gameObject.SetActive(true);
        }
=======
            int score = ComputeScore();
            resultText.text = $"EMERGENCY BRAKING TEST\n{outcome}\n\nReaction Time: {reaction}\nScore: {score}\nStatus: {(Passed ? "Passed" : "Incident")}";
            resultText.color = Passed ? new Color(.3f, 1f, .55f) : new Color(1f, .38f, .38f); resultCanvas.gameObject.SetActive(true);
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public void ChangeScenario()
        {
            DisarmScenario(); var menu = FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include); if (menu) menu.ReturnToScenarioSelection();
        }
    }
<<<<<<< HEAD
}
=======
}
>>>>>>> parent of 2b12e44 (Revert "Updates")
