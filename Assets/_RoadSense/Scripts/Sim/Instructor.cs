using System.Collections.Generic;
using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Virtual instructor: queues short spoken/text tips. Warnings interrupt, tips wait. Optional in settings.</summary>
    public class Instructor : MonoBehaviour
    {
        public static Instructor Instance { get; private set; }
        public bool enabledInstructor = true;
        public float holdSeconds = 4f;
        public AudioSource voice;
        public AudioClip chime, warnChime;

        public string Current { get; private set; } = "";
        public bool IsWarning { get; private set; }
        public float Shown { get; private set; }

        readonly Queue<string> queue = new Queue<string>();
        float speedTipTimer, praiseTimer;
        PlayerCar car;

        void Awake() => Instance = this;
        void Start() => car = FindAnyObjectByType<PlayerCar>();

        public void Say(string text)
        {
            if (!enabledInstructor) return;
            if (queue.Count < 3 && !queue.Contains(text) && text != Current) queue.Enqueue(text);
        }

        public void Warn(string text)
        {
            if (!enabledInstructor) return;
            Current = text; IsWarning = true; Shown = Time.time;
            if (voice != null && warnChime != null) voice.PlayOneShot(warnChime);
        }

        void Update()
        {
            if (!enabledInstructor) { Current = ""; return; }
            if (Current != "" && Time.time - Shown > holdSeconds) { Current = ""; IsWarning = false; }
            if (Current == "" && queue.Count > 0)
            {
                Current = queue.Dequeue(); IsWarning = false; Shown = Time.time;
                if (voice != null && chime != null) voice.PlayOneShot(chime);
            }
            ProactiveTips();
        }

        void ProactiveTips()
        {
            if (car == null || RuleMonitor.Instance == null) return;
            float limit = RuleMonitor.Instance.CurrentSpeedLimit;
            speedTipTimer -= Time.deltaTime; praiseTimer -= Time.deltaTime;
            if (car.SpeedKmh > limit - 3f && car.SpeedKmh <= limit + 5f && speedTipTimer <= 0f) { speedTipTimer = 15f; Say($"You are at the {limit:0} km/h limit. Ease off the accelerator."); }
            if (car.SpeedKmh > 20f && car.SpeedKmh < limit && praiseTimer <= 0f && !RuleMonitor.Instance.OffLane) { praiseTimer = 45f; Say("Good job. You are maintaining a safe speed and lane position."); }
        }
    }
}
