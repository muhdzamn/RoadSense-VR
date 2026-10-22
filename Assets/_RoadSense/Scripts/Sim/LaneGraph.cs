using System;
using UnityEngine;

namespace RoadSense.Sim
{
    [Serializable]
    public class LaneNode
    {
        public Vector3 pos;
        public int[] next = new int[0];
        public float speedLimit = 50f;      // km/h
        public int signal = -1;             // index into LaneGraph.signals
        public int axis;                    // 0 = north/south approaches, 1 = east/west
        public bool stopLine, stopSign, giveWay, junction;
        public int turn;                    // junction connectors: -1 left, 0 straight, 1 right
        public Vector3 conflict;            // centre of the area that must be clear before proceeding
        public float conflictRadius = 8f;
        public int lane, lanes;             // lane index from the centre line, lanes per direction
    }

    /// <summary>Waypoint graph for AI traffic and for lane/turn checks on the player. Left-hand traffic.</summary>
    public class LaneGraph : MonoBehaviour
    {
        public LaneNode[] nodes = new LaneNode[0];
        public TrafficLight[] signals = new TrafficLight[0];
        public static LaneGraph Instance { get; private set; }

        void Awake() => Instance = this;

        /// <summary>Closest lane segment to p. Returns the start node index or -1 when further than maxDist from any lane.</summary>
        public int NearestSegment(Vector3 p, out Vector3 closest, out Vector3 dir, out float lateral, float maxDist = 10f)
        {
            int best = -1; float bestSqr = maxDist * maxDist; closest = p; dir = Vector3.forward; lateral = 0f;
            float cull = (maxDist + 25f) * (maxDist + 25f);
            for (int i = 0; i < nodes.Length; i++)
            {
                LaneNode a = nodes[i];
                if ((a.pos - p).sqrMagnitude > cull) continue;
                foreach (int j in a.next)
                {
                    Vector3 ab = nodes[j].pos - a.pos;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a.pos, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
                    Vector3 c = a.pos + ab * t;
                    float d = (c - p).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = i; closest = c; dir = ab.normalized; }
                }
            }
            if (best >= 0) lateral = Vector3.Dot(p - closest, Vector3.Cross(Vector3.up, dir));
            return best;
        }
    }
}
