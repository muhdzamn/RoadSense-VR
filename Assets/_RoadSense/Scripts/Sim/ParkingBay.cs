using UnityEngine;

namespace RoadSense.Sim
{
    public enum ParkingKind { Forward, Reverse, Parallel }

    /// <summary>Detects a parked car inside the bay and scores alignment. Parallel bays are along the kerb; others are nose-in.</summary>
    public class ParkingBay : MonoBehaviour
    {
        public ParkingKind kind;
        public Vector2 size = new Vector2(2.6f, 5.2f);
        public float Accuracy { get; private set; }
        public bool Parked { get; private set; }
        public bool Occupied { get; private set; }
        public bool EnteredForward { get; private set; }
        float stillTime;

        void OnTriggerEnter(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null) return;
            EnteredForward = c.ForwardSpeed >= 0f;
        }

        void OnTriggerStay(Collider o)
        {
            PlayerCar c = o.GetComponentInParent<PlayerCar>();
            if (c == null) return;
            Occupied = true;
            Vector3 local = transform.InverseTransformPoint(c.transform.position);
            float dx = Mathf.Abs(local.x) / (size.x * 0.5f);
            float dz = Mathf.Abs(local.z) / (size.y * 0.5f);
            float ang = Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, c.transform.eulerAngles.y));
            if (ang > 90f) ang = 180f - ang;
            Accuracy = Mathf.Clamp01(1f - Mathf.Max(dx, dz) * 0.5f) * Mathf.Clamp01(1f - ang / 25f);
            bool inside = dx < 0.85f && dz < 0.6f && ang < 12f;
            stillTime = inside && c.SpeedKmh < 0.5f && c.Handbrake ? stillTime + Time.deltaTime : 0f;
            Parked = stillTime > 1.5f;
        }

        void OnTriggerExit(Collider o)
        {
            if (o.GetComponentInParent<PlayerCar>() == null) return;
            Occupied = false; Parked = false; stillTime = 0f;
        }
    }
}
