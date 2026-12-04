using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Two-axis signal: axis 0 = north/south approaches, axis 1 = east/west. Phases are time based, no coroutines.</summary>
    public class TrafficLight : MonoBehaviour
    {
        public enum Phase { Red, Amber, Green }

        public float offset;
        public float greenTime = 14f, amberTime = 3f, clearance = 1.5f;
        public Renderer[] red0, amber0, green0, red1, amber1, green1;
        public Material redOn, redOff, amberOn, amberOff, greenOn, greenOff;

        float Cycle => 2f * (greenTime + amberTime + clearance);

        public Phase State(int axis)
        {
            float t = (Time.time + offset) % Cycle;
            if (axis == 1) t = (t + Cycle * 0.5f) % Cycle;
            return t < greenTime ? Phase.Green : t < greenTime + amberTime ? Phase.Amber : Phase.Red;
        }

        public bool IsGreen(int axis) => State(axis) == Phase.Green;

        void Update()
        {
            Apply(State(0), red0, amber0, green0);
            Apply(State(1), red1, amber1, green1);
        }

        void Apply(Phase s, Renderer[] r, Renderer[] a, Renderer[] g)
        {
            Set(r, s == Phase.Red, redOn, redOff);
            Set(a, s == Phase.Amber, amberOn, amberOff);
            Set(g, s == Phase.Green, greenOn, greenOff);
        }

        static void Set(Renderer[] lamps, bool on, Material lit, Material dim)
        {
            if (lamps == null) return;
            foreach (Renderer l in lamps) if (l != null) l.sharedMaterial = on ? lit : dim;
        }
    }

    /// <summary>Trigger just before a signalised stop line. Judges the player when the car leaves it into the junction.</summary>
    public class SignalStopZone : MonoBehaviour
    {
        public TrafficLight light;
        public int axis;
        public Vector3 forward;
        bool inside, stoppedAtRed;
        float entrySpeed;

        void OnTriggerEnter(Collider other)
        {
            PlayerCar car = other.GetComponentInParent<PlayerCar>();
            if (car == null || Vector3.Dot(car.transform.forward, forward) < 0.5f) return;
            inside = true; stoppedAtRed = false; entrySpeed = car.SpeedKmh;
        }

        void OnTriggerStay(Collider other)
        {
            if (!inside) return;
            PlayerCar car = other.GetComponentInParent<PlayerCar>();
            if (car != null && car.SpeedKmh < 0.5f && light.State(axis) != TrafficLight.Phase.Green) stoppedAtRed = true;
        }

        void OnTriggerExit(Collider other)
        {
            PlayerCar car = other.GetComponentInParent<PlayerCar>();
            if (car == null || !inside) return;
            inside = false;
            bool intoJunction = Vector3.Dot(car.transform.position - transform.position, forward) > 0f;
            if (!intoJunction) return;
            TrafficLight.Phase s = light.State(axis);
            if (s == TrafficLight.Phase.Red && car.SpeedKmh > 1f) { RuleMonitor.Instance?.RedLightRun(); return; }
            if (s == TrafficLight.Phase.Amber && entrySpeed < 30f && !stoppedAtRed) Instructor.Instance?.Say("Amber light: you had time to stop. Prepare to stop on amber.");
            else if (stoppedAtRed) Instructor.Instance?.Say("Good. You stopped at the red light and moved off on green.");
            LessonManager.Instance?.LightPassedClean();
        }
    }
}
