using System;
using System.Linq;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class ReferencePedestrianCrossingScenario : MonoBehaviour
    {
        public enum Phase { Ready, WaitingForApproach, Crossing, Cleared, Result }

        public BeginnerPorsche player;
        public Transform playerStart, pedestrianStart, pedestrianEnd, crossingCenter, stopLine;
        public Rigidbody pedestrianBody;
        public Animator pedestrianAnimator;
        public BoxCollider pedestrianDetectionZone, pedestrianCrossingZone, pedestrianSafetyZone;
        public GameObject participantRoot;
        public float pedestrianSpeed = 1.35f;

        // ---- NEW: crowd + pass detection ----
        [Header("Crowd (7-step sequence)")]
        [Tooltip("Auto-found (child ContinuousPedestrianSpawner). If it has no prefabs, the original single pedestrian is used.")]
        public ContinuousPedestrianSpawner crowd;
        public int crowdSize = 6;
        [Tooltip("Metres beyond the crossing the car must drive to count as 'passed'.")]
        public float passMargin = 1f;
        [Tooltip("Safety net: the result also appears once the car is this far past the stop line.")]
        public float passFallbackDistance = 15f;
        [Tooltip("The pedestrians only start crossing once the car is this close (in metres) to the stop line.")]
        public float approachTriggerDistance = 30f;
        [Tooltip("A stop only counts if the car stops within this distance before the stop line.")]
        public float maxStopDistanceFromLine = 15f;

        [Header("Result Screen")]
        [Tooltip("Restarts the scenario (same as the TRY AGAIN button).")]
        public Key resetKey = Key.T;

        public Phase CurrentPhase { get; private set; } = Phase.Ready;
        public bool PedestrianMoving { get; private set; }
        public bool PedestrianInsideCrossing { get; private set; }
        public bool StoppedBeforeCrossing { get; private set; }
        public bool PedestrianCollision { get; private set; }
        public bool PedestrianCrossedSafely { get; private set; }
        public bool Passed { get; private set; }
        public float ReactionTime { get; private set; }
        public float InitialSpeedKmh { get; private set; }
        public string FailureReason { get; private set; }

        float activatedAt, stoppedSince = -1f, scenarioStartedAt = -1f;
        bool playerWasKinematic;
        Canvas ui;
        GameObject resultPanel;
        Text message, metrics;
        Button retry, change;
        Collider[] playerColliders = new Collider[0];

        bool UsingCrowd => crowd && crowd.pedestrianVisualPrefabs != null && crowd.pedestrianVisualPrefabs.Length > 0;

        void Awake()
        {
            if (!player) player = FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!player || !playerStart || !pedestrianStart || !pedestrianEnd || !crossingCenter || !stopLine || !pedestrianBody || !pedestrianAnimator || !pedestrianDetectionZone || !pedestrianCrossingZone || !pedestrianSafetyZone || !participantRoot)
            {
                Debug.LogError("Pedestrian Crossing references are incomplete.", this);
                enabled = false;
                return;
            }
            pedestrianAnimator.applyRootMotion = false;
            playerWasKinematic = player.Body.isKinematic;

            if (!crowd) crowd = GetComponentInChildren<ContinuousPedestrianSpawner>(true);
            if (!crowd) crowd = FindAnyObjectByType<ContinuousPedestrianSpawner>(FindObjectsInactive.Include);
            playerColliders = player.GetComponentsInChildren<Collider>(true).Where(c => c && !c.isTrigger).ToArray();
            ApplyCrowdMode();
        }

        void OnEnable()
        {
            if (crowd)
            {
                crowd.OnAllPedestriansFinished -= OnCrowdFinished;
                crowd.OnAllPedestriansFinished += OnCrowdFinished;
            }
        }

        void OnDisable()
        {
            if (crowd) crowd.OnAllPedestriansFinished -= OnCrowdFinished;
        }

        // Configure the spawner and hide the old single pedestrian when the crowd is used.
        void ApplyCrowdMode()
        {
            bool crowdOn = UsingCrowd;
            if (crowdOn)
            {
                crowd.totalPedestrians = crowdSize;
                crowd.maxActivePedestrians = Mathf.Max(crowd.maxActivePedestrians, crowdSize);
                crowd.startWhenPlayerEntersDetectionZone = false;   // this scenario starts the crowd itself
            }
            if (pedestrianBody)
            {
                foreach (var r in pedestrianBody.GetComponentsInChildren<Renderer>(true)) r.enabled = !crowdOn;
                foreach (var c in pedestrianBody.GetComponentsInChildren<Collider>(true)) c.enabled = !crowdOn;
            }
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[resetKey].wasPressedThisFrame
                && CurrentPhase != Phase.Ready && CurrentPhase != Phase.WaitingForApproach)
            {
                ResetScenario();
                return;
            }
            if (CurrentPhase != Phase.Crossing && CurrentPhase != Phase.Cleared) return;
            EnsureUI();

            if (CurrentPhase == Phase.Crossing)
            {
                if (UsingCrowd)
                {
                    if (CheckCrowdHazards()) return;
                }
                else
                {
                    bool near = Vector3.Dot(player.transform.position - pedestrianBody.position, crossingCenter.forward) < 2f
                                && Vector3.Distance(player.transform.position, pedestrianBody.position) < 2.2f;
                    if (near && player.SpeedKmh > 1f) { Finish(false, "Unsafe Passing During Crossing"); return; }
                }

                if (ReactionTime == 0 && player.BrakeInputActive) ReactionTime = Time.time - activatedAt;

                float before = Vector3.Dot(stopLine.position - player.transform.position, crossingCenter.forward);
                if (!StoppedBeforeCrossing && before > .1f && before <= maxStopDistanceFromLine && player.SpeedKmh <= 1f)
                {
                    if (stoppedSince < 0) stoppedSince = Time.time;
                    if (Time.time - stoppedSince >= .6f) StoppedBeforeCrossing = true;
                }
                else if (!StoppedBeforeCrossing) stoppedSince = -1f;

                if (StoppedBeforeCrossing && player.SpeedKmh > 2f) { Finish(false, "Unsafe Passing During Crossing"); return; }
            }
            else if (CurrentPhase == Phase.Cleared)
            {
                // Steps 5-7: driver continues, car passes the crossing, then the score appears.
                if (HasPassedCrossing()) { Finish(true, ""); return; }
            }

            if (ui)
            {
                string crossingMsg = StoppedBeforeCrossing
                    ? "WAIT — PEDESTRIAN IS CROSSING"
                    : (player.SpeedKmh <= 1f && DistanceBeforeStopLine() > maxStopDistanceFromLine
                        ? "TOO FAR — MOVE UP TO THE STOP LINE, THEN STOP"
                        : "PEDESTRIANS CROSSING AHEAD — SLOW DOWN");
                message.text = CurrentPhase == Phase.Crossing ? crossingMsg : "CROSSING CLEAR — CONTINUE DRIVING";
                message.color = CurrentPhase == Phase.Cleared ? new Color(.35f, 1f, .6f) : new Color(1f, .8f, .2f);
                metrics.text = "";
                metrics.gameObject.SetActive(false);
            }
        }

        // Returns true if the scenario was finished by a hazard.
        bool CheckCrowdHazards()
        {
            var list = crowd.ActiveList;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (!p) continue;
                Vector3 pos = p.transform.position;

                if (player.SpeedKmh > .5f)
                {
                    foreach (var c in playerColliders)
                    {
                        if (c && c.bounds.SqrDistance(pos) < .09f)
                        {
                            PedestrianCollision = true;
                            Finish(false, "Pedestrian Collision");
                            return true;
                        }
                    }
                }

                bool near = Vector3.Dot(player.transform.position - pos, crossingCenter.forward) < 2f
                            && Vector3.Distance(player.transform.position, pos) < 2.2f;
                if (near && player.SpeedKmh > 1f)
                {
                    Finish(false, "Unsafe Passing During Crossing");
                    return true;
                }
            }
            return false;
        }

        // Driving direction = from the stop line towards the middle of the crossing.
        Vector3 DriveDirection()
        {
            Vector3 center = pedestrianCrossingZone.transform.TransformPoint(pedestrianCrossingZone.center);
            Vector3 d = center - stopLine.position;
            d.y = 0f;
            if (d.sqrMagnitude < .01f)
            {
                d = crossingCenter.forward;
                d.y = 0f;
            }
            return d.sqrMagnitude > .0001f ? d.normalized : Vector3.forward;
        }

        // Metres the car is still before the stop line along the road (negative = already past it).
        float DistanceBeforeStopLine()
        {
            return Vector3.Dot(stopLine.position - player.transform.position, crossingCenter.forward);
        }

        bool HasPassedCrossing()
        {
            Vector3 dir = DriveDirection();

            // exact half-depth of the (possibly rotated) crossing box along the driving direction
            Transform t = pedestrianCrossingZone.transform;
            Vector3 center = t.TransformPoint(pedestrianCrossingZone.center);
            Vector3 half3 = Vector3.Scale(pedestrianCrossingZone.size * .5f, new Vector3(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z)));
            float half = Mathf.Abs(Vector3.Dot(dir, t.right)) * half3.x
                       + Mathf.Abs(Vector3.Dot(dir, t.up)) * half3.y
                       + Mathf.Abs(Vector3.Dot(dir, t.forward)) * half3.z;

            Vector3 pos = player.transform.position;
            float alongCrossing = Vector3.Dot(pos - center, dir);
            if (alongCrossing > half + passMargin) return true;

            // safety net: far enough beyond the stop line
            return Vector3.Dot(pos - stopLine.position, dir) > passFallbackDistance;
        }

        void FixedUpdate()
        {
            if (CurrentPhase != Phase.Crossing) return;

            if (UsingCrowd)
            {
                bool inside = false;
                var list = crowd.ActiveList;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] && pedestrianCrossingZone.bounds.Contains(list[i].transform.position)) { inside = true; break; }
                PedestrianInsideCrossing = inside;
                return;                                           // crowd finish comes from OnCrowdFinished
            }

            PedestrianInsideCrossing = pedestrianCrossingZone.bounds.Contains(pedestrianBody.position);
            var next = Vector3.MoveTowards(pedestrianBody.position, pedestrianEnd.position, pedestrianSpeed * Time.fixedDeltaTime);
            pedestrianBody.MovePosition(next);
            if ((next - pedestrianEnd.position).sqrMagnitude < .0064f)
            {
                pedestrianBody.position = pedestrianEnd.position;
                pedestrianAnimator.speed = 0;
                CompleteCrossing();
            }
        }

        // Step 4: all pedestrians have reached the opposite pavement.
        void OnCrowdFinished()
        {
            if (CurrentPhase != Phase.Crossing) return;
            CompleteCrossing();
        }

        void CompleteCrossing()
        {
            PedestrianMoving = false;
            PedestrianInsideCrossing = false;
            PedestrianCrossedSafely = StoppedBeforeCrossing && !PedestrianCollision;
            CurrentPhase = Phase.Cleared;
            if (!StoppedBeforeCrossing) Finish(false, "Failed to Stop for Pedestrian");
            // otherwise: stay in Cleared until the car passes the crossing (Update -> HasPassedCrossing)
        }

        public void ArmScenario()
        {
            gameObject.SetActive(true);
            if (!enabled) enabled = true;
            participantRoot.SetActive(true);
            ResetScenario();
        }

        public void DisarmScenario()
        {
            CurrentPhase = Phase.Ready;
            PedestrianMoving = false;
            if (crowd) crowd.ResetCrowd();
            if (pedestrianAnimator) pedestrianAnimator.speed = 0;
            if (ui) ui.gameObject.SetActive(false);
            if (participantRoot) participantRoot.SetActive(false);
        }

        public void ResetScenario()
        {
            CurrentPhase = Phase.WaitingForApproach;
            PedestrianMoving = PedestrianInsideCrossing = StoppedBeforeCrossing = PedestrianCollision = PedestrianCrossedSafely = Passed = false;
            ReactionTime = InitialSpeedKmh = 0;
            FailureReason = "";
            activatedAt = stoppedSince = 0;
            stoppedSince = -1;
            scenarioStartedAt = Time.time;

            if (crowd) crowd.ResetCrowd();
            ApplyCrowdMode();

            if (player)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
                player.Body.position = playerStart.position;
                player.Body.rotation = playerStart.rotation;
                player.transform.SetPositionAndRotation(playerStart.position, playerStart.rotation);
                Physics.SyncTransforms();
                player.enabled = true;
            }
            if (pedestrianBody)
            {
                pedestrianBody.position = pedestrianStart.position;
                pedestrianBody.rotation = pedestrianStart.rotation;
                pedestrianBody.transform.SetPositionAndRotation(pedestrianStart.position, pedestrianStart.rotation);
            }
            if (pedestrianAnimator)
            {
                pedestrianAnimator.Rebind();
                pedestrianAnimator.Update(0);
                pedestrianAnimator.Play("Walk", 0, 0);
                pedestrianAnimator.speed = 0;
            }
            if (resultPanel) resultPanel.SetActive(false);
            if (message) message.gameObject.SetActive(true);
            if (metrics) metrics.color = new Color(.3f, 1f, .55f);
            if (ui) ui.gameObject.SetActive(false);
        }

        public void DetectPlayer(Collider other, bool approach)
        {
            if (CurrentPhase != Phase.WaitingForApproach && CurrentPhase != Phase.Crossing && CurrentPhase != Phase.Cleared) return;
            if (!IsPlayer(other)) return;
            if (approach) { if (CurrentPhase == Phase.WaitingForApproach && DistanceBeforeStopLine() <= approachTriggerDistance) StartCrossing(); }
            else if (CurrentPhase == Phase.Crossing && !StoppedBeforeCrossing) Finish(false, "Failed to Stop for Pedestrian");
        }

        void StartCrossing()
        {
            CurrentPhase = Phase.Crossing;
            activatedAt = Time.time;
            InitialSpeedKmh = player.SpeedKmh;
            ReactionTime = 0;
            PedestrianMoving = true;
            EnsureUI();
            ui.gameObject.SetActive(true);

            if (UsingCrowd) crowd.BeginCrossing();               // step 2: six pedestrians start crossing
            else pedestrianAnimator.speed = 1;                    // fallback: original single pedestrian
        }

        public void RegisterCollision(GameObject other)
        {
            if (CurrentPhase != Phase.Crossing || !IsPlayer(other)) return;
            PedestrianCollision = true;
            Finish(false, "Pedestrian Collision");
        }

        bool IsPlayer(Collider c) => c && (c.attachedRigidbody == player.Body || c.transform.root == player.transform.root);
        bool IsPlayer(GameObject go) => go && (go == player.gameObject || go.transform.root == player.transform.root || go.GetComponentInParent<Rigidbody>() == player.Body);

        void Finish(bool pass, string reason)
        {
            if (CurrentPhase == Phase.Result) return;
            Passed = pass;
            FailureReason = reason;
            CurrentPhase = Phase.Result;
            PedestrianMoving = false;
            pedestrianAnimator.speed = 0;
            player.Body.linearVelocity = Vector3.zero;
            player.Body.angularVelocity = Vector3.zero;
            player.Body.isKinematic = true;
            player.enabled = false;

            EnsureUI();
            ui.gameObject.SetActive(true);
            message.gameObject.SetActive(false);
            resultPanel.SetActive(true);

            string outcome = pass ? "PEDESTRIANS GIVEN WAY" : reason switch
            {
                "Pedestrian Collision" => "COLLISION DETECTED",
                "Failed to Stop for Pedestrian" => "FAILED TO STOP FOR PEDESTRIANS",
                "Unsafe Passing During Crossing" => "UNSAFE PASSING DURING CROSSING",
                _ => string.IsNullOrEmpty(reason) ? "INCIDENT" : reason.ToUpperInvariant()
            };
            string reaction = ReactionTime > 0f ? $"{ReactionTime:0.00} seconds" : "NOT APPLIED";
            metrics.text = $"PEDESTRIAN CROSSING\n{outcome}\n\nReaction Time: {reaction}\nScore: {ComputeScore()}\nStatus: {(pass ? "Passed" : "Incident")}";
            metrics.color = pass ? new Color(.3f, 1f, .55f) : new Color(1f, .38f, .38f);
            metrics.gameObject.SetActive(true);
            retry.gameObject.SetActive(true);
            change.gameObject.SetActive(true);

            TrainingResultReporter.ReportCompleted("Pedestrian Crossing", pass ? "PASS" : "FAIL", scenarioStartedAt >= 0 ? Mathf.Max(0f, Time.time - scenarioStartedAt) : -1f, ReactionTime, ComputeScore());        }

        // Score out of 100: reaction (30), stopped before the crossing (40), waited safely (20), drove on after it cleared (10). Collision = 0.
        int ComputeScore()
        {
            if (PedestrianCollision) return 0;
            float score = 0f;
            if (ReactionTime > 0f) score += 30f * Mathf.Clamp01((3f - ReactionTime) / 2f);   // full marks at 1 s or faster, none at 3 s or slower
            if (StoppedBeforeCrossing) score += 40f;
            if (PedestrianCrossedSafely) score += 20f;
            if (Passed) score += 10f;
            return Mathf.Clamp(Mathf.RoundToInt(score), 0, 100);
        }

        void EnsureUI()
        {
            if (ui) return;
            var go = new GameObject("Reference Crossing Result UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            ui = go.GetComponent<Canvas>();
            ui.renderMode = RenderMode.ScreenSpaceOverlay;
            ui.sortingOrder = 710;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            message = MakeText(go.transform, "Scenario Message", 26, new Vector2(0, -32), new Vector2(900, 75));

            resultPanel = new GameObject("Result Panel", typeof(RectTransform), typeof(Image));
            resultPanel.transform.SetParent(go.transform, false);
            var panelRect = resultPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(.5f, .5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(860, 690);
            resultPanel.GetComponent<Image>().color = new Color(.025f, .04f, .075f, .97f);

            metrics = MakeText(resultPanel.transform, "Result Details", 31, Vector2.zero, new Vector2(720, 470));
            metrics.fontSize = 30;
            metrics.fontStyle = FontStyle.Normal;
            metrics.lineSpacing = 1.12f;
            var metricsRect = metrics.rectTransform;
            metricsRect.anchorMin = new Vector2(.05f, .22f);
            metricsRect.anchorMax = new Vector2(.95f, .96f);
            metricsRect.offsetMin = metricsRect.offsetMax = Vector2.zero;
            metrics.gameObject.SetActive(false);

            retry = MakeButton(resultPanel.transform, "TRY AGAIN (T)", new Vector2(-190, -280));
            retry.onClick.AddListener(ResetScenario);
            change = MakeButton(resultPanel.transform, "CHANGE SCENARIO", new Vector2(190, -280));
            change.onClick.AddListener(() =>
            {
                DisarmScenario();
                FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include)?.ReturnToScenarioSelection();
            });
            resultPanel.SetActive(false);
        }

        Text MakeText(Transform p, string name, int size, Vector2 pos, Vector2 dimensions)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(p, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
            r.anchoredPosition = pos;
            r.sizeDelta = dimensions;
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            return t;
        }

        Button MakeButton(Transform p, string label, Vector2 pos)
        {
            var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(p, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
            r.anchoredPosition = pos;
            r.sizeDelta = new Vector2(350, 76);
            go.GetComponent<Image>().color = new Color(.16f, .43f, .82f);
            var t = MakeText(go.transform, "Label", 23, Vector2.zero, new Vector2(330, 70));
            t.text = label;
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            return go.GetComponent<Button>();
        }
    }

    public sealed class ReferenceCrossingZoneRelay : MonoBehaviour
    {
        public ReferencePedestrianCrossingScenario scenario;
        public bool approach;
        void OnTriggerEnter(Collider other) { if (scenario) scenario.DetectPlayer(other, approach); }
        void OnTriggerStay(Collider other) { if (scenario) scenario.DetectPlayer(other, approach); }
    }

    public sealed class ReferencePedestrianCollisionRelay : MonoBehaviour
    {
        public ReferencePedestrianCrossingScenario scenario;
        void OnCollisionEnter(Collision c) { if (scenario) scenario.RegisterCollision(c.gameObject); }
    }
}