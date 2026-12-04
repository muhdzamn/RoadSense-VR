using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    /// <summary>
    /// Lessons are sequences of steps. Each step has a prompt and a completion predicate evaluated every frame.
    /// Missions reuse the same machinery. Progress persists through <see cref="Progress"/>.
    /// </summary>
    public class LessonManager : MonoBehaviour
    {
        public static LessonManager Instance { get; private set; }
        public PlayerCar car;
        public Transform laneRoadGoal, tJunctionGoal, stopJunctionGoal, parkingBayGoal, cityTestGoal;
        public ParkingBay parallelBay, reverseBay, forwardBay;
        public TrafficLight[] lights;

        public class Step
        {
            public string prompt;
            public Func<bool> done;
            public Func<string> detail;
            public float holdSeconds;
            public float heldSince = -1f;
        }
        public class Lesson
        {
            public string title;
            public List<Step> steps = new List<Step>();
            public Action onStart;
        }

        public List<Lesson> lessons = new List<Lesson>();
        public int lessonIndex = -1, stepIndex;
        public bool Running => lessonIndex >= 0 && lessonIndex < lessons.Count;
        public Lesson Current => Running ? lessons[lessonIndex] : null;
        public Step CurrentStep => Running && stepIndex < Current.steps.Count ? Current.steps[stepIndex] : null;
        public string Banner { get; private set; } = "";
        public bool FreeDrive { get; private set; }
        public bool Paused { get; private set; } = true;
        float bannerUntil;
        int violationsAtStart;
        int lightsPassedClean;
        bool laneChangeDone;
        float lessonStartedAt = -1f;
        bool completionReported;

        void Awake() => Instance = this;

        void Start()
        {
            Build();
            RuleMonitor.Instance.OnViolation += (v, m) =>
            {
                if (v == Violation.RedLight) lightsPassedClean = 0;
                if (v == Violation.StopSign || v == Violation.GiveWay) violationsAtStart++;
            };
        }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { if (Paused) StartLesson(Mathf.Clamp(Progress.LessonsCompleted, 0, lessons.Count - 1)); }
                if (kb.escapeKey.wasPressedThisFrame) { Paused = !Paused; }
                if (kb.fKey.wasPressedThisFrame && (Progress.FreeDriveUnlocked || kb.leftCtrlKey.isPressed)) StartFreeDrive();
                for (int i = 0; i < 8; i++) if (kb[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame && (i <= Progress.LessonsCompleted || kb.leftCtrlKey.isPressed)) StartLesson(i);
            }
            if (Time.time > bannerUntil) Banner = "";
            Step s = CurrentStep;
            if (s == null || Paused) return;
            if (s.done())
            {
                if (s.holdSeconds > 0f)
                {
                    if (s.heldSince < 0f) s.heldSince = Time.time;
                    if (Time.time - s.heldSince < s.holdSeconds) return;
                }
                stepIndex++;
                if (stepIndex >= Current.steps.Count) Complete();
                else Instructor.Instance?.Say(Current.steps[stepIndex].prompt);
            }
            else s.heldSince = -1f;
        }

        public void StartLesson(int i)
        {
            if (i < 0 || i >= lessons.Count) return;
            FreeDrive = false; Paused = false;
            lessonIndex = i; stepIndex = 0;
            lessonStartedAt = Time.time; completionReported = false;
            foreach (Step st in lessons[i].steps) st.heldSince = -1f;
            lightsPassedClean = 0; laneChangeDone = false;
            DrivingScore.Instance?.ResetScore();
            lessons[i].onStart?.Invoke();
            Show("Lesson " + (i + 1) + ": " + lessons[i].title, 4f);
            Instructor.Instance?.Say(lessons[i].steps[0].prompt);
        }

        public void StartFreeDrive()
        {
            lessonIndex = -1; FreeDrive = true; Paused = false;
            lessonStartedAt = -1f; completionReported = false;
            Navigation.Instance?.Clear();
            DrivingScore.Instance?.ResetScore();
            Show("Free Drive. Explore the city. Press 1-8 for lessons.", 5f);
        }

        void Complete()
        {
            if (completionReported) return;
            completionReported = true;
            string completedScenario = Current != null ? Current.title : "Lesson";
            float duration = lessonStartedAt >= 0f ? Mathf.Max(0f, Time.time - lessonStartedAt) : -1f;
            int score = DrivingScore.Instance != null ? DrivingScore.Instance.Overall : 100;
            Progress.LessonsCompleted = Mathf.Max(Progress.LessonsCompleted, lessonIndex + 1);
            Progress.BestScore = score;
            Show($"Lesson {lessonIndex + 1} complete.  Score {score}/100.  Press Enter for the next lesson.", 8f);
            Instructor.Instance?.Say(score >= 80 ? "Excellent lesson. You are ready for the next one." : "Lesson finished. Review the warnings and try to improve your score.");
            Navigation.Instance?.Clear();
            TrainingResultReporter.ReportCompleted(completedScenario, null, duration);
            lessonIndex = -1; Paused = true;
            if (Progress.FreeDriveUnlocked) Show("All lessons complete. Free Drive unlocked: press F.", 8f);
        }

        void Show(string text, float seconds) { Banner = text; bannerUntil = Time.time + seconds; }

        // ------------------------------------------------------------------ lesson definitions
        void Build()
        {
            lessons.Clear();
            Func<Transform, float, Func<bool>> near = (t, r) => () => t != null && (car.transform.position - t.position).sqrMagnitude < r * r;
            Action<Transform, string> go = (t, n) => { if (t != null) Navigation.Instance?.SetDestination(t.position, n); };

            // 1 Vehicle controls
            var l1 = new Lesson { title = "Vehicle Controls" };
            l1.steps.Add(new Step { prompt = "Press and hold W to use the accelerator. Move slowly.", done = () => car.Throttle > 0.3f && car.SpeedKmh > 5f });
            l1.steps.Add(new Step { prompt = "Now press S to brake until the car stops completely.", done = () => car.Brake > 0.2f && car.SpeedKmh < 0.5f, holdSeconds = 0.5f });
            l1.steps.Add(new Step { prompt = "Turn the steering wheel: press A for left and D for right.", done = () => Mathf.Abs(car.Steer) > 0.8f, holdSeconds = 0.6f });
            l1.steps.Add(new Step { prompt = "Switch on the left turn signal with Q.", done = () => car.Indicator == -1 });
            l1.steps.Add(new Step { prompt = "Switch on the right turn signal with E, then cancel it by pressing E again.", done = () => car.Indicator == 1 });
            l1.steps.Add(new Step { prompt = "Cancel the signal (press E again).", done = () => car.Indicator == 0 });
            l1.steps.Add(new Step { prompt = "Gear selection: hold S while stopped to select Reverse, then reverse slowly.", done = () => car.Gear < 0 && car.ForwardSpeed < -1f });
            l1.steps.Add(new Step { prompt = "Stop, then hold W to select Drive again.", done = () => car.Gear > 0 && car.ForwardSpeed > 1f });
            l1.steps.Add(new Step { prompt = "Stop the car and apply the handbrake with Space.", done = () => car.Handbrake && car.SpeedKmh < 0.5f, holdSeconds = 1f });
            lessons.Add(l1);

            // 2 Starting and stopping
            var l2 = new Lesson { title = "Starting and Stopping" };
            l2.steps.Add(new Step { prompt = "Release the handbrake and move off gently, under 15 km/h.", done = () => !car.Handbrake && car.SpeedKmh > 6f && car.SpeedKmh < 15f, holdSeconds = 2f });
            l2.steps.Add(new Step { prompt = "Brake smoothly to a complete stop. No harsh braking.", done = () => car.SpeedKmh < 0.3f && car.LongitudinalG > -0.5f, holdSeconds = 1f });
            l2.steps.Add(new Step { prompt = "Move off again and reach 30 km/h steadily.", done = () => car.SpeedKmh > 28f && car.SpeedKmh < 36f, holdSeconds = 1.5f });
            l2.steps.Add(new Step { prompt = "Brake early and stop completely.", done = () => car.SpeedKmh < 0.3f, holdSeconds = 1f });
            lessons.Add(l2);

            // 3 Lane control
            var l3 = new Lesson { title = "Lane Control" };
            l3.onStart = () => { laneChangeDone = false; go(laneRoadGoal, "the main boulevard"); Instructor.Instance?.Say("Keep left. Stay between the lane markings."); };
            l3.steps.Add(new Step { prompt = "Follow the GPS to the main boulevard (two lanes each way).", done = near(laneRoadGoal, 25f) });
            l3.steps.Add(new Step { prompt = "Drive along the boulevard at 30-50 km/h and stay inside your lane for 15 seconds.", done = () => car.SpeedKmh > 30f && !RuleMonitor.Instance.OffLane && !RuleMonitor.Instance.OnWrongSide, holdSeconds = 15f });
            l3.steps.Add(new Step { prompt = "Change lane: check your mirror, signal with E or Q, then move across when clear.", done = () => laneChangeDone });
            l3.steps.Add(new Step { prompt = "Hold the new lane for 10 seconds.", done = () => !RuleMonitor.Instance.OffLane && car.SpeedKmh > 20f, holdSeconds = 10f });
            lessons.Add(l3);

            // 4 Traffic lights
            var l4 = new Lesson { title = "Traffic Lights" };
            l4.onStart = () => { lightsPassedClean = 0; go(lights != null && lights.Length > 0 ? lights[0].transform : null, "the first traffic light"); };
            l4.steps.Add(new Step { prompt = "Red means stop. Amber means prepare to stop. Green means go when safe. Drive to the signalised junction.", done = () => lights != null && lights.Length > 0 && (car.transform.position - lights[0].transform.position).sqrMagnitude < 40f * 40f });
            l4.steps.Add(new Step { prompt = "Pass through three traffic lights without running a red light.", done = () => lightsPassedClean >= 3, detail = () => $"Lights passed: {lightsPassedClean}/3" });
            lessons.Add(l4);

            // 5 Intersections
            var l5 = new Lesson { title = "Intersections" };
            l5.onStart = () => { violationsAtStart = 0; go(tJunctionGoal, "the residential T-junction"); };
            l5.steps.Add(new Step { prompt = "Drive to the T-junction. Stop at the line, check both ways, then give way before entering.", done = near(tJunctionGoal, 18f) });
            l5.steps.Add(new Step { prompt = "Now go to the four-way stop. Stop completely at the line and look before entering.", done = () => { go(stopJunctionGoal, "the four-way stop"); return near(stopJunctionGoal, 14f)(); }, detail = () => violationsAtStart == 0 ? "Clean so far" : $"Faults: {violationsAtStart}" });
            l5.steps.Add(new Step { prompt = "Drive through the four-way stop and continue 40 metres.", done = () => (car.transform.position - stopJunctionGoal.position).sqrMagnitude > 40f * 40f });
            lessons.Add(l5);

            // 6 Turning
            var l6 = new Lesson { title = "Turning" };
            l6.steps.Add(new Step { prompt = "Make a left turn: signal left with Q well before the junction, slow down, check for pedestrians, keep to your lane.", done = () => TurnedBy(-70f) });
            l6.steps.Add(new Step { prompt = "Make a right turn: signal right with E, wait for a gap in oncoming traffic, turn into the correct lane.", done = () => TurnedBy(70f) });
            l6.steps.Add(new Step { prompt = "Make one more left turn with correct signalling.", done = () => TurnedBy(-70f) });
            lessons.Add(l6);

            // 7 Parking
            var l7 = new Lesson { title = "Parking" };
            l7.onStart = () => go(parkingBayGoal, "the parking area");
            l7.steps.Add(new Step { prompt = "Drive to the parking area.", done = near(parkingBayGoal, 20f) });
            l7.steps.Add(new Step { prompt = "Forward parking: drive nose-first into the green bay, straighten, stop and apply the handbrake.", done = () => forwardBay != null && forwardBay.Parked, detail = () => Acc(forwardBay) });
            l7.steps.Add(new Step { prompt = "Reverse parking: reverse into the blue bay. Use small steering corrections.", done = () => reverseBay != null && reverseBay.Parked && !reverseBay.EnteredForward, detail = () => Acc(reverseBay) });
            l7.steps.Add(new Step { prompt = "Parallel parking: pull alongside the yellow bay, reverse in, straighten, stop.", done = () => parallelBay != null && parallelBay.Parked, detail = () => Acc(parallelBay) });
            lessons.Add(l7);

            // 8 City driving test
            var l8 = new Lesson { title = "City Driving Test" };
            l8.onStart = () => { lightsPassedClean = 0; go(cityTestGoal, "the test finish"); };
            l8.steps.Add(new Step { prompt = "Follow the GPS across the city to the finish. Obey every sign and signal. Your score is your test result.", done = near(cityTestGoal, 15f) });
            l8.steps.Add(new Step { prompt = "Stop and apply the handbrake to finish the test.", done = () => car.Handbrake && car.SpeedKmh < 0.5f, holdSeconds = 1f });
            lessons.Add(l8);
        }

        string Acc(ParkingBay b) => b == null ? "" : b.Occupied ? $"Alignment: {b.Accuracy * 100f:0}%  (hold Space when straight)" : "Bay empty";

        float turnHeading = float.NaN;
        bool TurnedBy(float deg)
        {
            if (float.IsNaN(turnHeading)) turnHeading = car.transform.eulerAngles.y;
            float d = Mathf.DeltaAngle(turnHeading, car.transform.eulerAngles.y);
            if (Mathf.Abs(d) < 10f && car.SpeedKmh > 5f) turnHeading = Mathf.LerpAngle(turnHeading, car.transform.eulerAngles.y, 0.05f);
            if (Mathf.Sign(d) == Mathf.Sign(deg) && Mathf.Abs(d) >= Mathf.Abs(deg)) { turnHeading = float.NaN; return true; }
            return false;
        }

        public void LightPassedClean() { lightsPassedClean++; }
        public void LaneChanged(bool signalled) { if (signalled) laneChangeDone = true; }
    }
}
