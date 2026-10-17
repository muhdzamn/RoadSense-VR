using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Rule-following AI vehicle: follows lanes, keeps distance, obeys signals, stop signs, give way, yields on right turns.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TrafficVehicle : MonoBehaviour
    {
        public float maxSpeedKmh = 50f;
        public float accel = 2.2f, decel = 5f;
        public float length = 4.2f;
        public float speed;                 // m/s

        int current, target, afterTarget;
        float waitTimer;
        Rigidbody rb;
        LaneGraph g;
        static readonly Collider[] buf = new Collider[24];

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        public void Place(int node)
        {
            g = LaneGraph.Instance;
            current = node;
            target = Pick(node);
            afterTarget = Pick(target);
            transform.position = g.nodes[node].pos;
            Vector3 d = g.nodes[target].pos - g.nodes[node].pos;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }

        int Pick(int from)
        {
            int[] n = g.nodes[from].next;
            return n.Length == 0 ? from : n[Random.Range(0, n.Length)];
        }

        void FixedUpdate()
        {
            if (g == null) return;
            float dt = Time.fixedDeltaTime;
            LaneNode tn = g.nodes[target];
            Vector3 to = tn.pos - transform.position; to.y = 0f;
            float dist = to.magnitude;

            float want = Mathf.Min(maxSpeedKmh, tn.speedLimit) / 3.6f;
            if (tn.junction && tn.turn != 0) want = Mathf.Min(want, 5.5f);

            // Keep a safe following distance from anything with a rigidbody ahead (vehicles, pedestrians, player).
            Vector3 origin = transform.position + Vector3.up * 1f + transform.forward * (length * 0.5f + 0.8f);
            float look = 4f + speed * 1.6f;
            if (Physics.SphereCast(origin, 0.6f, transform.forward, out RaycastHit hit, look, ~0, QueryTriggerInteraction.Ignore)
                && hit.rigidbody != null && hit.rigidbody != rb)
                want = Mathf.Min(want, Mathf.Max(0f, (hit.distance - 2.5f) * 1.2f));

            bool hold = false;
            if (tn.stopLine)
            {
                bool red = false;
                if (tn.signal >= 0)
                {
                    TrafficLight.Phase s = g.signals[tn.signal].State(tn.axis);
                    red = s == TrafficLight.Phase.Red || (s == TrafficLight.Phase.Amber && dist > 6f);
                }
                bool yield = false;
                if (dist < 3f)
                {
                    if (tn.stopSign && waitTimer < 1.2f) yield = true;
                    if ((tn.stopSign || tn.giveWay) && !Clear(tn)) yield = true;
                    LaneNode nx = g.nodes[afterTarget];
                    if (nx.giveWay && !Clear(nx)) yield = true;          // right turn across oncoming traffic
                }
                if (red || yield) { hold = true; want = Mathf.Min(want, Mathf.Max(0f, (dist - 2.5f) * 1.5f)); }
                if (dist < 3f) waitTimer += dt;
            }

            speed = Mathf.MoveTowards(speed, want, (want > speed ? accel : decel) * dt);
            if (dist > 0.05f)
            {
                Quaternion look2 = Quaternion.LookRotation(to / dist);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look2, dt * (60f + speed * 12f));
            }
            rb.MovePosition(transform.position + transform.forward * speed * dt);

            if (dist < 2.2f && !hold) { current = target; target = afterTarget; afterTarget = Pick(target); waitTimer = 0f; }
        }

        bool Clear(LaneNode n)
        {
            int c = Physics.OverlapSphereNonAlloc(n.conflict, n.conflictRadius, buf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < c; i++)
            {
                Rigidbody r = buf[i].attachedRigidbody;
                if (r == null || r == rb) continue;
                TrafficVehicle tv = r.GetComponent<TrafficVehicle>();
                PlayerCar pc = r.GetComponent<PlayerCar>();
                if (tv == null && pc == null) continue;
                float s = tv != null ? tv.speed : pc.SpeedKmh / 3.6f;
                bool close = (r.position - n.conflict).sqrMagnitude < 9f;
                if (s > 0.4f || close) return false;      // waiting vehicles at other stop lines do not block
            }
            return true;
        }
    }
}
