using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using RoadSense.Sim;
using Object = UnityEngine.Object;

namespace RoadSense.EditorTools
{
    /// <summary>
    /// Tools/RoadSense/Build Sim City. Generates a 5x5 grid learner city (left-hand traffic) into RoadSenceNewMap:
    /// roads, lane graph, signals, stop/give-way junctions, crossings, parking bays, vehicle prefabs, player car, cameras, HUD.
    /// Re-running rebuilds everything under the RoadSense_Sim root. ponytail: primitive-box city; swap Box/Vehicle helpers for art prefabs later.
    /// </summary>
    public static class SimSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/RoadSenceNewMap.unity";
        const string Out = "Assets/_RoadSense/Sim";
        const string RootName = "RoadSense_Sim";
        const string StopSignPrefab = "Assets/_RoadSense/CityUpgrade/Streetscape/Berhenti octagonal sign.prefab";
        static readonly float[] Grid = { -300f, -150f, 0f, 150f, 300f };
        const float StopOffset = 3f;                                  // stop line distance beyond the junction pad edge
        static readonly Rect lot = new Rect(154f, 25f, 40f, 80f);     // parking area: x, z, width, depth

        class Arm
        {
            public Junction j; public Vector3 d; public bool major;
            public float HalfW => major ? 8f : 4f;
            public int Lanes => major ? 2 : 1;
            public float LaneW => major ? 3.6f : 4f;
            public float Limit => major ? 50f : 30f;
            public int Axis => d.z != 0f ? 0 : 1;
            public Vector3 In => -d;                                  // travel direction of traffic arriving on this arm
            public float pad;                                         // junction centre to pad edge along d
            public int[] inNode, outNode;
            public bool signal, stopSign, giveWay;
        }
        class Junction
        {
            public Vector3 pos; public int ix, iz;
            public readonly List<Arm> arms = new List<Arm>();
            public int signalIndex = -1;
            public Arm Find(Vector3 d) => arms.FirstOrDefault(a => Vector3.Dot(a.d, d) > .9f);
        }
        class Batch { public Material mat; public readonly List<CombineInstance> parts = new List<CombineInstance>(); }

        static Transform root, roadsT, controlsT, blocksT, goalsT;
        static Material asphalt, white, yellow, concrete, kerbMat, grassMat, trunk, leaf, metal, glass, paint, bayGreen, bayBlue, bayYellow;
        static Material[] lampMats, facades;
        static Mesh cube, cylinder, sphere;
        static Font font;
        static readonly List<Junction> junctions = new List<Junction>();
        static readonly List<LaneNode> nodes = new List<LaneNode>();
        static readonly List<List<int>> links = new List<List<int>>();
        static readonly List<TrafficLight> signals = new List<TrafficLight>();
        static readonly List<Light> lamps = new List<Light>();
        static readonly Dictionary<string, Batch> batches = new Dictionary<string, Batch>();
        static ParkingBay forwardBay, reverseBay, parallelBay;
        static RenderTexture mirrorRt, minimapRt;
        static Light sun;

        [MenuItem("Tools/RoadSense/Build Sim City (RoadSenceNewMap)")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode first.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            if (AssetDatabase.IsValidFolder(Out + "/Meshes")) AssetDatabase.DeleteAsset(Out + "/Meshes");
            foreach (string f in new[] { Out + "/Meshes", Out + "/Materials", Out + "/Prefabs" }) Directory.CreateDirectory(f);
            AssetDatabase.Refresh();
            try
            {
                string[] owned = { RootName, "Main Camera", "Directional Light" };
                foreach (GameObject go in scene.GetRootGameObjects()) if (owned.Contains(go.name)) Object.DestroyImmediate(go);
                junctions.Clear(); nodes.Clear(); links.Clear(); signals.Clear(); lamps.Clear(); batches.Clear();
                UnityEngine.Random.InitState(2026);
                cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                Step("Materials", .05f); Materials();
                root = Group(RootName, null);
                roadsT = Group("01 Roads", root); controlsT = Group("02 Controls", root); blocksT = Group("03 Blocks", root); goalsT = Group("Goals", root);
                Step("Lane graph", .15f); BuildJunctions(); BuildGraph();
                Step("Roads", .30f); BuildRoads();
                Step("Signals and zones", .45f); BuildControls();
                Step("Parking and blocks", .60f); BuildParking(); BuildBlocks();
                Step("Vehicles and player", .75f);
                GameObject carPrefab = Vehicle("TrafficCar", new Vector3(1.8f, 1.3f, 4.2f), .33f, .8f, 1.35f);
                GameObject busPrefab = Vehicle("TrafficBus", new Vector3(2.5f, 2.8f, 10.5f), .5f, 1.05f, 3.5f);
                GameObject motoPrefab = Vehicle("TrafficMotorcycle", new Vector3(.6f, .9f, 2f), .3f, 0f, .7f);
                PlayerCar pc = BuildPlayer();
                BuildCameras(pc);
                Step("Managers and HUD", .85f);
                WorldSettings ws = BuildSim(pc, carPrefab, busPrefab, motoPrefab);
                BuildHud(pc, ws);
                Flush(roadsT);
                Verify();
                EditorSceneManager.MarkSceneDirty(scene);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save " + ScenePath);
                SceneView view = SceneView.lastActiveSceneView;
                if (view != null) view.LookAt(new Vector3(0, 0, 0), Quaternion.Euler(50, -30, 0), 500, false, true);
                Debug.Log($"[SimSceneBuilder] Built {ScenePath}: {nodes.Count} lane nodes, {signals.Count} signals, {lamps.Count} street lights.");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static void Step(string what, float p) => EditorUtility.DisplayProgressBar("RoadSense sim city", what, p);
        static Transform Group(string name, Transform parent) { var go = new GameObject(name); go.transform.SetParent(parent, false); return go.transform; }
        static Vector3 Left(Vector3 v) => Vector3.Cross(v, Vector3.up);
        static bool InLot(Vector3 p) => lot.Contains(new Vector2(p.x, p.z));
        static Junction At(int ix, int iz) => ix < 0 || iz < 0 || ix > 4 || iz > 4 ? null : junctions[iz * 5 + ix];

        // ------------------------------------------------------------------ materials and meshes
        static Material Mat(string name, Color c, float smooth = .2f, Color? emission = null)
        {
            string path = Out + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name }; AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.enableInstancing = true;
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
            EditorUtility.SetDirty(m); return m;
        }
        static void Materials()
        {
            asphalt = Mat("Sim Asphalt", new Color(.23f, .24f, .25f), .08f);
            white = Mat("Sim Marking White", new Color(.92f, .92f, .88f));
            yellow = Mat("Sim Marking Yellow", new Color(.95f, .72f, .15f));
            concrete = Mat("Sim Pavement", new Color(.66f, .64f, .58f));
            kerbMat = Mat("Sim Kerb", new Color(.5f, .5f, .48f));
            grassMat = Mat("Sim Grass", new Color(.3f, .42f, .22f), .05f);
            trunk = Mat("Sim Trunk", new Color(.32f, .22f, .13f));
            leaf = Mat("Sim Leaf", new Color(.2f, .45f, .18f));
            metal = Mat("Sim Metal", new Color(.15f, .16f, .17f), .5f);
            glass = Mat("Sim Glass", new Color(.2f, .28f, .35f), .9f);
            paint = Mat("Sim Vehicle Paint", Color.white, .6f);
            bayGreen = Mat("Sim Bay Green", new Color(.2f, .7f, .3f));
            bayBlue = Mat("Sim Bay Blue", new Color(.2f, .4f, .9f));
            bayYellow = Mat("Sim Bay Yellow", new Color(.95f, .8f, .2f));
            lampMats = new[]
            {
                Mat("Sim Lamp Red On", Color.red, .3f, Color.red * 2.5f), Mat("Sim Lamp Red Off", new Color(.25f, .05f, .05f), .3f),
                Mat("Sim Lamp Amber On", new Color(1f, .6f, 0f), .3f, new Color(1f, .6f, 0f) * 2.5f), Mat("Sim Lamp Amber Off", new Color(.25f, .15f, .02f), .3f),
                Mat("Sim Lamp Green On", new Color(.1f, 1f, .3f), .3f, new Color(.1f, 1f, .3f) * 2.5f), Mat("Sim Lamp Green Off", new Color(.03f, .22f, .08f), .3f),
            };
            facades = new[]
            {
                Mat("Sim Facade Cream", new Color(.85f, .8f, .7f)), Mat("Sim Facade Brick", new Color(.6f, .35f, .28f)),
                Mat("Sim Facade Teal", new Color(.3f, .55f, .55f)), Mat("Sim Facade Grey", new Color(.55f, .57f, .6f)),
                Mat("Sim Facade Blue", new Color(.35f, .45f, .65f), .5f),
            };
        }
        static void Piece(Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            string key = mat.name + "_" + Mathf.FloorToInt(pos.x / 150f) + "_" + Mathf.FloorToInt(pos.z / 150f);
            if (!batches.TryGetValue(key, out Batch b)) batches[key] = b = new Batch { mat = mat };
            b.parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale) });
        }
        static void Flush(Transform parent)
        {
            foreach (var kv in batches)
            {
                var mesh = new Mesh { name = kv.Key, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.parts.ToArray(), true, true);
                AssetDatabase.CreateAsset(mesh, Out + "/Meshes/" + kv.Key + ".asset");
                var go = new GameObject(kv.Key); go.transform.SetParent(parent, false); go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = kv.Value.mat;
            }
            batches.Clear();
        }
        static void Mark(Vector3 c, Quaternion rot, float across, float along, Material m) => Piece(cube, m, c + Vector3.up * .04f, rot, new Vector3(across, .02f, along));
        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = size; go.transform.localRotation = rot ?? Quaternion.identity;
            go.GetComponent<Renderer>().sharedMaterial = mat; go.isStatic = true;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        // ------------------------------------------------------------------ junctions and lane graph
        static void BuildJunctions()
        {
            for (int iz = 0; iz < 5; iz++) for (int ix = 0; ix < 5; ix++)
            {
                var j = new Junction { pos = new Vector3(Grid[ix], 0f, Grid[iz]), ix = ix, iz = iz };
                bool nsMajor = ix == 2, ewMajor = iz == 2;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (ix + dx < 0 || ix + dx > 4 || iz + dz < 0 || iz + dz > 4) continue;
                    bool major = dx != 0 ? ewMajor : nsMajor;
                    float perpHalf = dx != 0 ? (nsMajor ? 8f : 4f) : (ewMajor ? 8f : 4f);
                    j.arms.Add(new Arm { j = j, d = new Vector3(dx, 0, dz), major = major, pad = perpHalf + 1.5f });
                }
                if (j.arms.Count == 4 && (nsMajor || ewMajor)) foreach (Arm a in j.arms) a.signal = true;
                else if (j.arms.Count == 4) foreach (Arm a in j.arms) a.stopSign = true;
                else if (j.arms.Count == 3) j.arms.First(a => j.Find(-a.d) == null).giveWay = true;   // T-junction: the stem gives way
                junctions.Add(j);
            }
        }
        static int Node(Vector3 p, Arm a, int lane)
        {
            nodes.Add(new LaneNode { pos = p, speedLimit = a.Limit, lane = lane, lanes = a.Lanes, axis = a.Axis });
            links.Add(new List<int>());
            return nodes.Count - 1;
        }
        static void Link(int a, int b) => links[a].Add(b);
        static void BuildGraph()
        {
            foreach (Junction j in junctions) foreach (Arm a in j.arms)
            {
                a.inNode = new int[a.Lanes]; a.outNode = new int[a.Lanes];
                float s = a.pad + StopOffset;
                for (int l = 0; l < a.Lanes; l++)
                {
                    float off = (.5f + l) * a.LaneW;
                    a.inNode[l] = Node(j.pos + a.d * s + Left(a.In) * off, a, l);
                    LaneNode n = nodes[a.inNode[l]];
                    n.stopLine = true; n.stopSign = a.stopSign; n.giveWay = a.giveWay; n.conflict = j.pos; n.conflictRadius = a.pad + 2f;
                    a.outNode[l] = Node(j.pos + a.d * s + Left(a.d) * off, a, l);
                }
            }
            // Straight chains between neighbouring junctions, one per lane and direction.
            foreach (Junction j in junctions) foreach (Arm a in j.arms)
            {
                Arm b = At(j.ix + (int)a.d.x, j.iz + (int)a.d.z).Find(-a.d);
                for (int l = 0; l < a.Lanes; l++)
                {
                    Vector3 p0 = nodes[a.outNode[l]].pos, p1 = nodes[b.inNode[l]].pos;
                    int steps = Mathf.CeilToInt(Vector3.Distance(p0, p1) / 20f), prev = a.outNode[l];
                    for (int i = 1; i < steps; i++) { int n = Node(Vector3.Lerp(p0, p1, i / (float)steps), a, l); Link(prev, n); prev = n; }
                    Link(prev, b.inNode[l]);
                }
            }
            // Junction connectors: inner lane turns right or goes straight, outer lane turns left or goes straight.
            foreach (Junction j in junctions) foreach (Arm a in j.arms) foreach (Arm b in j.arms)
            {
                if (b == a) continue;
                int turn = Mathf.RoundToInt(Vector3.SignedAngle(a.In, b.d, Vector3.up) / 90f);
                for (int l = 0; l < a.Lanes; l++)
                {
                    if (a.Lanes == 2 && (l == 0 ? turn == -1 : turn == 1)) continue;
                    int lo = turn == 0 ? Mathf.Min(l, b.Lanes - 1) : turn > 0 ? 0 : b.Lanes - 1;
                    Vector3 S = nodes[a.inNode[l]].pos, E = nodes[b.outNode[lo]].pos;
                    Vector3 C = turn == 0 ? (S + E) * .5f : S + a.In * Vector3.Dot(E - S, a.In);
                    int prev = a.inNode[l];
                    foreach (float t in new[] { .35f, .7f })
                    {
                        int n = Node((1 - t) * (1 - t) * S + 2 * (1 - t) * t * C + t * t * E, a, l);
                        LaneNode ln = nodes[n]; ln.junction = true; ln.turn = turn;
                        if (prev == a.inNode[l] && turn == 1) { ln.giveWay = true; ln.conflict = j.pos; ln.conflictRadius = a.pad + 1f; }
                        Link(prev, n); prev = n;
                    }
                    Link(prev, b.outNode[lo]);
                }
            }
        }

        // ------------------------------------------------------------------ road geometry
        static void BuildRoads()
        {
            Box("Ground", roadsT, new Vector3(0, -.5f, 0), new Vector3(900, 1, 900), grassMat, true);
            foreach (Junction j in junctions) foreach (Arm a in j.arms)
            {
                if (a.d.x < 0 || a.d.z < 0) continue;                                  // one pass per undirected segment
                Junction k = At(j.ix + (int)a.d.x, j.iz + (int)a.d.z); Arm b = k.Find(-a.d);
                bool ns = a.d.z != 0f; Quaternion rot = Quaternion.LookRotation(a.d); Vector3 L = Left(a.d);
                Vector3 mid = (j.pos + k.pos) * .5f;
                Box(ns ? "Road NS" : "Road EW", roadsT, mid + Vector3.up * (ns ? .01f : 0f), ns ? new Vector3(a.HalfW * 2, .03f, 150) : new Vector3(150, .02f, a.HalfW * 2), asphalt, false);

                float s0 = a.pad + StopOffset + .5f, s1 = 150f - (b.pad + StopOffset + .5f), len = s1 - s0;
                Vector3 c = j.pos + a.d * (s0 + s1) * .5f;
                if (a.major) { Mark(c, rot, .16f, len, yellow); foreach (float o in new[] { -3.6f, 3.6f }) for (float s = s0 + 1; s < s1 - 1; s += 4f) Mark(j.pos + a.d * s + L * o, rot, .12f, 2f, white); }
                else for (float s = s0 + 1; s < s1 - 1; s += 4f) Mark(j.pos + a.d * s, rot, .12f, 2f, white);
                foreach (float side in new[] { -1f, 1f })
                {
                    Mark(c + L * side * (a.HalfW - .3f), rot, .12f, len, white);
                    float pav0 = (ns ? a.pad - 1.5f + .15f : a.pad - 1.5f + 3.65f), pav1 = 150f - (ns ? b.pad - 1.5f + .15f : b.pad - 1.5f + 3.65f);
                    for (float s = pav0; s < pav1; s += 5f)
                    {
                        float l2 = Mathf.Min(5f, pav1 - s); Vector3 p = j.pos + a.d * (s + l2 * .5f);
                        if (InLot(p + L * side * (a.HalfW + 2f))) continue;
                        Piece(cube, concrete, p + L * side * (a.HalfW + 1.9f) + Vector3.up * .075f, rot, new Vector3(3.5f, .15f, l2));
                        Piece(cube, kerbMat, p + L * side * (a.HalfW + .15f) + Vector3.up * .1f, rot, new Vector3(.3f, .2f, l2));
                    }
                    for (float s = s0 + 10f; s < s1 - 5f; s += 25f)
                    {
                        Vector3 p = j.pos + a.d * s + L * side * (a.HalfW + 5.5f);
                        if (InLot(p)) continue;
                        Piece(cylinder, trunk, p + Vector3.up * 1.5f, Quaternion.identity, new Vector3(.35f, 1.5f, .35f));
                        Piece(sphere, leaf, p + Vector3.up * 4.2f, Quaternion.identity, Vector3.one * 4.5f);
                    }
                }
                for (float s = s0 + 20f; s < s1 - 10f; s += 50f)
                {
                    float side = Mathf.Repeat(s, 100f) < 50f ? 1f : -1f;
                    Vector3 p = j.pos + a.d * s + L * side * (a.HalfW + 1.9f);
                    if (InLot(p)) continue;
                    Piece(cylinder, metal, p + Vector3.up * 2.6f, Quaternion.identity, new Vector3(.12f, 2.6f, .12f));
                    Piece(cube, metal, p + Vector3.up * 5.3f - L * side * .8f, Quaternion.identity, ns ? new Vector3(1.8f, .12f, .15f) : new Vector3(.15f, .12f, 1.8f));
                    var lgo = new GameObject("Street light"); lgo.transform.SetParent(blocksT, false); lgo.transform.position = p + Vector3.up * 5.2f - L * side * 1.5f;
                    Light lt = lgo.AddComponent<Light>(); lt.type = LightType.Point; lt.range = 22f; lt.intensity = 3f; lt.color = new Color(1f, .9f, .7f); lt.enabled = false;
                    lamps.Add(lt);
                }
            }
        }

        // ------------------------------------------------------------------ signals, signs, zones, crossings
        static void BuildControls()
        {
            foreach (Junction j in junctions)
            {
                TrafficLight tl = null;
                if (j.arms[0].signal)
                {
                    var sg = new GameObject($"Signal ({j.pos.x:0},{j.pos.z:0})"); sg.transform.SetParent(controlsT, false); sg.transform.position = j.pos;
                    tl = sg.AddComponent<TrafficLight>(); tl.offset = UnityEngine.Random.Range(0f, 37f);
                    tl.redOn = lampMats[0]; tl.redOff = lampMats[1]; tl.amberOn = lampMats[2]; tl.amberOff = lampMats[3]; tl.greenOn = lampMats[4]; tl.greenOff = lampMats[5];
                    tl.red0 = new Renderer[0]; tl.amber0 = new Renderer[0]; tl.green0 = new Renderer[0]; tl.red1 = new Renderer[0]; tl.amber1 = new Renderer[0]; tl.green1 = new Renderer[0];
                    j.signalIndex = signals.Count; signals.Add(tl);
                }
                float ext = j.arms.Max(a => a.pad) + 12f;
                var tc = new GameObject($"TurnCheck ({j.pos.x:0},{j.pos.z:0})"); tc.transform.SetParent(controlsT, false); tc.transform.position = j.pos;
                var tcc = tc.AddComponent<BoxCollider>(); tcc.isTrigger = true; tcc.center = Vector3.up * 1.5f; tcc.size = new Vector3(ext * 2, 3f, ext * 2);
                tc.AddComponent<TurnCheckZone>();

                foreach (Arm a in j.arms)
                {
                    Quaternion rot = Quaternion.LookRotation(a.d); Vector3 L = Left(a.In);
                    float s = a.pad + StopOffset;
                    Vector3 lineC = j.pos + a.d * s + L * (a.HalfW * .5f);
                    if (a.giveWay) for (float x = -a.HalfW * .5f + .6f; x < a.HalfW * .5f - .3f; x += 1.2f) Mark(lineC + L * x, rot, .6f, .4f, white);
                    else if (a.signal || a.stopSign) Mark(lineC, rot, a.HalfW - .4f, .4f, white);

                    if (a.signal)
                    {
                        for (int l = 0; l < a.Lanes; l++) nodes[a.inNode[l]].signal = j.signalIndex;
                        Vector3 zc = j.pos + a.d * (a.pad + 1.3f);
                        for (float x = -a.HalfW + .6f; x <= a.HalfW - .6f; x += 1f) Mark(zc + L * x, rot, .5f, 2.4f, white);
                        SignalHead(tl, j, a);
                        Crossing(tl, a, zc);
                        Zone<SignalStopZone>(j, a, z => { z.light = tl; z.axis = a.Axis; z.forward = a.In; });
                    }
                    else if (a.stopSign || a.giveWay)
                    {
                        Zone<StopSignZone>(j, a, z => { z.stopSign = a.stopSign; z.forward = a.In; z.conflict = j.pos; z.conflictRadius = a.pad + 3f; });
                        if (a.stopSign) StopSign(j, a);
                    }
                }
            }
        }
        static void Zone<T>(Junction j, Arm a, Action<T> setup) where T : Component
        {
            var go = new GameObject(typeof(T).Name + $" ({j.pos.x:0},{j.pos.z:0}) from {a.d}"); go.transform.SetParent(controlsT, false);
            go.transform.SetPositionAndRotation(j.pos + a.d * (a.pad + StopOffset + 4f) + Left(a.In) * (a.HalfW * .5f), Quaternion.LookRotation(a.In));
            var c = go.AddComponent<BoxCollider>(); c.isTrigger = true; c.center = Vector3.up * 1.25f; c.size = new Vector3(a.HalfW, 2.5f, 8f);
            setup(go.AddComponent<T>());
        }
        static void SignalHead(TrafficLight tl, Junction j, Arm a)
        {
            Vector3 L = Left(a.In);
            Vector3 p = j.pos + a.d * (a.pad + StopOffset + 1f) + L * (a.HalfW + 1f);
            Piece(cylinder, metal, p + Vector3.up * 2.2f, Quaternion.identity, new Vector3(.12f, 2.2f, .12f));
            Quaternion rot = Quaternion.LookRotation(a.d);
            Piece(cube, metal, p + Vector3.up * 4f, rot, new Vector3(.45f, 1.25f, .3f));
            var lampsHere = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube); lamp.name = new[] { "Red", "Amber", "Green" }[i];
                lamp.transform.SetParent(tl.transform, true); Object.DestroyImmediate(lamp.GetComponent<Collider>());
                lamp.transform.SetPositionAndRotation(p + Vector3.up * (4.35f - i * .35f) + a.d * .18f, rot); lamp.transform.localScale = new Vector3(.28f, .28f, .1f);
                lampsHere[i] = lamp.GetComponent<Renderer>(); lampsHere[i].sharedMaterial = lampMats[i * 2 + 1];
            }
            if (a.Axis == 0) { tl.red0 = tl.red0.Append(lampsHere[0]).ToArray(); tl.amber0 = tl.amber0.Append(lampsHere[1]).ToArray(); tl.green0 = tl.green0.Append(lampsHere[2]).ToArray(); }
            else { tl.red1 = tl.red1.Append(lampsHere[0]).ToArray(); tl.amber1 = tl.amber1.Append(lampsHere[1]).ToArray(); tl.green1 = tl.green1.Append(lampsHere[2]).ToArray(); }
        }
        static void Crossing(TrafficLight tl, Arm a, Vector3 zc)
        {
            var go = new GameObject("Crossing"); go.transform.SetParent(tl.transform, true); go.transform.position = zc;
            var pc = go.AddComponent<PedestrianCrossing>(); pc.light = tl; pc.axis = a.Axis;
            Vector3 k1 = zc + Left(a.d) * (a.HalfW + 2f) + Vector3.up * .15f, k2 = zc - Left(a.d) * (a.HalfW + 2f) + Vector3.up * .15f;
            Vector3[] path = { k1 + a.d * 30f, k1, k2, k2 + a.d * 30f };
            if (a.d.x + a.d.z < 0) Array.Reverse(path);
            var ped = new GameObject("Pedestrian"); ped.transform.SetParent(controlsT, false); ped.transform.position = path[0];
            ped.AddComponent<Rigidbody>().isKinematic = true;
            var cap = ped.AddComponent<CapsuleCollider>(); cap.center = Vector3.up * .9f; cap.height = 1.8f; cap.radius = .3f;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); body.name = "Body"; Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(ped.transform, false); body.transform.localPosition = Vector3.up * .9f; body.transform.localScale = new Vector3(.6f, .9f, .6f);
            body.GetComponent<Renderer>().sharedMaterial = paint;
            var p = ped.AddComponent<Pedestrian>(); p.path = path; p.crossing = pc; p.crossingSegment = 1;
        }
        static void StopSign(Junction j, Arm a)
        {
            Vector3 p = j.pos + a.d * (a.pad + StopOffset + 1f) + Left(a.In) * (a.HalfW + 1f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StopSignPrefab);
            if (prefab != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, controlsT);
                go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(a.d));
                return;
            }
            Piece(cylinder, metal, p + Vector3.up * 1.2f, Quaternion.identity, new Vector3(.08f, 1.2f, .08f));
            Piece(cylinder, lampMats[0], p + Vector3.up * 2.6f, Quaternion.LookRotation(a.d) * Quaternion.Euler(90, 0, 0), new Vector3(.8f, .03f, .8f));
        }

        // ------------------------------------------------------------------ parking and blocks
        static void BuildParking()
        {
            Box("Parking lot", blocksT, new Vector3(lot.center.x, .01f, lot.center.y), new Vector3(lot.width, .03f, lot.height), asphalt, false);
            forwardBay = Bay("Forward bay (green)", new Vector3(184, 0, 40), 90, ParkingKind.Forward, bayGreen, new Vector2(2.8f, 5.4f));
            reverseBay = Bay("Reverse bay (blue)", new Vector3(184, 0, 52), 90, ParkingKind.Reverse, bayBlue, new Vector2(2.8f, 5.4f));
            parallelBay = Bay("Parallel bay (yellow)", new Vector3(161, 0, 85), 0, ParkingKind.Parallel, bayYellow, new Vector2(2.6f, 7f));
            ParkedCar(new Vector3(161, 0, 85 + 3.5f + 2.8f), 0); ParkedCar(new Vector3(161, 0, 85 - 3.5f - 2.8f), 0);
            ParkedCar(new Vector3(184, 0, 46), 90); ParkedCar(new Vector3(184, 0, 34), 90); ParkedCar(new Vector3(184, 0, 58), 90);
            Goal("parkingBayGoal", new Vector3(172, 0, 65));
        }
        static ParkingBay Bay(string name, Vector3 pos, float yaw, ParkingKind kind, Material mat, Vector2 size)
        {
            var go = new GameObject(name); go.transform.SetParent(blocksT, false); go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var c = go.AddComponent<BoxCollider>(); c.isTrigger = true; c.center = Vector3.up; c.size = new Vector3(size.x + .6f, 2f, size.y + .6f);
            var bay = go.AddComponent<ParkingBay>(); bay.kind = kind; bay.size = size;
            Box("Outline", go.transform, Vector3.up * .035f, new Vector3(size.x, .02f, size.y), mat, false);
            Box("Floor", go.transform, Vector3.up * .03f, new Vector3(size.x - .4f, .02f, size.y - .4f), asphalt, false);
            return bay;
        }
        static void ParkedCar(Vector3 p, float yaw)
        {
            Box("Parked car", blocksT, p + Vector3.up * .7f, new Vector3(1.8f, 1.4f, 4.2f), facades[UnityEngine.Random.Range(0, facades.Length)], true, Quaternion.Euler(0, yaw, 0));
        }
        static Transform Goal(string name, Vector3 p) { var go = new GameObject(name); go.transform.SetParent(goalsT, false); go.transform.position = p; return go.transform; }
        static void BuildBlocks()
        {
            var rnd = new System.Random(7);
            for (int ix = 0; ix < 4; ix++) for (int iz = 0; iz < 4; iz++)
            {
                float x0 = Grid[ix] + (ix == 2 ? 8 : 4) + 9, x1 = Grid[ix + 1] - (ix + 1 == 2 ? 8 : 4) - 9;
                float z0 = Grid[iz] + (iz == 2 ? 8 : 4) + 9, z1 = Grid[iz + 1] - (iz + 1 == 2 ? 8 : 4) - 9;
                for (int px = 0; px < 2; px++) for (int pz = 0; pz < 2; pz++)
                {
                    float cx = Mathf.Lerp(x0, x1, (px + .5f) / 2f), cz = Mathf.Lerp(z0, z1, (pz + .5f) / 2f);
                    float w = rnd.Next(22, 48), d = rnd.Next(22, 48), h = rnd.Next(6, 36);
                    if (lot.Overlaps(new Rect(cx - w / 2 - 6, cz - d / 2 - 6, w + 12, d + 12))) continue;
                    Box("Building", blocksT, new Vector3(cx, h / 2, cz), new Vector3(w, h, d), facades[rnd.Next(facades.Length)], true);
                }
            }
        }

        // ------------------------------------------------------------------ vehicles
        static GameObject Vehicle(string name, Vector3 body, float r, float wx, float wz)
        {
            var go = new GameObject(name);
            go.AddComponent<Rigidbody>().isKinematic = true;
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, .35f + body.y * .5f, 0); col.size = body;
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = "Body"; Object.DestroyImmediate(b.GetComponent<Collider>());
            b.transform.SetParent(go.transform, false); b.transform.localPosition = col.center; b.transform.localScale = body; b.GetComponent<Renderer>().sharedMaterial = paint;
            foreach (float x in wx == 0f ? new[] { 0f } : new[] { -wx, wx }) foreach (float z in new[] { -wz, wz })
            {
                var w = GameObject.CreatePrimitive(PrimitiveType.Cylinder); w.name = "Wheel"; Object.DestroyImmediate(w.GetComponent<Collider>());
                w.transform.SetParent(go.transform, false); w.transform.localPosition = new Vector3(x, r, z);
                w.transform.localRotation = Quaternion.Euler(0, 0, 90); w.transform.localScale = new Vector3(r * 2, wx == 0f ? .08f : .12f, r * 2);
                w.GetComponent<Renderer>().sharedMaterial = metal;
            }
            go.AddComponent<TrafficVehicle>().length = body.z;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Out + "/Prefabs/" + name + ".prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }
        static PlayerCar BuildPlayer()
        {
            var car = new GameObject("PlayerCar"); car.transform.SetParent(root, false);
            car.transform.position = new Vector3(148f, .4f, -225f);
            var rb = car.AddComponent<Rigidbody>(); rb.mass = 1350f; rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            var col = car.AddComponent<BoxCollider>(); col.center = new Vector3(0, .75f, 0); col.size = new Vector3(1.8f, 1.1f, 4.3f);
            Visual(car.transform, "Body", PrimitiveType.Cube, new Vector3(0, .6f, 0), new Vector3(1.8f, .6f, 4.3f), paint);
            Visual(car.transform, "Cabin", PrimitiveType.Cube, new Vector3(0, 1.15f, -.2f), new Vector3(1.6f, .55f, 2.2f), glass);
            var pc = car.AddComponent<PlayerCar>();
            Vector3[] wp = { new Vector3(-.8f, .35f, 1.35f), new Vector3(.8f, .35f, 1.35f), new Vector3(-.8f, .35f, -1.35f), new Vector3(.8f, .35f, -1.35f) };
            for (int i = 0; i < 4; i++)
            {
                var wgo = new GameObject("WheelCollider " + i); wgo.transform.SetParent(car.transform, false); wgo.transform.localPosition = wp[i];
                var w = wgo.AddComponent<WheelCollider>(); w.radius = .33f; w.suspensionDistance = .2f; w.mass = 20f;
                JointSpring sp = w.suspensionSpring; sp.spring = 35000f; sp.damper = 4500f; sp.targetPosition = .5f; w.suspensionSpring = sp;
                var vis = new GameObject("Wheel " + i); vis.transform.SetParent(car.transform, false); vis.transform.localPosition = wp[i];
                Visual(vis.transform, "Tyre", PrimitiveType.Cylinder, Vector3.zero, new Vector3(.66f, .12f, .66f), metal).transform.localRotation = Quaternion.Euler(0, 0, 90);
                pc.wheels[i] = w; pc.wheelVisuals[i] = vis.transform;
            }
            Color amber = new Color(1f, .6f, .1f);
            Light Lamp(string n, Vector3 p, Color c, LightType t, float range)
            {
                var g = new GameObject(n); g.transform.SetParent(car.transform, false); g.transform.localPosition = p;
                g.transform.localRotation = Quaternion.Euler(t == LightType.Spot ? 8f : 0f, 0f, 0f);
                var l = g.AddComponent<Light>(); l.type = t; l.color = c; l.range = range; l.intensity = t == LightType.Spot ? 4f : 2f; l.spotAngle = 65f; l.enabled = t == LightType.Spot;
                return l;
            }
            Lamp("HeadL", new Vector3(-.6f, .7f, 2.15f), new Color(1f, .97f, .9f), LightType.Spot, 45f);
            Lamp("HeadR", new Vector3(.6f, .7f, 2.15f), new Color(1f, .97f, .9f), LightType.Spot, 45f);
            pc.leftIndicators = new[] { Lamp("IndLF", new Vector3(-.9f, .7f, 2.1f), amber, LightType.Point, 2.5f), Lamp("IndLR", new Vector3(-.9f, .7f, -2.1f), amber, LightType.Point, 2.5f) };
            pc.rightIndicators = new[] { Lamp("IndRF", new Vector3(.9f, .7f, 2.1f), amber, LightType.Point, 2.5f), Lamp("IndRR", new Vector3(.9f, .7f, -2.1f), amber, LightType.Point, 2.5f) };
            pc.brakeLights = new[] { Lamp("BrakeL", new Vector3(-.6f, .7f, -2.15f), Color.red, LightType.Point, 3f), Lamp("BrakeR", new Vector3(.6f, .7f, -2.15f), Color.red, LightType.Point, 3f) };
            pc.reverseLights = new[] { Lamp("Reverse", new Vector3(0f, .6f, -2.2f), Color.white, LightType.Point, 3f) };
            var horn = car.AddComponent<AudioSource>(); horn.playOnAwake = false; horn.spatialBlend = 0f; pc.horn = horn;
            return pc;
        }
        static GameObject Visual(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name; Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m; return go;
        }
        static RenderTexture RT(string name, int w, int h)
        {
            string path = Out + "/" + name + ".renderTexture";
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
            if (rt == null) { rt = new RenderTexture(w, h, 16) { name = name }; AssetDatabase.CreateAsset(rt, path); }
            return rt;
        }
        static void BuildCameras(PlayerCar pc)
        {
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }; cam.transform.SetParent(root, false);
            cam.transform.position = pc.transform.position + new Vector3(0, 2.4f, -6.5f);
            cam.AddComponent<Camera>(); cam.AddComponent<AudioListener>(); cam.AddComponent<LearnerCamera>().target = pc;
            mirrorRt = RT("MirrorRT", 512, 192);
            var mir = new GameObject("Mirror Camera"); mir.transform.SetParent(root, false);
            var mc = mir.AddComponent<Camera>(); mc.targetTexture = mirrorRt; mc.fieldOfView = 70f; mc.nearClipPlane = .3f; mc.farClipPlane = 300f;
            mir.AddComponent<MirrorCamera>().target = pc;
            minimapRt = RT("MinimapRT", 256, 256);
            var mini = new GameObject("Minimap Camera"); mini.transform.SetParent(root, false);
            var mmc = mini.AddComponent<Camera>(); mmc.targetTexture = minimapRt; mmc.clearFlags = CameraClearFlags.SolidColor; mmc.backgroundColor = new Color(.1f, .12f, .1f); mmc.farClipPlane = 300f;
            mini.AddComponent<MinimapCamera>().target = pc;
        }

        // ------------------------------------------------------------------ managers
        static WorldSettings BuildSim(PlayerCar pc, GameObject carPrefab, GameObject busPrefab, GameObject motoPrefab)
        {
            var sg = new GameObject("Sun"); sg.transform.SetParent(root, false); sg.transform.rotation = Quaternion.Euler(50, -30, 0);
            sun = sg.AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.intensity = 1.4f;
            RenderSettings.sun = sun;

            var sim = new GameObject("Sim"); sim.transform.SetParent(root, false);
            var lg = sim.AddComponent<LaneGraph>();
            for (int i = 0; i < nodes.Count; i++) nodes[i].next = links[i].ToArray();
            lg.nodes = nodes.ToArray(); lg.signals = signals.ToArray();
            sim.AddComponent<DrivingScore>();
            var ins = sim.AddComponent<Instructor>(); ins.voice = sim.AddComponent<AudioSource>(); ins.voice.playOnAwake = false;
            sim.AddComponent<RuleMonitor>().car = pc;
            sim.AddComponent<RoadSense.Sim.Navigation>().car = pc;
            var lm = sim.AddComponent<LessonManager>(); lm.car = pc; lm.lights = signals.ToArray();
            lm.laneRoadGoal = Goal("laneRoadGoal", new Vector3(-3.6f, 0, -75));
            lm.tJunctionGoal = Goal("tJunctionGoal", new Vector3(148, 0, 290));
            lm.stopJunctionGoal = Goal("stopJunctionGoal", new Vector3(150, 0, 150));
            lm.parkingBayGoal = goalsT.Find("parkingBayGoal");
            lm.cityTestGoal = Goal("cityTestGoal", new Vector3(-300, 0, 200));
            lm.forwardBay = forwardBay; lm.reverseBay = reverseBay; lm.parallelBay = parallelBay;
            var ws = sim.AddComponent<WorldSettings>(); ws.sun = sun; ws.streetLights = lamps.ToArray(); ws.car = pc;
            var sp = sim.AddComponent<TrafficSpawner>(); sp.carPrefab = carPrefab; sp.busPrefab = busPrefab; sp.motorcyclePrefab = motoPrefab; sp.player = pc.transform;
            return ws;
        }

        // ------------------------------------------------------------------ HUD
        static RectTransform Rect(GameObject go, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
        }
        static Text T(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fs, TextAnchor align, Color c, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name); var t = go.AddComponent<Text>(); Rect(go, parent, anchor, pos, size);
            t.font = font; t.fontSize = fs; t.alignment = align; t.color = c; t.fontStyle = style; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.text = "";
            return t;
        }
        static Image I(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color c, Sprite s = null)
        {
            var go = new GameObject(name); var i = go.AddComponent<Image>(); Rect(go, parent, anchor, pos, size);
            i.color = c; i.sprite = s; i.raycastTarget = false; return i;
        }
        static RawImage RawImg(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Texture tex)
        {
            var go = new GameObject(name); var r = go.AddComponent<RawImage>(); Rect(go, parent, anchor, pos, size); r.texture = tex; r.raycastTarget = false; return r;
        }
        static void BuildHud(PlayerCar pc, WorldSettings ws)
        {
            Sprite rect = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"), knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var cgo = new GameObject("HUD"); cgo.transform.SetParent(root, false);
            var canvas = cgo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = cgo.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            Transform c = cgo.transform;
            var hud = cgo.AddComponent<HudUI>(); hud.car = pc; hud.world = ws;
            Vector2 bl = new Vector2(0, 0), tl = new Vector2(0, 1), tr = new Vector2(1, 1), br = new Vector2(1, 0), tc = new Vector2(.5f, 1), bc = new Vector2(.5f, 0), mid = new Vector2(.5f, .5f);
            Color dim = new Color(1, 1, 1, .7f);

            hud.speed = T("Speed", c, bl, new Vector2(40, 60), new Vector2(240, 110), 96, TextAnchor.LowerLeft, Color.white, FontStyle.Bold);
            hud.speedUnit = T("Unit", c, bl, new Vector2(44, 30), new Vector2(200, 30), 24, TextAnchor.LowerLeft, dim); hud.speedUnit.text = "km/h";
            hud.gear = T("Gear", c, bl, new Vector2(300, 60), new Vector2(160, 50), 36, TextAnchor.LowerLeft, Color.white, FontStyle.Bold);
            hud.rpm = T("Rpm", c, bl, new Vector2(300, 118), new Vector2(240, 26), 18, TextAnchor.LowerLeft, dim);
            I("RpmBack", c, bl, new Vector2(300, 150), new Vector2(240, 10), new Color(1, 1, 1, .2f), rect);
            hud.rpmBar = I("RpmFill", c, bl, new Vector2(300, 150), new Vector2(240, 10), new Color(.95f, .55f, .2f), rect);
            hud.fuel = T("Fuel", c, bl, new Vector2(300, 166), new Vector2(240, 26), 18, TextAnchor.LowerLeft, dim);
            I("FuelBack", c, bl, new Vector2(300, 198), new Vector2(240, 10), new Color(1, 1, 1, .2f), rect);
            hud.fuelBar = I("FuelFill", c, bl, new Vector2(300, 198), new Vector2(240, 10), Color.green, rect);
            foreach (Image bar in new[] { hud.rpmBar, hud.fuelBar }) { bar.type = Image.Type.Filled; bar.fillMethod = Image.FillMethod.Horizontal; bar.fillAmount = 1f; }

            hud.leftArrow = I("LeftArrow", c, bc, new Vector2(-70, 440), new Vector2(60, 40), dim, rect);
            hud.rightArrow = I("RightArrow", c, bc, new Vector2(70, 440), new Vector2(60, 40), dim, rect);
            T("L", hud.leftArrow.transform, mid, Vector2.zero, new Vector2(60, 40), 26, TextAnchor.MiddleCenter, Color.black, FontStyle.Bold).text = "<";
            T("R", hud.rightArrow.transform, mid, Vector2.zero, new Vector2(60, 40), 26, TextAnchor.MiddleCenter, Color.black, FontStyle.Bold).text = ">";

            hud.instructorBg = I("InstructorBg", c, bc, new Vector2(0, 340), new Vector2(960, 76), Color.clear, rect);
            hud.instructor = T("Instructor", hud.instructorBg.transform, mid, Vector2.zero, new Vector2(930, 70), 26, TextAnchor.MiddleCenter, Color.white);
            hud.collisionWarn = I("CollisionWarn", c, mid, new Vector2(0, -140), new Vector2(420, 54), new Color(1, .15f, .1f, .85f), rect);
            T("BrakeText", hud.collisionWarn.transform, mid, Vector2.zero, new Vector2(420, 54), 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold).text = "BRAKE";
            hud.collisionWarn.enabled = false;

            hud.objective = T("Objective", c, tc, new Vector2(0, -30), new Vector2(800, 80), 24, TextAnchor.UpperCenter, Color.white, FontStyle.Bold);
            hud.detail = T("Detail", c, tc, new Vector2(0, -110), new Vector2(800, 30), 20, TextAnchor.UpperCenter, new Color(.9f, .9f, .6f));
            hud.banner = T("Banner", c, tc, new Vector2(0, -170), new Vector2(1300, 60), 34, TextAnchor.MiddleCenter, new Color(1, .9f, .3f), FontStyle.Bold);

            hud.score = T("Score", c, tl, new Vector2(30, -25), new Vector2(360, 44), 30, TextAnchor.UpperLeft, Color.white, FontStyle.Bold);
            hud.clock = T("Clock", c, tl, new Vector2(30, -72), new Vector2(500, 30), 20, TextAnchor.UpperLeft, dim);
            hud.gps = T("Gps", c, tl, new Vector2(30, -112), new Vector2(560, 40), 26, TextAnchor.UpperLeft, new Color(.5f, .85f, 1f), FontStyle.Bold);
            hud.gpsDist = T("GpsDist", c, tl, new Vector2(30, -150), new Vector2(560, 30), 18, TextAnchor.UpperLeft, dim);

            hud.limitRing = I("SpeedLimit", c, tr, new Vector2(-40, -40), new Vector2(110, 110), new Color(.9f, .1f, .1f), knob);
            I("LimitInner", hud.limitRing.transform, mid, Vector2.zero, new Vector2(82, 82), Color.white, knob);
            hud.limit = T("Limit", hud.limitRing.transform, mid, Vector2.zero, new Vector2(82, 82), 38, TextAnchor.MiddleCenter, Color.black, FontStyle.Bold);

            hud.mirror = RawImg("Mirror", c, tr, new Vector2(-170, -30), new Vector2(400, 150), mirrorRt);
            hud.minimap = RawImg("Minimap", c, br, new Vector2(-30, 30), new Vector2(260, 260), minimapRt);
            hud.hint = T("Hint", c, bc, new Vector2(0, 6), new Vector2(1800, 24), 15, TextAnchor.LowerCenter, new Color(1, 1, 1, .5f));

            var pause = new GameObject("PausePanel"); var pimg = pause.AddComponent<Image>(); pimg.color = new Color(0, 0, 0, .78f); pimg.raycastTarget = false;
            var prt = Rect(pause, c, mid, Vector2.zero, Vector2.zero); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
            T("Title", pause.transform, tc, new Vector2(0, -220), new Vector2(1200, 60), 44, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold).text = "RoadSense Learner Driving";
            T("Sub", pause.transform, tc, new Vector2(0, -290), new Vector2(1200, 40), 24, TextAnchor.MiddleCenter, dim).text = "Enter: start next lesson    1-8: choose lesson    F: free drive    Esc: pause";
            hud.lessonList = T("LessonList", pause.transform, mid, new Vector2(0, -60), new Vector2(700, 420), 26, TextAnchor.UpperLeft, Color.white);
            hud.pausePanel = pause;
        }

        // ------------------------------------------------------------------ self-check
        static void Verify()
        {
            var seen = new HashSet<int> { 0 }; var q = new Queue<int>(); q.Enqueue(0);
            while (q.Count > 0) foreach (int n in nodes[q.Dequeue()].next) if (seen.Add(n)) q.Enqueue(n);
            int dead = nodes.Count(n => n.next.Length == 0);
            if (seen.Count != nodes.Count || dead > 0) Debug.LogWarning($"[SimSceneBuilder] Lane graph: {seen.Count}/{nodes.Count} reachable, {dead} dead ends.");
            foreach (TrafficLight tl in signals) if (tl.red0.Length == 0 || tl.red1.Length == 0) Debug.LogWarning("[SimSceneBuilder] Signal without lamps on both axes: " + tl.name);
        }
    }
}
