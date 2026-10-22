using System.Collections.Generic;
using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>GPS over the lane graph: BFS route, next-turn instruction, distance to destination.</summary>
    public class Navigation : MonoBehaviour
    {
        public static Navigation Instance { get; private set; }
        public PlayerCar car;
        public Vector3 Destination { get; private set; }
        public bool HasRoute { get; private set; }
        public List<int> Route { get; } = new List<int>();
        public string Instruction { get; private set; } = "";
        public float DistanceToDestination { get; private set; }
        public string DestinationName { get; private set; } = "";

        float replan;

        void Awake() => Instance = this;

        public void SetDestination(Vector3 p, string name)
        {
            Destination = p; DestinationName = name; HasRoute = true; replan = 0f;
        }

        public void Clear() { HasRoute = false; Route.Clear(); Instruction = ""; }

        void Update()
        {
            if (!HasRoute || car == null || LaneGraph.Instance == null) return;
            replan -= Time.deltaTime;
            if (replan <= 0f) { replan = 1f; Plan(); }
            Describe();
        }

        void Plan()
        {
            LaneGraph g = LaneGraph.Instance;
            int start = g.NearestSegment(car.transform.position, out _, out _, out _, 30f);
            int goal = g.NearestSegment(Destination, out _, out _, out _, 60f);
            Route.Clear();
            if (start < 0 || goal < 0) return;
            if (start == goal) { Route.Add(goal); return; }
            var prev = new Dictionary<int, int> { { start, -1 } };
            var q = new Queue<int>(); q.Enqueue(start);
            while (q.Count > 0)
            {
                int n = q.Dequeue();
                if (n == goal) break;
                foreach (int m in g.nodes[n].next) if (!prev.ContainsKey(m)) { prev[m] = n; q.Enqueue(m); }
            }
            if (!prev.ContainsKey(goal)) return;
            for (int n = goal; n != -1; n = prev[n]) Route.Add(n);
            Route.Reverse();
        }

        void Describe()
        {
            LaneGraph g = LaneGraph.Instance;
            DistanceToDestination = Vector3.Distance(car.transform.position, Destination);
            if (DistanceToDestination < 12f) { Instruction = "You have arrived at " + DestinationName + "."; return; }
            if (Route.Count < 2) { Instruction = "Calculating route..."; return; }
            float along = 0f;
            Vector3 last = car.transform.position;
            for (int i = 1; i < Route.Count; i++)
            {
                LaneNode n = g.nodes[Route[i]];
                along += Vector3.Distance(last, n.pos); last = n.pos;
                if (n.junction && n.turn != 0)
                {
                    string dir = n.turn < 0 ? "left" : "right";
                    Instruction = along < 20f ? $"Turn {dir} now." : $"Turn {dir} in {Mathf.Round(along / 10f) * 10f:0} metres.";
                    return;
                }
                if (n.junction && n.turn == 0 && n.lanes == 0 && along < 60f) { Instruction = "Enter the roundabout and follow the route."; return; }
            }
            Instruction = $"Continue straight for {Mathf.Round(along / 10f) * 10f:0} metres.";
        }
    }
}
