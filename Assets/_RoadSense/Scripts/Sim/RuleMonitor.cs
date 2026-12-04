using System;
using UnityEngine;

namespace RoadSense.Sim
{
    public enum Violation { Speeding, RedLight, StopSign, NoSignal, WrongSide, LaneDeparture, Collision, Pedestrian, GiveWay, Parking, HarshBrake, HarshAccel }

    /// <summary>Watches the player against the lane graph, signals and physics. Emits violations to the score and instructor.</summary>
    public class RuleMonitor : MonoBehaviour
    {
        public static RuleMonitor Instance { get; private set; }
        public PlayerCar car;
        public bool enabledChecks = true;
        public float CurrentSpeedLimit { get; private set; } = 50f;
        public bool OnWrongSide { get; private set; }
        public bool OffLane { get; private set; }
        public event Action<Violation, string> OnViolation;

        float speedCd, sideCd, laneCd, crashCd, harshCd, signalCd, pedCd;
        int lastLane = -1, lastSeg = -1;
        float laneChangeStart = -1f; bool laneChangeSignalled;
        float nearRedTimer;

        void Awake() { Instance = this; }
        void Start() { if (car != null) car.OnCrash += Crash; }

        void Update()
        {
            if (car == null || !enabledChecks) return;
            float dt = Time.deltaTime;
            speedCd -= dt; sideCd -= dt; laneCd -= dt; crashCd -= dt; harshCd -= dt; signalCd -= dt; pedCd -= dt;
            LaneGraph g = LaneGraph.Instance;
            if (g == null) return;

            int seg = g.NearestSegment(car.transform.position, out Vector3 closest, out Vector3 dir, out float lateral, 14f);
            if (seg < 0) { OffLane = true; return; }
            LaneNode n = g.nodes[seg];
            CurrentSpeedLimit = n.speedLimit;

            // Speeding (5 km/h tolerance, beginners get a warning first via the instructor).
            if (car.SpeedKmh > CurrentSpeedLimit + 5f && speedCd <= 0f)
            {
                speedCd = 6f;
                Raise(Violation.Speeding, $"Speed limit: {CurrentSpeedLimit:0} km/h. Your speed: {car.SpeedKmh:0} km/h.");
            }

            // Wrong side: nearest lane runs against us (left-hand traffic lanes are already directional).
            float facing = Vector3.Dot(car.transform.forward, dir);
            OnWrongSide = facing < -0.5f && car.ForwardSpeed > 2f && !n.junction;
            if (OnWrongSide && sideCd <= 0f) { sideCd = 5f; Raise(Violation.WrongSide, "Warning: You are driving on the wrong side of the road. Keep left."); }

            // Lane discipline: lateral offset beyond ~1.3 m from the lane centre (lanes are 3.5 m wide).
            OffLane = Mathf.Abs(lateral) > 1.3f && !n.junction && car.SpeedKmh > 8f;
            if (OffLane && laneCd <= 0f) { laneCd = 4f; Raise(Violation.LaneDeparture, "Warning: Stay inside your lane."); }

            // Lane change detection: lane index changed on a multi-lane road without the indicator on.
            if (n.junction || n.lanes < 2) lastLane = -1;
            else
            {
                if (lastLane >= 0 && n.lane != lastLane && lastSeg >= 0 && (g.nodes[lastSeg].pos - n.pos).sqrMagnitude < 40f * 40f)
                {
                    bool signalled = car.Indicator != 0 || Time.time - laneChangeStart < 3f && laneChangeSignalled;
                    if (!signalled && signalCd <= 0f) { signalCd = 4f; Raise(Violation.NoSignal, "Warning: You changed lanes without using your turn signal."); }
                    else if (signalled) Instructor.Instance?.Say("Good lane change. You signalled first.");
                    LessonManager.Instance?.LaneChanged(signalled);
                }
                lastLane = n.lane; lastSeg = seg;
            }
            if (car.Indicator != 0) { laneChangeStart = Time.time; laneChangeSignalled = true; }

            // Harsh inputs hurt the vehicle-control score.
            if (harshCd <= 0f)
            {
                if (car.LongitudinalG < -0.55f && car.SpeedKmh > 15f) { harshCd = 3f; Raise(Violation.HarshBrake, "Brake earlier and more gently."); }
                else if (car.LongitudinalG > 0.4f) { harshCd = 3f; Raise(Violation.HarshAccel, "Accelerate smoothly."); }
            }

            // Pedestrian directly in the car's path at speed (people on the pavement beside the car are fine).
            if (pedCd <= 0f && car.SpeedKmh > 12f)
            {
                foreach (Collider c in Physics.OverlapSphere(car.transform.position, 7f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (c.attachedRigidbody == null || c.attachedRigidbody.GetComponent<Pedestrian>() == null) continue;
                    Vector3 local = car.transform.InverseTransformPoint(c.attachedRigidbody.position);
                    if (Mathf.Abs(local.x) < 1.6f && local.z > 0f && local.z < 7f)
                    { pedCd = 4f; Raise(Violation.Pedestrian, "Danger: You passed too close to a pedestrian. Slow down near crossings."); break; }
                }
            }
        }

        public void RedLightRun() => Raise(Violation.RedLight, "Warning: Red traffic light. You must stop the vehicle.");

        public void StopSignPassed(bool stopped, bool clear)
        {
            if (!stopped) Raise(Violation.StopSign, "Warning: You did not come to a complete stop at the stop sign.");
            else if (!clear) Raise(Violation.GiveWay, "Warning: You pulled out while another vehicle was approaching. Give way.");
            else Instructor.Instance?.Say("Good. You stopped, checked, and proceeded safely.");
        }

        public void TurnWithoutSignal(string turn) => Raise(Violation.NoSignal, $"Warning: You turned {turn} without using your turn signal.");
        public void ParkingFault(string why) => Raise(Violation.Parking, "Parking: " + why);

        void Crash(Collision c)
        {
            if (crashCd > 0f || c.relativeVelocity.magnitude < 1.5f) return;
            crashCd = 2f;
            Rigidbody other = c.rigidbody;
            if (other != null && other.GetComponent<Pedestrian>() != null) Raise(Violation.Pedestrian, "Serious: You hit a pedestrian. Always slow down and watch the pavement and crossings.");
            else if (other != null && other.GetComponent<TrafficVehicle>() != null) Raise(Violation.Collision, "Collision with another vehicle. Keep a safe following distance and check before turning.");
            else Raise(Violation.Collision, $"Collision with {c.gameObject.name.Split('(')[0].Trim()}. Slow down and steer carefully.");
        }

        void Raise(Violation v, string msg)
        {
            OnViolation?.Invoke(v, msg);
            DrivingScore.Instance?.Register(v);
            Instructor.Instance?.Warn(msg);
        }
    }
}
