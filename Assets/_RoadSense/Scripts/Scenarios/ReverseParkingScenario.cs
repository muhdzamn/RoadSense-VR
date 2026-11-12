<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
using System;
using System.Linq;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class ReverseParkingScenario : MonoBehaviour
    {
        public enum Phase { Ready, Running, Result }
<<<<<<< HEAD
=======

>>>>>>> parent of 2b12e44 (Revert "Updates")
        [Header("References")]
        public BeginnerPorsche player;
        public Transform spawnPoint, targetParkingSpace;
        public GameObject participantRoot, boundaryRoot;
        public ReverseParkingCompletionDetector completionDetector;
        public ReverseParkingObstacleDetector obstacleDetector;
        public Transform resultUiRoot;
        public Canvas resultCanvas;
        public GameObject resultPanel;
        public Text resultText, timerText;
<<<<<<< HEAD
        [Header("Evaluation")]
        public Vector2 baySize = new Vector2(1.07f, 1.17f);
        public float holdSeconds = 2f, stoppedSpeedKmh = 1f;
        public float maximumAlignmentDegrees = 35f, boundaryTolerance = .04f;
        public Phase CurrentPhase { get; private set; }
=======

        [Header("Evaluation")]
        public Vector2 baySize = new Vector2(1.07f, 1.17f);
        public float holdSeconds = 2f;
        public float stoppedSpeedKmh = 1f;
        public float maximumAlignmentDegrees = 35f;
        public float boundaryTolerance = .04f;

        [Header("Scoring")]
        public int parkingAccuracyPoints = 50;
        public int boundaryPoints = 20;
        public int collisionFreePoints = 20;
        public int reverseManeuverPoints = 10;

        public Phase CurrentPhase { get; private set; }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public bool ParkingLineCollision { get; private set; }
        public bool BoundaryViolation { get; private set; }
        public bool ObstacleCollision { get; private set; }
        public string LastObstacleName { get; private set; }
        public bool ParkingPositionCorrect { get; private set; }
        public bool Passed { get; private set; }
<<<<<<< HEAD
        public float ElapsedSeconds { get; private set; }
=======

        public float ElapsedSeconds { get; private set; }
        public float ReactionTime { get; private set; } = -1f;
        public int Score { get; private set; }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        public bool FullyInside { get; private set; }
        public bool SubstantiallyInside { get; private set; }
        public bool ReverseParkingCompleted { get; private set; }
        public bool PlayerInTargetZone { get; set; }
        public int InsideCornerCount { get; private set; }
        public float AlignmentDegrees { get; private set; }
<<<<<<< HEAD
        float startedAt, validStopSince = -1f, invalidStopSince = -1f;
        bool initialized, playerWasKinematic;

        void Awake() { Initialize(); if (initialized) DisarmScenario(); }
        void Initialize()
        {
            if (initialized) return;
            if (!player) player = FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!player || !spawnPoint || !targetParkingSpace || !participantRoot || !boundaryRoot || !completionDetector || !obstacleDetector)
            { Debug.LogError("Reverse Parking references are incomplete.", this); enabled = false; return; }
            playerWasKinematic = player.Body.isKinematic;
            var relay = player.GetComponent<ReverseParkingObstacleRelay>();
            if (!relay) relay = player.gameObject.AddComponent<ReverseParkingObstacleRelay>();
            relay.scenario = this;
            obstacleDetector.scenario = this; completionDetector.scenario = this;
            EnsureUI(); initialized = true;
        }
        void Update()
        {
            if (!initialized || CurrentPhase != Phase.Running) return;
            ElapsedSeconds = Time.time - startedAt;
            if (timerText) timerText.text = $"REVERSE PARK INTO THE GREEN BAY   {ElapsedSeconds:0.00} s";
            if (player.ForwardSpeed < -.15f) ReverseParkingCompleted = true;
            Evaluate();
        }
        void Evaluate()
        {
            EvaluateContainment();
            float alignment = Mathf.Abs(Mathf.DeltaAngle(targetParkingSpace.eulerAngles.y, player.transform.eulerAngles.y));
            if (alignment > 90f) alignment = 180f - alignment;
            AlignmentDegrees = alignment;
            bool stopped = player.SpeedKmh <= stoppedSpeedKmh;
            bool valid = SubstantiallyInside && alignment <= maximumAlignmentDegrees && !ObstacleCollision;
            if (stopped && valid)
            {
                invalidStopSince = -1f;
                if (validStopSince < 0f) validStopSince = Time.time;
                if (Time.time - validStopSince >= holdSeconds) { ParkingPositionCorrect = true; Finish(true); }
                return;
            }
            validStopSince = -1f;
            bool nearTarget = PlayerInTargetZone || Mathf.Abs(targetParkingSpace.InverseTransformPoint(player.transform.position).x) < baySize.x && Mathf.Abs(targetParkingSpace.InverseTransformPoint(player.transform.position).z) < baySize.y;
            if (stopped && nearTarget)
            {
                if (invalidStopSince < 0f) invalidStopSince = Time.time;
                if (Time.time - invalidStopSince >= holdSeconds)
                {
                    BoundaryViolation = ParkingLineCollision = !SubstantiallyInside;
                    ParkingPositionCorrect = false; Finish(false);
                }
            }
            else invalidStopSince = -1f;
        }
        void EvaluateContainment()
        {
            var collider = player.GetComponent<BoxCollider>();
            if (!collider) { FullyInside = SubstantiallyInside = false; InsideCornerCount = 0; return; }
            Vector3 c = collider.center, e = collider.size * .5f;
            Vector3[] corners = { c + new Vector3(-e.x, 0, -e.z), c + new Vector3(-e.x, 0, e.z), c + new Vector3(e.x, 0, -e.z), c + new Vector3(e.x, 0, e.z) };
            InsideCornerCount = 0; FullyInside = true;
            foreach (var corner in corners)
            {
                Vector3 local = targetParkingSpace.InverseTransformPoint(collider.transform.TransformPoint(corner));
                bool inside = Mathf.Abs(local.x) <= baySize.x * .5f + boundaryTolerance && Mathf.Abs(local.z) <= baySize.y * .5f + boundaryTolerance;
                if (inside) InsideCornerCount++; else FullyInside = false;
            }
            Vector3 center = targetParkingSpace.InverseTransformPoint(collider.transform.TransformPoint(c));
            SubstantiallyInside = InsideCornerCount >= 3 && Mathf.Abs(center.x) <= baySize.x * .5f && Mathf.Abs(center.z) <= baySize.y * .5f;
        }
        public void StartScenario()
        {
            Initialize(); if (!initialized) return;
            participantRoot.SetActive(true); boundaryRoot.SetActive(true); completionDetector.gameObject.SetActive(true);
            player.enabled = false; player.Body.isKinematic = false;
            player.ResetVehicle();
            player.Body.isKinematic = playerWasKinematic;
            player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero;
            player.Body.position = spawnPoint.position; player.Body.rotation = spawnPoint.rotation;
            player.transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
            foreach (var wheel in player.wheels) if (wheel) { wheel.motorTorque = 0f; wheel.brakeTorque = 2200f; wheel.steerAngle = 0f; }
            ParkingLineCollision = BoundaryViolation = ObstacleCollision = ParkingPositionCorrect = Passed = FullyInside = SubstantiallyInside = ReverseParkingCompleted = PlayerInTargetZone = false;
            InsideCornerCount = 0; ElapsedSeconds = 0f; validStopSince = invalidStopSince = -1f; LastObstacleName = "";
            CurrentPhase = Phase.Running; startedAt = Time.time;
            if (resultCanvas) resultCanvas.gameObject.SetActive(true);
            if (resultPanel) resultPanel.SetActive(false);
            if (timerText) timerText.gameObject.SetActive(true);
            Physics.SyncTransforms(); player.enabled = true;
        }
        public void ResetScenario() => StartScenario();
        public void DisarmScenario()
        {
            if (!initialized) return;
            CurrentPhase = Phase.Ready; validStopSince = invalidStopSince = -1f;
            if (participantRoot) participantRoot.SetActive(false);
            if (boundaryRoot) boundaryRoot.SetActive(false);
            if (completionDetector) completionDetector.gameObject.SetActive(false);
            if (resultCanvas) resultCanvas.gameObject.SetActive(false);
            if (player && player.Body)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero;
            }
        }
        public void RegisterParkingLine(Collider other) { /* Temporary manoeuvring contact is intentionally not a failure. */ }
        public void RegisterObstacle(Collision collision)
        {
            if (CurrentPhase != Phase.Running || Time.time - startedAt < 1f || collision == null || IsGround(collision.collider)) return;
            ObstacleCollision = true; LastObstacleName = collision.collider ? collision.collider.name : "Unknown"; Finish(false);
        }
        static bool IsGround(Collider collider)
        {
            if (!collider || collider.isTrigger) return true;
            for (var t = collider.transform; t; t = t.parent)
            {
                int layer = t.gameObject.layer;
                if (layer == LayerMask.NameToLayer("Road") || layer == LayerMask.NameToLayer("Terrain")) return true;
                string n = t.name.ToLowerInvariant();
                if (n == "road" || n == "terrain" || n == "parkinglot" || n == "pave" || n.Contains("parkingsurfacesupport") || n.Contains("greenhighlight") || n.Contains("vegetation")) return true;
                var renderer = t.GetComponent<Renderer>();
                var texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "";
                if (texture.StartsWith("FL_Road", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
        void Finish(bool pass)
        {
            if (CurrentPhase == Phase.Result) return;
            ElapsedSeconds = Time.time - startedAt; Passed = pass; CurrentPhase = Phase.Result;
            if (!pass) ParkingPositionCorrect = false;
            player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.isKinematic = true; player.enabled = false;
            if (timerText) timerText.gameObject.SetActive(false);
            EnsureUI(); resultCanvas.gameObject.SetActive(true); resultPanel.SetActive(true);
            resultText.text = $"REVERSE PARKING\n\nParking Time: {ElapsedSeconds:0.00} s\nTarget Parking: {(ParkingPositionCorrect ? "SUCCESS" : "FAILED")}\nBoundary Violation: {(BoundaryViolation ? "YES" : "NO")}\nObstacle Collision: {(ObstacleCollision ? "YES" : "NO")}\n\nRESULT: {(Passed ? "PASS" : "FAIL")}";
            resultText.color = Passed ? new Color(.3f, 1f, .55f) : new Color(1f, .38f, .38f);
            TrainingResultReporter.ReportCompleted("Reverse Parking", Passed ? "PASS" : "FAIL", ElapsedSeconds);
        }
        public void ChangeScenario() { DisarmScenario(); var menu = FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include); if (menu) menu.ReturnToScenarioSelection(); }

        public void EnsureUI()
        {
            if (resultCanvas && resultText && resultPanel && timerText) { WireButtons(); return; }
            var parent = resultUiRoot ? resultUiRoot : transform;
            var go = new GameObject("Reverse Parking Result Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false); resultCanvas = go.GetComponent<Canvas>(); resultCanvas.renderMode = RenderMode.ScreenSpaceOverlay; resultCanvas.sortingOrder = 730;
            var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            timerText = MakeText(go.transform, "Timer", 27, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, -45), new Vector2(1250, 70)); timerText.color = Color.white;
            resultPanel = new GameObject("Result Panel", typeof(RectTransform), typeof(Image)); resultPanel.transform.SetParent(go.transform, false);
            var rect = resultPanel.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.sizeDelta = new Vector2(800, 620); resultPanel.GetComponent<Image>().color = new Color(.025f, .04f, .075f, .97f);
            resultText = MakeText(resultPanel.transform, "Result", 31, new Vector2(.05f, .22f), new Vector2(.95f, .95f), Vector2.zero, Vector2.zero); resultText.rectTransform.offsetMin = resultText.rectTransform.offsetMax = Vector2.zero;
            MakeButton(resultPanel.transform, "TRY AGAIN", new Vector2(-180, -245), StartScenario);
            MakeButton(resultPanel.transform, "CHANGE SCENARIO", new Vector2(180, -245), ChangeScenario);
            resultPanel.SetActive(false); go.SetActive(false);
        }
        static Text MakeText(Transform parent, string name, int size, Vector2 min, Vector2 max, Vector2 position, Vector2 dimensions)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = min; rect.anchorMax = max; rect.pivot = min; rect.anchoredPosition = position; rect.sizeDelta = dimensions;
            var text = go.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = size; text.fontStyle = FontStyle.Bold; text.alignment = TextAnchor.MiddleCenter; text.color = Color.white; return text;
        }
        static Button MakeButton(Transform parent, string label, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = new Vector2(330, 76); go.GetComponent<Image>().color = new Color(.16f, .43f, .82f);
            var button = go.GetComponent<Button>(); button.onClick.AddListener(action);
            var text = MakeText(go.transform, "Label", 22, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero); text.text = label; text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero; return button;
        }
=======

        float startedAt;
        float validStopSince = -1f;
        float invalidStopSince = -1f;

        bool initialized;
        bool playerWasKinematic;
        bool reactionRecorded;

        void Awake()
        {
            Initialize();

            if (initialized)
                DisarmScenario();
        }

        void Initialize()
        {
            if (initialized) return;

            if (!player)
                player = FindAnyObjectByType<BeginnerPorsche>(
                    FindObjectsInactive.Include
                );

            if (!player || !spawnPoint || !targetParkingSpace ||
                !participantRoot || !boundaryRoot ||
                !completionDetector || !obstacleDetector)
            {
                Debug.LogError(
                    "Reverse Parking references are incomplete.", this
                );

                enabled = false;
                return;
            }

            playerWasKinematic = player.Body.isKinematic;

            var relay = player.GetComponent<ReverseParkingObstacleRelay>();

            if (!relay)
                relay = player.gameObject.AddComponent<ReverseParkingObstacleRelay>();

            relay.scenario = this;

            obstacleDetector.scenario = this;
            completionDetector.scenario = this;

            EnsureUI();

            initialized = true;
        }

        void Update()
        {
            if (!initialized || CurrentPhase != Phase.Running)
                return;

            ElapsedSeconds = Time.time - startedAt;

            if (timerText)
                timerText.text =
                    $"REVERSE PARK INTO THE GREEN BAY   {ElapsedSeconds:0.00} s";

            // Record the driver's first control input.
            if (!reactionRecorded && HasPlayerReacted())
            {
                ReactionTime = Mathf.Max(0f, Time.time - startedAt);
                reactionRecorded = true;
            }

            if (player.ForwardSpeed < -.15f)
                ReverseParkingCompleted = true;

            Evaluate();
        }

        bool HasPlayerReacted()
        {
            return Mathf.Abs(player.Drive) > .05f ||
                   Mathf.Abs(player.Steering) > .05f ||
                   player.BrakeInputActive ||
                   player.ReverseGearSelected;
        }

        void Evaluate()
        {
            EvaluateContainment();

            float alignment = Mathf.Abs(
                Mathf.DeltaAngle(
                    targetParkingSpace.eulerAngles.y,
                    player.transform.eulerAngles.y
                )
            );

            if (alignment > 90f)
                alignment = 180f - alignment;

            AlignmentDegrees = alignment;

            bool stopped = player.SpeedKmh <= stoppedSpeedKmh;

            bool valid =
                SubstantiallyInside &&
                alignment <= maximumAlignmentDegrees &&
                !ObstacleCollision;

            if (stopped && valid)
            {
                invalidStopSince = -1f;

                if (validStopSince < 0f)
                    validStopSince = Time.time;

                if (Time.time - validStopSince >= holdSeconds)
                {
                    ParkingPositionCorrect = true;
                    Finish(true);
                }

                return;
            }

            validStopSince = -1f;

            bool nearTarget =
                PlayerInTargetZone ||
                Mathf.Abs(targetParkingSpace.InverseTransformPoint(
                    player.transform.position
                ).x) < baySize.x &&
                Mathf.Abs(targetParkingSpace.InverseTransformPoint(
                    player.transform.position
                ).z) < baySize.y;

            if (stopped && nearTarget)
            {
                if (invalidStopSince < 0f)
                    invalidStopSince = Time.time;

                if (Time.time - invalidStopSince >= holdSeconds)
                {
                    BoundaryViolation = ParkingLineCollision =
                        !SubstantiallyInside;

                    ParkingPositionCorrect = false;

                    Finish(false);
                }
            }
            else
            {
                invalidStopSince = -1f;
            }
        }

        void EvaluateContainment()
        {
            var collider = player.GetComponent<BoxCollider>();

            if (!collider)
            {
                FullyInside = SubstantiallyInside = false;
                InsideCornerCount = 0;
                return;
            }

            Vector3 c = collider.center;
            Vector3 e = collider.size * .5f;

            Vector3[] corners =
            {
                c + new Vector3(-e.x, 0, -e.z),
                c + new Vector3(-e.x, 0, e.z),
                c + new Vector3(e.x, 0, -e.z),
                c + new Vector3(e.x, 0, e.z)
            };

            InsideCornerCount = 0;
            FullyInside = true;

            foreach (var corner in corners)
            {
                Vector3 local = targetParkingSpace.InverseTransformPoint(
                    collider.transform.TransformPoint(corner)
                );

                bool inside =
                    Mathf.Abs(local.x) <= baySize.x * .5f + boundaryTolerance &&
                    Mathf.Abs(local.z) <= baySize.y * .5f + boundaryTolerance;

                if (inside)
                    InsideCornerCount++;
                else
                    FullyInside = false;
            }

            Vector3 center = targetParkingSpace.InverseTransformPoint(
                collider.transform.TransformPoint(c)
            );

            SubstantiallyInside =
                InsideCornerCount >= 3 &&
                Mathf.Abs(center.x) <= baySize.x * .5f &&
                Mathf.Abs(center.z) <= baySize.y * .5f;
        }

        public void StartScenario()
        {
            Initialize();

            if (!initialized) return;

            participantRoot.SetActive(true);
            boundaryRoot.SetActive(true);
            completionDetector.gameObject.SetActive(true);

            player.enabled = false;
            player.Body.isKinematic = false;

            player.ResetVehicle();

            player.Body.isKinematic = playerWasKinematic;
            player.Body.linearVelocity = Vector3.zero;
            player.Body.angularVelocity = Vector3.zero;

            player.Body.position = spawnPoint.position;
            player.Body.rotation = spawnPoint.rotation;

            player.transform.SetPositionAndRotation(
                spawnPoint.position,
                spawnPoint.rotation
            );

            foreach (var wheel in player.wheels)
            {
                if (wheel)
                {
                    wheel.motorTorque = 0f;
                    wheel.brakeTorque = 2200f;
                    wheel.steerAngle = 0f;
                }
            }

            ParkingLineCollision = false;
            BoundaryViolation = false;
            ObstacleCollision = false;
            ParkingPositionCorrect = false;
            Passed = false;
            FullyInside = false;
            SubstantiallyInside = false;
            ReverseParkingCompleted = false;
            PlayerInTargetZone = false;

            InsideCornerCount = 0;
            ElapsedSeconds = 0f;
            ReactionTime = -1f;
            Score = 0;

            reactionRecorded = false;

            validStopSince = -1f;
            invalidStopSince = -1f;
            LastObstacleName = "";

            CurrentPhase = Phase.Running;
            startedAt = Time.time;

            if (resultCanvas)
                resultCanvas.gameObject.SetActive(true);

            if (resultPanel)
                resultPanel.SetActive(false);

            if (timerText)
                timerText.gameObject.SetActive(true);

            Physics.SyncTransforms();

            player.enabled = true;
        }

        public void ResetScenario()
        {
            StartScenario();
        }

        public void DisarmScenario()
        {
            if (!initialized) return;

            CurrentPhase = Phase.Ready;
            validStopSince = invalidStopSince = -1f;

            if (participantRoot)
                participantRoot.SetActive(false);

            if (boundaryRoot)
                boundaryRoot.SetActive(false);

            if (completionDetector)
                completionDetector.gameObject.SetActive(false);

            if (resultCanvas)
                resultCanvas.gameObject.SetActive(false);

            if (player && player.Body)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
            }
        }

        public void RegisterParkingLine(Collider other)
        {
            // Temporary manoeuvring contact is intentionally not a failure.
        }

        public void RegisterObstacle(Collision collision)
        {
            if (CurrentPhase != Phase.Running ||
                Time.time - startedAt < 1f ||
                collision == null ||
                IsGround(collision.collider))
                return;

            ObstacleCollision = true;

            LastObstacleName = collision.collider
                ? collision.collider.name
                : "Unknown";

            Finish(false);
        }

        static bool IsGround(Collider collider)
        {
            if (!collider || collider.isTrigger)
                return true;

            for (var t = collider.transform; t; t = t.parent)
            {
                int layer = t.gameObject.layer;

                if (layer == LayerMask.NameToLayer("Road") ||
                    layer == LayerMask.NameToLayer("Terrain"))
                    return true;

                string n = t.name.ToLowerInvariant();

                if (n == "road" || n == "terrain" ||
                    n == "parkinglot" || n == "pave" ||
                    n.Contains("parkingsurfacesupport") ||
                    n.Contains("greenhighlight") ||
                    n.Contains("vegetation"))
                    return true;

                var renderer = t.GetComponent<Renderer>();

                var texture =
                    renderer && renderer.sharedMaterial &&
                    renderer.sharedMaterial.mainTexture
                        ? renderer.sharedMaterial.mainTexture.name
                        : "";

                if (texture.StartsWith(
                    "FL_Road",
                    StringComparison.OrdinalIgnoreCase
                ))
                    return true;
            }

            return false;
        }

        void CalculateScore()
        {
            Score = 0;

            // Correct parking position: 50 points.
            if (ParkingPositionCorrect)
                Score += parkingAccuracyPoints;

            // No boundary violation: 20 points.
            if (!BoundaryViolation && !ParkingLineCollision)
                Score += boundaryPoints;

            // No obstacle collision: 20 points.
            if (!ObstacleCollision)
                Score += collisionFreePoints;

            // Reverse manoeuvre completed: 10 points.
            if (ReverseParkingCompleted)
                Score += reverseManeuverPoints;

            Score = Mathf.Clamp(Score, 0, 100);
        }

        void Finish(bool pass)
        {
            if (CurrentPhase == Phase.Result)
                return;

            ElapsedSeconds = Time.time - startedAt;
            Passed = pass;
            CurrentPhase = Phase.Result;

            if (!pass)
                ParkingPositionCorrect = false;

            CalculateScore();

            player.Body.linearVelocity = Vector3.zero;
            player.Body.angularVelocity = Vector3.zero;
            player.Body.isKinematic = true;
            player.enabled = false;

            if (timerText)
                timerText.gameObject.SetActive(false);

            EnsureUI();

            resultCanvas.gameObject.SetActive(true);
            resultPanel.SetActive(true);

            string reactionDisplay =
                ReactionTime >= 0f
                    ? $"{ReactionTime:0.00} s"
                    : "N/A";

            string status = Passed ? "Passed" : "Incident";

            resultText.text =
                $"REVERSE PARKING TEST\n\n" +
                $"Reaction Time: {reactionDisplay}\n\n" +
                $"Score (/100): {Score}\n\n" +
                $"Status: {status}";

            resultText.color = Passed
                ? new Color(.3f, 1f, .55f)
                : new Color(1f, .38f, .38f);

            TrainingResultReporter.ReportCompleted(
                "Reverse Parking",
                Passed ? "PASS" : "FAIL",
                ElapsedSeconds
            );
        }

        public void ChangeScenario()
        {
            DisarmScenario();

            var menu = FindAnyObjectByType<ScenarioSelectionSystem>(
                FindObjectsInactive.Include
            );

            if (menu)
                menu.ReturnToScenarioSelection();
        }

        public void EnsureUI()
        {
            if (resultCanvas && resultText && resultPanel && timerText)
            {
                WireButtons();
                return;
            }

            var parent = resultUiRoot ? resultUiRoot : transform;

            var go = new GameObject(
                "Reverse Parking Result Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster)
            );

            go.transform.SetParent(parent, false);

            resultCanvas = go.GetComponent<Canvas>();
            resultCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            resultCanvas.sortingOrder = 730;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            timerText = MakeText(
                go.transform,
                "Timer",
                27,
                new Vector2(.5f, 1f),
                new Vector2(.5f, 1f),
                new Vector2(0, -45),
                new Vector2(1250, 70)
            );

            timerText.color = Color.white;

            resultPanel = new GameObject(
                "Result Panel",
                typeof(RectTransform),
                typeof(Image)
            );

            resultPanel.transform.SetParent(go.transform, false);

            var rect = resultPanel.GetComponent<RectTransform>();

            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(800, 620);

            resultPanel.GetComponent<Image>().color =
                new Color(.025f, .04f, .075f, .97f);

            resultText = MakeText(
                resultPanel.transform,
                "Result",
                31,
                new Vector2(.05f, .22f),
                new Vector2(.95f, .95f),
                Vector2.zero,
                Vector2.zero
            );

            resultText.rectTransform.offsetMin =
                resultText.rectTransform.offsetMax = Vector2.zero;

            MakeButton(
                resultPanel.transform,
                "TRY AGAIN",
                new Vector2(-180, -245),
                StartScenario
            );

            MakeButton(
                resultPanel.transform,
                "CHANGE SCENARIO",
                new Vector2(180, -245),
                ChangeScenario
            );

            resultPanel.SetActive(false);
            go.SetActive(false);
        }

        static Text MakeText(
            Transform parent,
            string name,
            int size,
            Vector2 min,
            Vector2 max,
            Vector2 position,
            Vector2 dimensions
        )
        {
            var go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Text)
            );

            go.transform.SetParent(parent, false);

            var rect = go.GetComponent<RectTransform>();

            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = min;
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;

            var text = go.GetComponent<Text>();

            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;

            return text;
        }

        static Button MakeButton(
            Transform parent,
            string label,
            Vector2 position,
            UnityEngine.Events.UnityAction action
        )
        {
            var go = new GameObject(
                label + " Button",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button)
            );

            go.transform.SetParent(parent, false);

            var rect = go.GetComponent<RectTransform>();

            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(330, 76);

            go.GetComponent<Image>().color =
                new Color(.16f, .43f, .82f);

            var button = go.GetComponent<Button>();
            button.onClick.AddListener(action);

            var text = MakeText(
                go.transform,
                "Label",
                22,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero
            );

            text.text = label;
            text.rectTransform.offsetMin =
                text.rectTransform.offsetMax = Vector2.zero;

            return button;
        }

>>>>>>> parent of 2b12e44 (Revert "Updates")
        void WireButtons()
        {
            foreach (var button in resultCanvas.GetComponentsInChildren<Button>(true))
            {
<<<<<<< HEAD
                if (button.name == "TRY AGAIN Button") { button.onClick.RemoveListener(StartScenario); button.onClick.AddListener(StartScenario); }
                else if (button.name == "CHANGE SCENARIO Button") { button.onClick.RemoveListener(ChangeScenario); button.onClick.AddListener(ChangeScenario); }
            }
        }
#if UNITY_EDITOR
        public void TestLineFail() { BoundaryViolation = ParkingLineCollision = true; Finish(false); }
        public void TestObstacleFail() { ObstacleCollision = true; Finish(false); }
        public void TestPass() { ParkingPositionCorrect = true; Finish(true); }
=======
                if (button.name == "TRY AGAIN Button")
                {
                    button.onClick.RemoveListener(StartScenario);
                    button.onClick.AddListener(StartScenario);
                }
                else if (button.name == "CHANGE SCENARIO Button")
                {
                    button.onClick.RemoveListener(ChangeScenario);
                    button.onClick.AddListener(ChangeScenario);
                }
            }
        }

#if UNITY_EDITOR
        public void TestLineFail()
        {
            BoundaryViolation = ParkingLineCollision = true;
            Finish(false);
        }

        public void TestObstacleFail()
        {
            ObstacleCollision = true;
            Finish(false);
        }

        public void TestPass()
        {
            ParkingPositionCorrect = true;
            Finish(true);
        }
>>>>>>> parent of 2b12e44 (Revert "Updates")
#endif
    }
}
