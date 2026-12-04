using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Trigger before a stop or give-way line. Checks a full stop (stop sign) and that the junction was clear when leaving.</summary>
    public class StopSignZone : MonoBehaviour
    {
        public bool stopSign = true;           // false = give way
        public Vector3 forward;
        public Vector3 conflict;
        public float conflictRadius = 9f;
        bool inside, stopped;

        void OnTriggerEnter(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null || Vector3.Dot(c.transform.forward, forward) < 0.5f) return;
            inside = true; stopped = false;
        }

        void OnTriggerStay(Collider o)
        {
            if (!inside) return;
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c != null && c.SpeedKmh < 0.8f) stopped = true;
        }

        void OnTriggerExit(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null || !inside) return;
            inside = false;
            bool clear = true;
            foreach (Collider k in Physics.OverlapSphere(conflict, conflictRadius, ~0, QueryTriggerInteraction.Ignore))
            {
                TrafficVehicle tv = k.attachedRigidbody ? k.attachedRigidbody.GetComponent<TrafficVehicle>() : null;
                if (tv != null && tv.speed > 1f) { clear = false; break; }
            }
            if (stopSign) RuleMonitor.Instance?.StopSignPassed(stopped, clear);
            else if (!clear) RuleMonitor.Instance?.StopSignPassed(true, false);
        }
    }

    /// <summary>One trigger per junction (pad plus approaches). Compares heading at entry and exit and checks the indicator was used.</summary>
    public class TurnCheckZone : MonoBehaviour
    {
        float entryHeading; bool inside; int indicatorAtEntry;

        void OnTriggerEnter(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null) return;
            inside = true; entryHeading = c.transform.eulerAngles.y; indicatorAtEntry = c.Indicator;
        }

        void OnTriggerStay(Collider o)
        {
            if (!inside) return;
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c != null && c.Indicator != 0) indicatorAtEntry = c.Indicator;
        }

        void OnTriggerExit(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null || !inside) return;
            inside = false;
            float turned = Mathf.DeltaAngle(entryHeading, c.transform.eulerAngles.y);
            if (Mathf.Abs(turned) < 45f) return;
            int dir = turned > 0f ? 1 : -1;
            if (indicatorAtEntry != dir) RuleMonitor.Instance?.TurnWithoutSignal(dir > 0 ? "right" : "left");
            else Instructor.Instance?.Say("Nice turn. You signalled and held your lane.");
        }
    }
}
