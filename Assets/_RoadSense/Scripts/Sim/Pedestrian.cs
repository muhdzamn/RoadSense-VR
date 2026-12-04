using UnityEngine;

namespace RoadSense.Sim
{
    public class PedestrianCrossing : MonoBehaviour
    {
        public TrafficLight light;   // null = uncontrolled zebra
        public int axis;             // traffic axis of the road being crossed
        public bool CanCross => light == null || light.State(axis) == TrafficLight.Phase.Red;
    }

    /// <summary>Walks a path back and forth. The segment path[crossingSegment] -> path[crossingSegment+1] crosses a road.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Pedestrian : MonoBehaviour
    {
        public Vector3[] path = new Vector3[0];
        public PedestrianCrossing crossing;
        public int crossingSegment = -1;
        public float speed = 1.3f;

        int index, dir = 1;
        float wait;
        Rigidbody rb;
        static readonly Collider[] buf = new Collider[16];

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            speed *= Random.Range(0.8f, 1.2f);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", Color.HSVToRGB(Random.value, Random.Range(0.3f, 0.8f), Random.Range(0.4f, 0.9f)));
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) if (r.name == "Body") r.SetPropertyBlock(block);
        }

        void Start() { if (path.Length > 0) transform.position = path[0]; }

        void FixedUpdate()
        {
            if (path.Length < 2) return;
            float dt = Time.fixedDeltaTime;
            if (wait > 0f) { wait -= dt; return; }

            int nextI = index + dir;
            if (nextI < 0 || nextI >= path.Length) { dir = -dir; wait = Random.Range(1f, 4f); return; }

            Vector3 to = path[nextI] - transform.position; to.y = 0f;
            float d = to.magnitude;
            bool onCrossing = crossingSegment >= 0 && Mathf.Min(index, nextI) == crossingSegment;
            if (onCrossing)
            {
                bool atKerb = (transform.position - path[index]).sqrMagnitude < 0.25f;
                if (atKerb && crossing != null && !crossing.CanCross) return;   // wait for the pedestrian phase
                if (VehicleNear(atKerb ? 12f : 4f)) return;                        // react to vehicles
            }

            if (d > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to / d), dt * 6f);
                rb.MovePosition(transform.position + to / d * Mathf.Min(speed * dt, d));
            }
            if (d < 0.3f)
            {
                index = nextI;
                if (!onCrossing && Random.value < 0.15f) wait = Random.Range(0.5f, 2.5f);
            }
        }

        bool VehicleNear(float radius)
        {
            int c = Physics.OverlapSphereNonAlloc(transform.position, radius, buf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < c; i++)
            {
                Rigidbody r = buf[i].attachedRigidbody;
                if (r == null || r == rb) continue;
                TrafficVehicle tv = r.GetComponent<TrafficVehicle>();
                PlayerCar pc = r.GetComponent<PlayerCar>();
                if (tv == null && pc == null) continue;
                float s = tv != null ? tv.speed : Mathf.Abs(pc.ForwardSpeed);
                if (s > 0.5f) return true;
            }
            return false;
        }
    }
}
