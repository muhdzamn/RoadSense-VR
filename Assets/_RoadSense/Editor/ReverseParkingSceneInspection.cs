#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ReverseParkingSceneInspection
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class BodyInfo { public string path, mesh; public Vector3 center, size, position, scale, euler; }
    [Serializable] sealed class EnvironmentReport { public List<BodyInfo> renderers = new List<BodyInfo>(); public List<SubmeshInfo> submeshes = new List<SubmeshInfo>(); }
    [Serializable] sealed class SubmeshInfo { public string path, material; public int index, triangleCount; public Vector3 center, size; }
    [Serializable] sealed class RaisedTriangle { public float distance; public Vector3 center, normal, a, b, c; }
    [Serializable] sealed class RaisedTriangleList { public RaisedTriangle[] items; }
    [Serializable] sealed class Report
    {
        public string scene;
        public Vector3 lotPosition, lotScale, lotEuler, playerPosition, playerScale, playerColliderSize, spawn, target;
        public Vector2 baySize;
        public List<BodyInfo> colliders = new List<BodyInfo>(), parkedCars = new List<BodyInfo>();
        public List<string> targetHits = new List<string>();
    }
    [MenuItem("Tools/RoadSense/Inspect Current Reverse Parking Scene")]
    public static void Run()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || SceneManager.sceneCount != 1) throw new InvalidOperationException("Open the current Driving scene alone.");
        var lot = GameObject.Find("ParkingLotUF") ?? throw new InvalidOperationException("ParkingLotUF missing");
        var scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        var player = UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
        var report = new Report
        {
            scene = scene.path, lotPosition = lot.transform.position, lotScale = lot.transform.localScale, lotEuler = lot.transform.eulerAngles,
            playerPosition = player.transform.position, playerScale = player.transform.localScale,
            playerColliderSize = player.GetComponent<BoxCollider>() ? player.GetComponent<BoxCollider>().bounds.size : Vector3.zero,
            spawn = scenario ? scenario.spawnPoint.position : Vector3.zero, target = scenario ? scenario.targetParkingSpace.position : Vector3.zero,
            baySize = scenario ? scenario.baySize : Vector2.zero
        };
        foreach (var c in lot.GetComponentsInChildren<Collider>(true))
            report.colliders.Add(new BodyInfo { path = Path(c.transform), center = c.bounds.center, size = c.bounds.size, position = c.transform.position, scale = c.transform.lossyScale, euler = c.transform.eulerAngles });
        var cars = lot.transform.Find("Cars");
        if (cars) foreach (Renderer r in cars.GetComponentsInChildren<Renderer>(true))
            report.parkedCars.Add(new BodyInfo { path = Path(r.transform), center = r.bounds.center, size = r.bounds.size, position = r.transform.position, scale = r.transform.lossyScale, euler = r.transform.eulerAngles });
        if (scenario)
            foreach (var hit in Physics.RaycastAll(scenario.targetParkingSpace.position + Vector3.up * 2f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                report.targetHits.Add(Path(hit.collider.transform) + " point=" + hit.point + " normal=" + hit.normal);
        Directory.CreateDirectory("Logs/ReverseParking"); File.WriteAllText("Logs/ReverseParking/current-inspection.json", JsonUtility.ToJson(report, true));
        if (scenario) Capture(scenario.targetParkingSpace, lot.transform);
    }
    public static void RunCandidates()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var lot = GameObject.Find("ParkingLotUF") ?? throw new InvalidOperationException("ParkingLotUF missing");
        var scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        var markers = new GameObject("Reverse Parking Candidate Inspection");
        try
        {
            for (int i = -3; i <= 3; i++)
            {
                float x = i * .2f;
                var label = new GameObject("Candidate_" + i, typeof(TextMesh));
                label.transform.SetParent(markers.transform, false);
                label.transform.position = lot.transform.TransformPoint(new Vector3(x, .25f, -.30f));
                label.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                var text = label.GetComponent<TextMesh>(); text.text = i.ToString(); text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.fontSize = 48; text.characterSize = .06f; text.color = Color.cyan;
            }
            if (scenario) Capture(scenario.targetParkingSpace, lot.transform);
        }
        finally { UnityEngine.Object.DestroyImmediate(markers); }
    }
    static void Capture(Transform target, Transform lot)
    {
        CaptureOne(target.position + Vector3.up * 12f, Quaternion.LookRotation(Vector3.down, lot.forward), 14f, "Logs/ReverseParking/lot-topdown.png");
        CaptureOne(target.position + Vector3.up * 3f, Quaternion.LookRotation(Vector3.down, lot.forward), 3.2f, "Logs/ReverseParking/target-topdown.png");
    }
    static void CaptureOne(Vector3 position, Quaternion rotation, float size, string path)
    {
        var go = new GameObject("Reverse Parking Inspection Camera", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave;
        RenderTexture rt = null; Texture2D tex = null;
        try
        {
            var cam = go.GetComponent<Camera>(); cam.transform.SetPositionAndRotation(position, rotation); cam.orthographic = true; cam.orthographicSize = size; cam.nearClipPlane = .01f; cam.farClipPlane = 100f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.12f, .14f, .18f);
            rt = new RenderTexture(1400, 1000, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            tex = new Texture2D(1400, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 1000), 0, 0); tex.Apply(); File.WriteAllBytes(path, tex.EncodeToPNG());
        }
        finally { RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    public static void InspectEnvironment()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var lot = GameObject.Find("ParkingLotUF"); var report = new EnvironmentReport();
        foreach (var renderer in lot.GetComponentsInChildren<Renderer>(true))
        {
            var filter = renderer.GetComponent<MeshFilter>();
            report.renderers.Add(new BodyInfo { path = Path(renderer.transform), mesh = filter && filter.sharedMesh ? filter.sharedMesh.name : "", center = renderer.bounds.center, size = renderer.bounds.size, position = renderer.transform.position, scale = renderer.transform.lossyScale, euler = renderer.transform.eulerAngles });
        }
        foreach (var renderer in lot.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.name != "ParkingLot" && renderer.name != "Pave") continue;
            var filter = renderer.GetComponent<MeshFilter>(); var mesh = filter ? filter.sharedMesh : null; if (!mesh) continue;
            var materials = renderer.sharedMaterials; var vertices = mesh.vertices;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var triangles = mesh.GetTriangles(i); if (triangles.Length == 0) continue;
                var first = renderer.transform.TransformPoint(vertices[triangles[0]]); var bounds = new Bounds(first, Vector3.zero);
                foreach (var index in triangles) bounds.Encapsulate(renderer.transform.TransformPoint(vertices[index]));
                report.submeshes.Add(new SubmeshInfo { path = Path(renderer.transform), index = i, material = i < materials.Length && materials[i] ? materials[i].name : "", triangleCount = triangles.Length / 3, center = bounds.center, size = bounds.size });
            }
        }
        File.WriteAllText("Logs/ReverseParking/environment-inspection.json", JsonUtility.ToJson(report, true));
    }
    public static void CaptureRaisedDivider()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        var renderer = GameObject.Find("ParkingLotUF").transform.Find("ParkingLot").GetComponent<MeshRenderer>();
        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh; var sourceVertices = mesh.vertices; var vertices = new List<Vector3>(); var triangles = new List<int>(); var nearest = new List<RaisedTriangle>();
        for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
        {
            var sourceTriangles = mesh.GetTriangles(submesh);
            for (int i = 0; i < sourceTriangles.Length; i += 3)
            {
                var a = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i]]); var b = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i + 1]]); var c = renderer.transform.TransformPoint(sourceVertices[sourceTriangles[i + 2]]);
                if (Mathf.Max(a.y, b.y, c.y) < .34f) continue;
                var center = (a + b + c) / 3f; nearest.Add(new RaisedTriangle { center = center, normal = Vector3.Cross(b - a, c - a).normalized, a = a, b = b, c = c, distance = Vector2.Distance(new Vector2(center.x, center.z), new Vector2(scenario.targetParkingSpace.position.x, scenario.targetParkingSpace.position.z)) });
                int index = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            }
        }
        var raised = new Mesh { name = "Raised Parking Geometry Preview" }; raised.SetVertices(vertices); raised.SetTriangles(triangles, 0); raised.RecalculateNormals(); raised.RecalculateBounds();
        var go = new GameObject("Raised Parking Geometry Preview", typeof(MeshFilter), typeof(MeshRenderer)); go.hideFlags = HideFlags.HideAndDontSave; go.GetComponent<MeshFilter>().sharedMesh = raised;
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")); material.color = new Color(1f, .05f, .05f, 1f); go.GetComponent<MeshRenderer>().sharedMaterial = material;
        Debug.Log("RAISED_GEOMETRY triangles=" + triangles.Count / 3 + " bounds=" + raised.bounds);
        File.WriteAllText("Logs/ReverseParking/nearest-raised-triangles.json", JsonUtility.ToJson(new RaisedTriangleList { items = nearest.OrderBy(t => t.distance).Take(60).ToArray() }, true));
        CaptureOne(scenario.targetParkingSpace.position + Vector3.up * 10f, Quaternion.LookRotation(Vector3.down, GameObject.Find("ParkingLotUF").transform.forward), 8f, "Logs/ReverseParking/raised-divider-preview.png");
        UnityEngine.Object.DestroyImmediate(go);
        var nearVertices = new List<Vector3>(); var nearTriangles = new List<int>();
        foreach (var triangle in nearest.Where(t => t.distance < 2f)) { int index = nearVertices.Count; nearVertices.Add(triangle.a); nearVertices.Add(triangle.b); nearVertices.Add(triangle.c); nearTriangles.Add(index); nearTriangles.Add(index + 1); nearTriangles.Add(index + 2); }
        var nearMesh = new Mesh { name = "Nearest Raised Divider Preview" }; nearMesh.SetVertices(nearVertices); nearMesh.SetTriangles(nearTriangles, 0); nearMesh.RecalculateNormals(); nearMesh.RecalculateBounds();
        var nearGo = new GameObject("Nearest Raised Divider Preview", typeof(MeshFilter), typeof(MeshRenderer)); nearGo.hideFlags = HideFlags.HideAndDontSave; nearGo.GetComponent<MeshFilter>().sharedMesh = nearMesh; nearGo.GetComponent<MeshRenderer>().sharedMaterial = material;
        scenario.participantRoot.SetActive(true); CaptureOne(scenario.targetParkingSpace.position + Vector3.up * 4f, Quaternion.LookRotation(Vector3.down, GameObject.Find("ParkingLotUF").transform.forward), 2.5f, "Logs/ReverseParking/nearest-divider-preview.png"); scenario.participantRoot.SetActive(false);
        UnityEngine.Object.DestroyImmediate(nearGo); UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(raised); UnityEngine.Object.DestroyImmediate(nearMesh);
    }
    public static void ProbeSurface()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        var parking = GameObject.Find("ParkingLotUF").transform.Find("ParkingLot");
        var filter = parking.GetComponent<MeshFilter>();
        var collider = parking.gameObject.AddComponent<MeshCollider>(); collider.sharedMesh = filter.sharedMesh; Physics.SyncTransforms();
        Debug.Log("PAVEMENT_BOUNDS local=" + filter.sharedMesh.bounds + " world=" + parking.GetComponent<Renderer>().bounds + " target=" + scenario.targetParkingSpace.position);
        foreach (var hit in Physics.RaycastAll(scenario.targetParkingSpace.position + Vector3.up * 2f, Vector3.down, 4f).OrderBy(h => h.distance))
            Debug.Log("PAVEMENT_HIT collider=" + hit.collider.name + " point=" + hit.point + " normal=" + hit.normal);
        UnityEngine.Object.DestroyImmediate(collider);
    }
    static string Path(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
}
#endif
