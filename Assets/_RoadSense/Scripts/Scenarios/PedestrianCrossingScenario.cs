using System;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class PedestrianCrossingScenario : MonoBehaviour
    {
        public enum Phase { Ready, Crossing, Result }

        [Header("Scene References")]
        public BeginnerPorsche player;
        public Transform playerStart, crossingCenter, stopLine, pedestrianStart, pedestrianEnd;
        public Rigidbody pedestrianBody;
        public Animator pedestrianAnimator;
        public BoxCollider approachTrigger, conflictZone;
        public GameObject participantRoot;

        [Header("Tuning")]
        public float pedestrianSpeed = 1.35f;
        public float triggerMinimumSpeedKmh = 2f;
        public float stoppedSpeedKmh = 1f;
        public float stopHoldSeconds = .6f;
        public float crossingClearance = .08f;
        public float timeoutSeconds = 20f;
        public Key resetKey = Key.R;

        public Phase CurrentPhase { get; private set; } = Phase.Ready;
        public bool IsArmed { get; private set; }
        public bool Activated { get; private set; }
        public bool Yielded { get; private set; }
        public bool PedestrianCleared { get; private set; }
        public bool UnsafeEntry { get; private set; }
        public bool Collision { get; private set; }
        public bool Passed { get; private set; }
        public string Status => CurrentPhase == Phase.Result ? (Passed ? "PASSED" : "FAILED") : Activated ? "PEDESTRIAN CROSSING" : "READY";

        Vector3 playerInitialPosition;
        Quaternion playerInitialRotation;
        bool playerWasKinematic;
        float activatedAt, stoppedSince = -1f;
        bool resetHeld, violationRegistered;
        Canvas uiCanvas;
        Text statusText, messageText;
        Button resetButton;

        void Awake()
        {
            if (!player) player = FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if (!player || !playerStart || !crossingCenter || !stopLine || !pedestrianStart || !pedestrianEnd || !pedestrianBody || !pedestrianAnimator || !approachTrigger || !conflictZone || !participantRoot)
            {
                Debug.LogError("Pedestrian Crossing references are incomplete.", this);
                enabled = false;
                return;
            }
            playerInitialPosition = playerStart.position;
            playerInitialRotation = playerStart.rotation;
            playerWasKinematic = player.Body.isKinematic;
            pedestrianAnimator.applyRootMotion = false;
            EnsureUI();
            ResetScenario();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            bool pressed = keyboard != null && keyboard[resetKey].isPressed;
            if (pressed && !resetHeld) ResetScenario();
            resetHeld = pressed;
            if (!Activated || CurrentPhase == Phase.Result) return;

            float beforeLine = Vector3.Dot(stopLine.position - player.transform.position, crossingCenter.forward);
            if (!Yielded && beforeLine > .15f && player.SpeedKmh <= stoppedSpeedKmh)
            {
                if (stoppedSince < 0f) stoppedSince = Time.time;
                if (Time.time - stoppedSince >= stopHoldSeconds) Yielded = true;
            }
            else if (!Yielded) stoppedSince = -1f;

            if (Yielded && !PedestrianCleared && player.SpeedKmh > stoppedSpeedKmh + 1f)
            {
                RegisterViolation();
                Finish(false, "FAIL — REMAIN STOPPED WHILE THE PEDESTRIAN CROSSES");
                return;
            }
            if (Time.time - activatedAt > timeoutSeconds) Finish(false, "FAIL — PEDESTRIAN CROSSING TIMED OUT");
            UpdateUI();
        }

        void FixedUpdate()
        {
            if (!Activated || PedestrianCleared || CurrentPhase == Phase.Result) return;
            Vector3 target = pedestrianEnd.position;
            Vector3 next = Vector3.MoveTowards(pedestrianBody.position, target, pedestrianSpeed * Time.fixedDeltaTime);
            pedestrianBody.MovePosition(next);
            if ((target - next).sqrMagnitude <= crossingClearance * crossingClearance)
            {
                pedestrianBody.position = target;
                PedestrianCleared = true;
                pedestrianAnimator.speed = 0f;
                if (!Yielded) Finish(false, "FAIL — YOU MUST GIVE WAY TO PEDESTRIANS");
                else Finish(true, "PASS — GOOD DRIVING!");
            }
        }

        public void ArmScenario()
        {
            if (participantRoot) participantRoot.SetActive(true);
            if (!enabled) enabled = true;
            ResetScenario();
        }

        public void DisarmScenario()
        {
            IsArmed = false;
            Activated = false;
            if (pedestrianAnimator) pedestrianAnimator.speed = 0f;
            if (uiCanvas) uiCanvas.gameObject.SetActive(false);
            if (participantRoot) participantRoot.SetActive(false);
        }

        public void ActivateScenario()
        {
            if (!IsArmed || Activated || CurrentPhase == Phase.Result) return;
            Activated = true;
            IsArmed = false;
            CurrentPhase = Phase.Crossing;
            activatedAt = Time.time;
            stoppedSince = -1f;
            pedestrianAnimator.Rebind();
            pedestrianAnimator.Update(0f);
            pedestrianAnimator.Play("Walk", 0, 0f);
            pedestrianAnimator.speed = 1f;
            if (uiCanvas) uiCanvas.gameObject.SetActive(true);
            UpdateUI();
        }

        public void RegisterConflictEntry(Collider other)
        {
            if (!Activated || PedestrianCleared || CurrentPhase == Phase.Result || !IsPlayer(other)) return;
            RegisterUnsafeEntry();
        }

        public void RegisterUnsafeEntry()
        {
            if (!Activated || PedestrianCleared || CurrentPhase == Phase.Result) return;
            UnsafeEntry = true;
            RegisterViolation();
            Finish(false, "FAIL — YOU MUST GIVE WAY TO PEDESTRIANS");
        }

        public void RegisterCollision(GameObject other)
        {
            if (!Activated || CurrentPhase == Phase.Result || !IsPlayer(other)) return;
            Collision = true;
            RegisterViolation();
            Finish(false, "FAIL — YOU MUST GIVE WAY TO PEDESTRIANS");
        }

        bool IsPlayer(Collider other) => other && (other.attachedRigidbody == player.Body || other.transform.root == player.transform.root);
        bool IsPlayer(GameObject other) => other && (other == player.gameObject || other.transform.root == player.transform.root || (other.GetComponentInParent<Rigidbody>() == player.Body));

        void RegisterViolation()
        {
            if (violationRegistered) return;
            violationRegistered = true;
            if (DrivingScore.Instance) DrivingScore.Instance.Register(Violation.Pedestrian);
        }

        void Finish(bool pass, string message)
        {
            if (CurrentPhase == Phase.Result) return;
            Passed = pass;
            CurrentPhase = Phase.Result;
            pedestrianAnimator.speed = 0f;
            if (uiCanvas) uiCanvas.gameObject.SetActive(true);
            if (statusText) statusText.text = pass ? "PASSED" : "FAILED";
            if (messageText) { messageText.text = message; messageText.color = pass ? new Color(.3f, 1f, .55f) : new Color(1f, .35f, .35f); }
        }

        public void ResetScenario()
        {
            CurrentPhase = Phase.Ready;
            IsArmed = true;
            Activated = Yielded = PedestrianCleared = UnsafeEntry = Collision = Passed = violationRegistered = false;
            stoppedSince = -1f;
            if (participantRoot) participantRoot.SetActive(true);
            if (player && player.Body)
            {
                player.Body.isKinematic = playerWasKinematic;
                player.Body.linearVelocity = Vector3.zero;
                player.Body.angularVelocity = Vector3.zero;
                player.Body.position = playerInitialPosition;
                player.Body.rotation = playerInitialRotation;
                player.transform.SetPositionAndRotation(playerInitialPosition, playerInitialRotation);
            }
            if (pedestrianBody)
            {
                pedestrianBody.linearVelocity = Vector3.zero;
                pedestrianBody.angularVelocity = Vector3.zero;
                pedestrianBody.position = pedestrianStart.position;
                pedestrianBody.rotation = pedestrianStart.rotation;
                pedestrianBody.transform.SetPositionAndRotation(pedestrianStart.position, pedestrianStart.rotation);
            }
            if (pedestrianAnimator)
            {
                pedestrianAnimator.applyRootMotion = false;
                pedestrianAnimator.Rebind();
                pedestrianAnimator.Update(0f);
                pedestrianAnimator.Play("Walk", 0, 0f);
                pedestrianAnimator.speed = 0f;
            }
            if (uiCanvas) uiCanvas.gameObject.SetActive(false);
            UpdateUI();
        }

        void EnsureUI()
        {
            var go = new GameObject("Pedestrian Crossing UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            uiCanvas = go.GetComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 710;
            var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var panel = new GameObject("Status Panel", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(go.transform, false);
            var pr = panel.GetComponent<RectTransform>(); pr.anchorMin = pr.anchorMax = new Vector2(.5f, 1f); pr.pivot = new Vector2(.5f, 1f); pr.anchoredPosition = new Vector2(0, -35); pr.sizeDelta = new Vector2(760, 190);
            panel.GetComponent<Image>().color = new Color(.035f, .055f, .09f, .90f);
            Text Make(string name, int size, Vector2 pos, Vector2 dims, FontStyle style)
            {
                var tgo = new GameObject(name, typeof(RectTransform), typeof(Text)); tgo.transform.SetParent(panel.transform, false);
                var r = tgo.GetComponent<RectTransform>(); r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = pos; r.sizeDelta = dims;
                var t = tgo.GetComponent<Text>(); t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); t.fontSize = size; t.fontStyle = style; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white; return t;
            }
            var title = Make("Scenario Name", 26, new Vector2(0, 58), new Vector2(700, 42), FontStyle.Bold); title.text = "Pedestrian Crossing";
            statusText = Make("Current Status", 22, new Vector2(0, 16), new Vector2(700, 38), FontStyle.Bold);
            messageText = Make("Warning Or Result", 25, new Vector2(0, -38), new Vector2(700, 60), FontStyle.Bold);
            var buttonGo = new GameObject("Restart Button", typeof(RectTransform), typeof(Image), typeof(Button)); buttonGo.transform.SetParent(panel.transform, false);
            var br = buttonGo.GetComponent<RectTransform>(); br.anchorMin = br.anchorMax = new Vector2(1, 0); br.pivot = new Vector2(1, 0); br.anchoredPosition = new Vector2(-15, 12); br.sizeDelta = new Vector2(150, 38);
            buttonGo.GetComponent<Image>().color = new Color(.2f, .52f, .92f); resetButton = buttonGo.GetComponent<Button>(); resetButton.onClick.AddListener(ResetScenario);
            var label = Make("Restart Label", 17, Vector2.zero, Vector2.zero, FontStyle.Bold); label.transform.SetParent(buttonGo.transform, false); var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero; label.text = "RESTART (R)";
            go.SetActive(false);
        }

        void UpdateUI()
        {
            if (statusText) statusText.text = Status;
            if (messageText && CurrentPhase != Phase.Result) { messageText.text = Activated ? "PEDESTRIAN CROSSING AHEAD — SLOW DOWN" : ""; messageText.color = new Color(1f, .78f, .18f); }
        }
    }

    public sealed class PedestrianCrossingApproachTrigger : MonoBehaviour
    {
        public PedestrianCrossingScenario scenario;
        void Try(Collider other) { if (scenario && scenario.player && other && other.attachedRigidbody == scenario.player.Body && scenario.player.SpeedKmh >= scenario.triggerMinimumSpeedKmh) scenario.ActivateScenario(); }
        void OnTriggerEnter(Collider other) => Try(other);
        void OnTriggerStay(Collider other) => Try(other);
    }

    public sealed class PedestrianCrossingConflictZone : MonoBehaviour
    {
        public PedestrianCrossingScenario scenario;
        void OnTriggerEnter(Collider other) { if (scenario) scenario.RegisterConflictEntry(other); }
        void OnTriggerStay(Collider other) { if (scenario) scenario.RegisterConflictEntry(other); }
    }

    public sealed class PedestrianCrossingCollisionRelay : MonoBehaviour
    {
        public PedestrianCrossingScenario scenario;
        void OnCollisionEnter(Collision collision) { if (scenario) scenario.RegisterCollision(collision.gameObject); }
    }
}
