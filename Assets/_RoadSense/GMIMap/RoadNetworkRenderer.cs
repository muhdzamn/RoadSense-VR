using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Renders an OSM road network (roads_gmi.json) as dark-mode map geometry,
/// like the Google Maps dark theme in the reference screenshot.
/// Each road becomes a flat 3D ribbon mesh whose width depends on its
/// OSM "highway" classification. No external packages needed.
/// </summary>
public class RoadNetworkRenderer : MonoBehaviour
{
    [Header("Data")]
    [Tooltip("Drag roads_gmi.json here (import it as a TextAsset).")]
    public TextAsset roadJson;

    [Header("Style (tuned to match dark-map screenshot)")]
    public Color backgroundColor = new Color(0.086f, 0.125f, 0.180f); // deep navy
    public float widthScale = 1f;
    public float heightStep = 0.05f;   // vertical gap between layers so wide roads don't z-fight

    // highway class -> (width in meters, color, layer)  layer: bigger = drawn higher
    private static readonly Dictionary<string, RoadStyle> Styles = new Dictionary<string, RoadStyle>
    {
        { "tertiary",      new RoadStyle(8f,  new Color(0.34f, 0.45f, 0.62f), 3) },
        { "tertiary_link", new RoadStyle(6f,  new Color(0.31f, 0.41f, 0.57f), 3) },
        { "residential",   new RoadStyle(4f,  new Color(0.25f, 0.34f, 0.49f), 2) },
        { "unclassified",  new RoadStyle(4f,  new Color(0.25f, 0.34f, 0.49f), 2) },
        { "service",       new RoadStyle(2f,  new Color(0.20f, 0.27f, 0.39f), 1) },
        { "path",          new RoadStyle(1f,  new Color(0.16f, 0.21f, 0.31f), 0) },
        { "footway",       new RoadStyle(1f,  new Color(0.16f, 0.21f, 0.31f), 0) },
        { "cycleway",      new RoadStyle(1f,  new Color(0.16f, 0.21f, 0.31f), 0) },
        { "steps",         new RoadStyle(1f,  new Color(0.16f, 0.21f, 0.31f), 0) },
    };
    private static readonly RoadStyle Fallback = new RoadStyle(3f, new Color(0.22f, 0.30f, 0.43f), 1);

    void Start()
    {
        Camera.main.backgroundColor = backgroundColor;
        Camera.main.clearFlags = CameraClearFlags.SolidColor;
        Build();
    }

    public void Build()
    {
        if (roadJson == null) { Debug.LogError("Assign roadJson first."); return; }
        var data = JsonUtility.FromJson<RoadNetwork>(roadJson.text);
        Debug.Log($"Building {data.roads.Length} roads...");

        foreach (var road in data.roads)
        {
            if (road.points == null || road.points.Length < 2) continue;

            var style = Styles.TryGetValue(road.highway, out var s) ? s : Fallback;
            Vector3[] pts = ToVector3(road.points);
            Mesh mesh = RoadMeshBuilder.Build(pts, style.width * widthScale);

            var go = new GameObject(string.IsNullOrEmpty(road.name) ? $"road_{road.highway}" : road.name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, style.layer * heightStep, 0);

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Unlit/Color"));
            mat.color = style.color;
            mr.sharedMaterial = mat;
        }
    }

    private static Vector3[] ToVector3(Vector2Json[] pts)
    {
        var v = new Vector3[pts.Length];
        for (int i = 0; i < pts.Length; i++)
            v[i] = new Vector3(pts[i].x, 0, pts[i].y); // OSM north -> Unity +Z
        return v;
    }

    // ---------- data classes (JsonUtility-compatible) ----------
    [Serializable] public class RoadNetwork { public float originLat; public float originLon; public Road[] roads; }
    [Serializable] public class Road { public string name; public string highway; public Vector2Json[] points; }
    [Serializable] public class Vector2Json { public float x; public float y; }

    private class RoadStyle
    {
        public float width; public Color color; public int layer;
        public RoadStyle(float w, Color c, int l) { width = w; color = c; layer = l; }
    }

    // ---------- ribbon mesh builder ----------
    public static class RoadMeshBuilder
    {
        public static Mesh Build(Vector3[] pts, float width)
        {
            float half = width * 0.5f;
            int n = pts.Length;
            var verts = new Vector3[n * 2];
            var tris = new int[(n - 1) * 6];

            for (int i = 0; i < n; i++)
            {
                Vector3 dir;
                if (i == 0) dir = (pts[1] - pts[0]).normalized;
                else if (i == n - 1) dir = (pts[n - 1] - pts[n - 2]).normalized;
                else dir = ((pts[i + 1] - pts[i]).normalized + (pts[i] - pts[i - 1]).normalized).normalized;

                Vector3 perp = Vector3.Cross(Vector3.up, dir) * half;
                verts[i * 2]     = pts[i] + perp;
                verts[i * 2 + 1] = pts[i] - perp;
            }

            for (int i = 0; i < n - 1; i++)
            {
                int v = i * 2, t = i * 6;
                tris[t]     = v;     tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }

            var mesh = new Mesh { vertices = verts, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
