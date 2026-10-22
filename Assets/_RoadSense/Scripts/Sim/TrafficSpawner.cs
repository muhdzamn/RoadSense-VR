using System.Collections.Generic;
using UnityEngine;

namespace RoadSense.Sim
{
    public class TrafficSpawner : MonoBehaviour
    {
        public GameObject carPrefab, busPrefab, motorcyclePrefab;
        public Transform player;
        public int cars = 28, buses = 4, motorcycles = 6;
        [Range(0f, 2f)] public float density = 1f;
        public Color[] palette = { new Color(.85f, .85f, .87f), new Color(.1f, .1f, .12f), new Color(.6f, .1f, .1f), new Color(.15f, .25f, .55f), new Color(.75f, .75f, .78f), new Color(.2f, .45f, .3f), new Color(.9f, .75f, .2f) };

        readonly List<Vector3> used = new List<Vector3>();

        void Start()
        {
            LaneGraph g = LaneGraph.Instance;
            if (g == null || g.nodes.Length == 0) return;
            Spawn(carPrefab, Mathf.RoundToInt(cars * density), g, 55f);
            Spawn(busPrefab, Mathf.RoundToInt(buses * density), g, 45f);
            Spawn(motorcyclePrefab, Mathf.RoundToInt(motorcycles * density), g, 50f);
        }

        void Spawn(GameObject prefab, int count, LaneGraph g, float maxKmh)
        {
            if (prefab == null) return;
            int placed = 0;
            for (int tries = 0; placed < count && tries < count * 40; tries++)
            {
                int i = Random.Range(0, g.nodes.Length);
                LaneNode n = g.nodes[i];
                if (n.junction || n.stopLine || n.next.Length == 0) continue;
                if (player != null && (n.pos - player.position).sqrMagnitude < 40f * 40f) continue;
                bool crowded = false;
                foreach (Vector3 u in used) if ((u - n.pos).sqrMagnitude < 20f * 20f) { crowded = true; break; }
                if (crowded) continue;

                GameObject go = Instantiate(prefab, transform);
                TrafficVehicle tv = go.GetComponent<TrafficVehicle>();
                tv.maxSpeedKmh = maxKmh * Random.Range(0.85f, 1f);
                tv.Place(i);
                Paint(go);
                used.Add(n.pos);
                placed++;
            }
        }

        void Paint(GameObject go)
        {
            Color c = palette[Random.Range(0, palette.Length)];
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", c);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                if (r.name == "Body") r.SetPropertyBlock(block);
        }
    }
}
