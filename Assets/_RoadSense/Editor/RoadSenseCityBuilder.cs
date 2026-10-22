using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RoadSense.CityDesign.Editor
{
    /// <summary>Deterministic, editor-only authoring. Never runs in a player.</summary>
    public static class RoadSenseCityBuilder
    {
        public const string ScenePath = "Assets/_RoadSense/Scenes/RoadSenseCityRedesign.unity";
        const string SourceScene = "Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity";
        const string Output = "Assets/_RoadSense/CityRedesignV2";
        const string Foundation = "Assets/_RoadSense/CityFoundation/Prefabs/";
        const string Optimized = "Assets/_RoadSense/CityUpgrade/Optimized/";
        const string Streetscape = "Assets/_RoadSense/CityUpgrade/Streetscape/";
        const string RootName = "RoadSense_City_Redesign";
        static Transform root, roads, districts, landscape, details;
        static Material asphalt, concrete, grass, white, yellow, teal, dark, stone, water;
        static readonly List<Road> network = new List<Road>();
        static readonly Dictionary<string, MeshBatch> batches = new Dictionary<string, MeshBatch>();
        static readonly List<Bounds> buildings = new List<Bounds>();
        static System.Random random;
        static int meshIndex;

        class Road
        {
            public string name;
            public Vector3 a, b;
            public float width;
            public Road(string n, float ax, float az, float bx, float bz, float w)
            { name = n; a = new Vector3(ax, 0, az); b = new Vector3(bx, 0, bz); width = w; }
        }
        class MeshBatch
        {
            public Transform parent;
            public Material material;
            public readonly List<CombineInstance> pieces = new List<CombineInstance>();
        }

        [MenuItem("Tools/RoadSense/City Redesign/Build redesigned city")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode before building.");
            Directory.CreateDirectory(Output + "/Meshes");
            Directory.CreateDirectory(Output + "/Materials");
            Directory.CreateDirectory("Logs/CityRedesign");
            AssetDatabase.Refresh();
            Scene active = SceneManager.GetActiveScene();
            // Save a COPY of the user's live scene, including unsaved edits. Never save over the source.
            if (SceneManager.sceneCount != 1) throw new InvalidOperationException("Close additional scenes first; no open scene will be discarded.");
            if (active.path != ScenePath)
            {
                if (active.path != SourceScene)
                    throw new InvalidOperationException("Open RoadSenseTrainingScene or RoadSenseCityRedesign first. No scenes were changed.");
                if (File.Exists(ScenePath))
                    throw new InvalidOperationException("Redesign already exists. Open it to rebuild; existing work will not be overwritten automatically.");
                if (active.isDirty)
                {
                    string snapshot = AssetDatabase.GenerateUniqueAssetPath("Assets/_RoadSense/Scenes/BeforeRedesign_WorkingCopy.unity");
                    if (!EditorSceneManager.SaveScene(active, snapshot, true)) throw new IOException("Could not preserve unsaved work.");
                    Debug.Log("[CityRedesign] Preserved unsaved source scene in " + snapshot);
                }
                if (!EditorSceneManager.SaveScene(active, ScenePath, true)) throw new IOException("Could not save separate city scene.");
                active = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            else
            {
                // A rebuild has a disk snapshot, including any manually authored changes.
                string backup = AssetDatabase.GenerateUniqueAssetPath(Output + "/BeforeRebuild.unity");
                if (!EditorSceneManager.SaveScene(active, backup, true)) throw new IOException("Could not snapshot before rebuild.");
            }
            try
            {
                EditorUtility.DisplayProgressBar("RoadSense city", "Preparing a separate environment", .05f);
                string[] owned = { RootName, "RoadSense_Planned_City_1km", "Previous_City_Layout_Backup", "Old_Environment_Backup", "RoadSense Training Facility" };
                foreach (GameObject go in active.GetRootGameObjects())
                    if (owned.Contains(go.name)) Object.DestroyImmediate(go);
                // Only the copied scene is modified. The original environment assets are untouched.
                network.Clear(); batches.Clear(); buildings.Clear(); random = new System.Random(42026); meshIndex = 0;
                root = Group(RootName, null);
                Transform ground = Group("01 Ground", root);
                roads = Group("02 Roads", root);
                districts = Group("03 Districts", root);
                landscape = Group("04 Landscape", root);
                details = Group("05 Streetscape", root);
                Materials();
                Box("Ground", ground, new Vector3(0,-.5f,0), new Vector3(1120,1,1120), grass, true);
                CreateNetwork();
                EditorUtility.DisplayProgressBar("RoadSense city", "Building streets and junctions", .20f);
                foreach (Road r in network) BuildRoad(r);
                Perimeter();
                Roundabout();
                EditorUtility.DisplayProgressBar("RoadSense city", "Composing distinct districts", .45f);
                Downtown(); Commercial(); Residential(); Civic(); Park(); Industry();
                EditorUtility.DisplayProgressBar("RoadSense city", "Landscape and roadside details", .70f);
                StreetTreesAndLamps(); EdgeLandscape(); Wayfinding(); Lighting();
                SetPlayerStart(active);
                FlushBatches();
                EditorSceneManager.MarkSceneDirty(active);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(active)) throw new IOException("Unable to save redesigned scene.");
                SceneView view = SceneView.lastActiveSceneView;
                if (view != null) view.LookAt(new Vector3(0,0,0), Quaternion.Euler(48,-35,0), 630, false, true);
                File.WriteAllText("Logs/CityRedesign/build.txt", "Built " + DateTime.Now.ToString("s") + "\nScene: " + ScenePath + "\nRoad segments: " + network.Count + "\nBuilding plots: " + buildings.Count + "\nOriginal scene unchanged.\n");
                Debug.Log("[CityRedesign] Saved " + ScenePath);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static Transform Group(string name, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); return go.transform;
        }
        static Material Mat(string name, Color color, float smooth = .15f, string source = null)
        {
            string path = Output + "/Materials/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Material original = source == null ? null : AssetDatabase.LoadAssetAtPath<Material>(source);
                m = original != null ? new Material(original) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = name; AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.enableInstancing = true;
            EditorUtility.SetDirty(m); return m;
        }
        static void Materials()
        {
            asphalt = Mat("Graphite aggregate", new Color(.25f,.27f,.28f), .10f, "Assets/_RoadSense/CityFoundation/Materials/Urban Asphalt.mat");
            concrete = Mat("Warm limestone pavement", new Color(.64f,.62f,.55f));
            grass = Mat("Tropical lawn", new Color(.28f,.39f,.20f), .05f, "Assets/_RoadSense/CityFoundation/Materials/Tropical Grass.mat");
            white = Mat("Ivory traffic paint", new Color(.90f,.89f,.79f));
            yellow = Mat("Amber traffic paint", new Color(.96f,.67f,.10f));
            teal = Mat("District petrol teal", new Color(.055f,.27f,.29f), .3f);
            dark = Mat("Street iron", new Color(.08f,.10f,.11f), .3f);
            stone = Mat("Sandstone landmark", new Color(.77f,.66f,.47f));
            water = Mat("Reflecting pool", new Color(.10f,.38f,.42f), .90f);
        }
        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat; go.isStatic = true;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }
        static void Piece(string key, Transform parent, Material mat, Vector3 pos, Vector3 size, Quaternion rotation)
        {
            // Combine small repeated markings into spatial cells, retaining useful culling.
            string cell = key + "_" + Mathf.FloorToInt(pos.x / 100) + "_" + Mathf.FloorToInt(pos.z / 100);
            if (!batches.TryGetValue(cell, out MeshBatch b))
            { b = new MeshBatch { parent = parent, material = mat }; batches.Add(cell,b); }
            b.pieces.Add(new CombineInstance { mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx"), transform = Matrix4x4.TRS(pos,rotation,size) });
        }
        static void FlushBatches()
        {
            foreach (var pair in batches)
            {
                var mesh = new Mesh { name = pair.Key, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.pieces.ToArray(), true, true); SaveMesh(mesh);
                MeshObject(pair.Key, pair.Value.parent, mesh, pair.Value.material, false);
            }
            batches.Clear();
        }
        static void SaveMesh(Mesh mesh)
        {
            // Unique per build so previous scene snapshots retain their geometry.
            string path = AssetDatabase.GenerateUniqueAssetPath(Output + "/Meshes/" + mesh.name.Replace('/', '_') + "_" + meshIndex++ + ".asset");
            AssetDatabase.CreateAsset(mesh,path);
        }
        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat, bool collision)
        {
            var go = new GameObject(name); go.transform.SetParent(parent,false); go.isStatic=true;
            go.AddComponent<MeshFilter>().sharedMesh=mesh; go.AddComponent<MeshRenderer>().sharedMaterial=mat;
            if(collision) go.AddComponent<MeshCollider>().sharedMesh=mesh;
            return go;
        }
        static void Add(string name, float ax,float az,float bx,float bz,float width)
        { network.Add(new Road(name,ax,az,bx,bz,width)); }
        static void CreateNetwork()
        {
            Add("Persiaran Merdeka South",0,-390,0,-29,16);
            Add("Persiaran Merdeka North",0,29,0,390,16);
            Add("Jalan Bandar West",-390,0,-29,0,16);
            Add("Jalan Bandar East",29,0,390,0,16);
            Add("Jalan Pasar",-390,-175,390,-175,10);
            // Civic collector ends before park: no unnecessary road through the green landmark.
            Add("Jalan Ilmu",-390,175,0,175,10);
            Add("Jalan Permai",-195,-390,-195,390,10);
            Add("Jalan Timur",195,-390,195,0,10);
            Add("Jalan Industri",195,0,195,390,10);
            Add("Jalan Bengkel",195,240,390,240,9);
            // Residential local street connects to collectors, with smaller blocks.
            Add("Lorong Permai 1",-305,-390,-305,-175,8);
            Add("Lorong Permai 2",-390,-285,-195,-285,8);
            // Access lanes link parking forecourts without driving across lawns.
            Add("Pasar parking access",195,-270,156,-270,7);
            Add("East parking access",390,-266,356,-266,7);
            Add("Hospital arrival",-100,175,-100,207,7);
            Add("Service parking access",390,302,354,302,7);
            // Perimeter straight sections join quarter-circle corners tangentially.
            Add("Lingkaran Selatan",-325,-390,325,-390,16);
            Add("Lingkaran Utara",-325,390,325,390,16);
            Add("Lingkaran Barat",-390,-325,-390,325,16);
            Add("Lingkaran Timur",390,-325,390,325,16);
        }
        static float Distance(Vector3 p, Road r)
        {
            Vector3 ab=r.b-r.a; float t=Mathf.Clamp01(Vector3.Dot(p-r.a,ab)/ab.sqrMagnitude);
            return Vector3.Distance(p,r.a+ab*t);
        }
        static bool NearOther(Vector3 p,Road own,float extra)
        {
            return network.Any(r=>r!=own && Distance(p,r)<r.width*.5f+extra) || p.magnitude < 43;
        }
        static void BuildRoad(Road r)
        {
            Transform t=Group(r.name,roads); Vector3 d=(r.b-r.a).normalized;
            float length=Vector3.Distance(r.a,r.b); Vector3 right=new Vector3(d.z,0,-d.x);
            Quaternion rotation=Quaternion.LookRotation(d);
            Vector3[] corners = { r.a-right*r.width*.5f, r.a+right*r.width*.5f, r.b-right*r.width*.5f, r.b+right*r.width*.5f };
            for(int i=0;i<corners.Length;i++)corners[i].y=.12f;
            var surface=new Mesh{name=r.name+" surface"};surface.vertices=corners;
            surface.uv=corners.Select(p=>new Vector2(p.x*.20f,p.z*.20f)).ToArray();
            surface.triangles=new[]{0,2,1,1,2,3};surface.RecalculateNormals();surface.RecalculateBounds();SaveMesh(surface);
            MeshObject("Asphalt",t,surface,asphalt,true);
            for(float s=2;s<length-1;s+=4)
            {
                Vector3 p=r.a+d*s;
                if(!NearOther(p,r,12))
                {
                    Piece("Lane center",roads,white,p+Vector3.up*.132f,new Vector3(.14f,.014f,2.5f),rotation);
                    if(r.width>=16)
                    foreach(float lane in new[]{-3.7f,3.7f}) Piece("Lane divider",roads,white,p+right*lane+Vector3.up*.132f,new Vector3(.12f,.014f,2),rotation);
                }
                foreach(float side in new[]{-1f,1f})
                {
                    Vector3 curb=p+right*side*(r.width*.5f+.15f);
                    Vector3 pavement=p+right*side*(r.width*.5f+1.95f);
                    if(NearOther(pavement,r,2.5f)) continue;
                    Piece("Pavement",details,concrete,pavement+Vector3.up*.10f,new Vector3(3.5f,.20f,4),rotation);
                    // Kerbs are visual and low-profile; no camera-catching decorative colliders.
                    Piece("Kerb",details,stone,curb+Vector3.up*.12f,new Vector3(.3f,.24f,4),rotation);
                    Piece("Road edge",roads,white,p+right*side*(r.width*.5f-.28f)+Vector3.up*.132f,new Vector3(.12f,.014f,4),rotation);
                }
            }
            if (r.width >= 16)
            {
                for(float s=55;s<length-25;s+=90)
                {
                    Vector3 p=r.a+d*s;
                    if(NearOther(p,r,22))continue;
                    Arrow(p-right*5.6f+Vector3.up*.151f,rotation,roads);
                    Arrow(p+right*5.6f+Vector3.up*.151f,rotation*Quaternion.Euler(0,180,0),roads);
                }
            }
            // Stop lines on smaller approaches only, stopping markings before crossing roads.
            if(r.width<16)
            foreach(Road major in network.Where(x=>x.width>=16))
            {
                Vector3 cross;
                if(!Intersection(r,major,out cross)) continue;
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 approach=cross+d*side*(major.width*.5f+3.5f);
                    if(Vector3.Dot(approach-r.a,d)<7 || Vector3.Dot(r.b-approach,d)<7)continue;
                    // Arrivals travelling +d occupy the left half; -d arrivals occupy the right.
                    Vector3 center=approach+right*side*r.width*.25f;
                    Piece("Give way line",roads,white,center+Vector3.up*.145f,new Vector3(r.width*.5f-.4f,.014f,.35f),rotation);
                }
            }
        }
        static bool Intersection(Road a,Road b,out Vector3 p)
        {
            p=Vector3.zero; Vector3 u=a.b-a.a,v=b.b-b.a;
            float det=u.x*v.z-u.z*v.x; if(Mathf.Abs(det)<.001f)return false;
            Vector3 q=b.a-a.a; float t=(q.x*v.z-q.z*v.x)/det,s=(q.x*u.z-q.z*u.x)/det;
            if(t<0||t>1||s<0||s>1)return false;p=a.a+t*u;return true;
        }
        static void Ribbon(string name,Transform parent,Vector3 center,float inner,float outer,float start,float end,float height,Material mat,bool collision)
        {
            int count=Mathf.CeilToInt((end-start)/2); var vertices=new List<Vector3>();var uv=new List<Vector2>();var tris=new List<int>();
            for(int i=0;i<=count;i++)
            {
                float angle=Mathf.Lerp(start,end,i/(float)count)*Mathf.Deg2Rad; Vector3 dir=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                vertices.Add(center+dir*inner+Vector3.up*height); vertices.Add(center+dir*outer+Vector3.up*height);
                uv.Add(new Vector2(i,0));uv.Add(new Vector2(i,(outer-inner)*.2f));
                if(i<count){int j=i*2;tris.AddRange(new[]{j,j+1,j+2,j+1,j+3,j+2});}
            }
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();SaveMesh(mesh);
            MeshObject(name,parent,mesh,mat,collision);
        }
        static void Perimeter()
        {
            var t=Group("Rounded perimeter corners",roads);
            var centers=new[]{new Vector3(325,0,325),new Vector3(325,0,-325),new Vector3(-325,0,-325),new Vector3(-325,0,325)};
            for(int i=0;i<4;i++)
            {
                Ribbon("Corner asphalt "+i,t,centers[i],57,73,i*90,(i+1)*90,.12f,asphalt,true);
                Ribbon("Corner edge outer "+i,t,centers[i],72.5f,72.65f,i*90,(i+1)*90,.14f,white,false);
                Ribbon("Corner edge inner "+i,t,centers[i],57.35f,57.5f,i*90,(i+1)*90,.14f,white,false);
                Ribbon("Corner center "+i,t,centers[i],64.9f,65.1f,i*90,(i+1)*90,.14f,white,false);
                Ribbon("Corner pavement "+i,details,centers[i],73.2f,76.5f,i*90,(i+1)*90,.20f,concrete,false);
            }
        }
        static void Roundabout()
        {
            Transform t=Group("Dataran Merdeka clockwise roundabout",roads);
            Ribbon("Roundabout asphalt",t,Vector3.zero,24,37,0,360,.12f,asphalt,true);
            Ribbon("Inner white line",t,Vector3.zero,25.1f,25.25f,0,360,.14f,white,false);
            Ribbon("Mountable stone apron",t,Vector3.zero,23.4f,25,0,360,.16f,stone,true);
            var island=GameObject.CreatePrimitive(PrimitiveType.Cylinder);island.name="Landscaped central island";island.transform.SetParent(landscape,false);
            island.transform.localScale=new Vector3(46,.22f,46);island.transform.localPosition=new Vector3(0,.22f,0);island.GetComponent<Renderer>().sharedMaterial=grass;island.isStatic=true;
            Box("Landmark plinth",landscape,new Vector3(0,.5f,0),new Vector3(9,1,9),stone,true);
            for(int i=0;i<3;i++)
            {
                var fin=Box("Merdeka sculptural sail",landscape,new Vector3((i-1)*2.5f,8-i*1.5f,0),new Vector3(1.25f,15-i*3,3.2f),i==1?teal:stone,true);
                fin.transform.rotation=Quaternion.Euler(0,-25+i*25,8);
            }
            for(int i=0;i<8;i++)
            {
                float a=i*45*Mathf.Deg2Rad; Tree(new Vector3(Mathf.Sin(a)*17,0,Mathf.Cos(a)*17),.68f,landscape);
                // Clockwise lane arrows: tangent at angle a points toward increasing a.
                Vector3 p=new Vector3(Mathf.Sin(a)*31,.15f,Mathf.Cos(a)*31);
                Arrow(p,Quaternion.Euler(0,i*45+90,0),roads);
            }
        }
        static void Arrow(Vector3 p,Quaternion q,Transform parent)
        {
            Piece("Direction arrows",parent,white,p,new Vector3(.24f,.016f,2.8f),q);
            Piece("Direction arrows",parent,white,p+q*new Vector3(-.45f,0,.85f),new Vector3(.20f,.016f,1.35f),q*Quaternion.Euler(0,45,0));
            Piece("Direction arrows",parent,white,p+q*new Vector3(.45f,0,.85f),new Vector3(.20f,.016f,1.35f),q*Quaternion.Euler(0,-45,0));
        }
        static GameObject Prefab(string path,Transform parent,Vector3 p,float yaw=0,Vector3? scale=null)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(prefab==null)throw new FileNotFoundException("Missing reusable asset",path);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);go.transform.localPosition=p;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            if(scale.HasValue)go.transform.localScale=scale.Value;
            foreach(Transform t in go.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=true;
            return go;
        }
        static GameObject Building(string file,Transform district,float x,float z,float yaw=0,float height=1,bool optimized=false)
        {
            var go=Prefab((optimized?Optimized:Foundation)+file+".prefab",district,new Vector3(x,.20f,z),yaw,new Vector3(1,height,1));
            var rs=go.GetComponentsInChildren<Renderer>();Bounds b=rs.Length>0?rs[0].bounds:new Bounds(go.transform.position,Vector3.one);
            foreach(var r in rs)b.Encapsulate(r.bounds);
            // Reject intersecting plots rather than leaving overlapped buildings or blocked roads.
            bool overlap = buildings.Any(other => b.min.x < other.max.x + 1 && b.max.x > other.min.x - 1 && b.min.z < other.max.z + 1 && b.max.z > other.min.z - 1);
            bool blocksRoad = network.Any(r => RoadOverlapsBounds(r, b, 2));
            if (overlap || blocksRoad)
            {
                Object.DestroyImmediate(go);
                return null;
            }
            buildings.Add(b);
            if(go.GetComponentsInChildren<Collider>().Length==0)
            {
                // Optimized imported assets have no collision. Use one local footprint box.
                Quaternion old=go.transform.rotation;go.transform.rotation=Quaternion.identity;
                Bounds local=rs[0].bounds;foreach(var r in rs)local.Encapsulate(r.bounds);
                var col=go.AddComponent<BoxCollider>();col.center=go.transform.InverseTransformPoint(local.center);
                col.size=new Vector3(local.size.x/go.transform.lossyScale.x,local.size.y/go.transform.lossyScale.y,local.size.z/go.transform.lossyScale.z);
                go.transform.rotation=old;
            }
            return go;
        }
        static bool RoadOverlapsBounds(Road r, Bounds b, float margin)
        {
            float half = r.width * .5f + margin;
            float xmin = Mathf.Min(r.a.x,r.b.x) - (Mathf.Approximately(r.a.x,r.b.x) ? half : 0);
            float xmax = Mathf.Max(r.a.x,r.b.x) + (Mathf.Approximately(r.a.x,r.b.x) ? half : 0);
            float zmin = Mathf.Min(r.a.z,r.b.z) - (Mathf.Approximately(r.a.z,r.b.z) ? half : 0);
            float zmax = Mathf.Max(r.a.z,r.b.z) + (Mathf.Approximately(r.a.z,r.b.z) ? half : 0);
            return b.min.x < xmax && b.max.x > xmin && b.min.z < zmax && b.max.z > zmin;
        }
        static void Plaza(Transform parent,float x,float z,float w,float h)
        { Box("Public forecourt",parent,new Vector3(x,.025f,z),new Vector3(w,.05f,h),concrete,false); }
        static void Downtown()
        {
            Transform t=Group("01 Pusat Bandar - mixed skyline",districts);
            Plaza(t,-100,83,156,135);
            Building("Building_C",t,-72,82,20,1,true);Building("OfficeTower_26x26",t,-123,108,0,.85f);
            Building("Building_B",t,-145,52,90,1,true);Building("Apartment_26x22",t,-63,138,0,.8f);
            Building("Community_30x18",t,-120,140);
            // Smaller business frontages along the east-west boulevard.
            for(int i=0;i<12;i++) Building("ShopLot_8x22",t,-365+i*12,30,0,.85f+(i%3)*.08f);
            for(int i=0;i<8;i++) Building("ShopLot_8x22",t,-166+i*12,-30,180,.9f);
            for(int i=0;i<9;i++) Building("ShopLot_8x22",t,-30,-58-i*12,90,.8f+(i%3)*.1f);
            for(int i=0;i<5;i++) Tree(new Vector3(-165+i*25,0,20),.8f,t);
            Label("PUSAT BANDAR",new Vector3(-100,2.8f,16),0,t,1.6f);
        }
        static void Commercial()
        {
            Transform t=Group("02 Pasar Sentral - shop streets",districts);
            Plaza(t,105,-86,150,130);
            for(int row=0;row<2;row++)for(int i=0;i<11;i++)
            {
                float x=38+i*12;float z=row==0?-146:-204;float yaw=row==0?0:180;
                var go=Building("ShopLot_8x22",t,x,z,yaw,.88f+(i%4)*.05f);
                if(i%3==0)Label(new[]{"KEDAI KOPI","PASAR MINI","RESTORAN","FARMASI"}[(i/3)%4],new Vector3(x,3.7f,z+(row==0?-13.55f:13.55f)),yaw,t,.43f);
            }
            Building("ShoppingMall_96x70",t,99,-75);
            Parking(t,96,-270,126,76,0);
            Building("Building_A",t,45,-336,0,1,true);Building("Building_B",t,105,-341,90,.75f,true);
            Building("Community_30x18",t,152,-334);
            Plaza(t,285,-84,145,125);Building("ShoppingMall_96x70",t,287,-80);
            Parking(t,290,-266,142,114,0);
            Building("ShopLot_8x22",t,235,-146);Building("ShopLot_8x22",t,249,-146);Building("ShopLot_8x22",t,263,-146);
            Prefab(Streetscape+"Hentian bas shelter.prefab",t,new Vector3(95,.2f,-162),180);
            Label("PASAR SENTRAL",new Vector3(96,4,-122),0,t,1.0f);
            for(int i=0;i<7;i++)Tree(new Vector3(40+i*20,0,-245),.85f,t);
        }
        static void Residential()
        {
            Transform t=Group("03 Taman Permai - homes and gardens",districts);
            foreach(float street in new[]{-285f,-175f})
            foreach(float side in new[]{-1f,1f})
            for(int i=0;i<16;i++)
            {
                float x=-370+i*10; if(Mathf.Abs(x+305)<18)continue;
                float z=street+side*25;
                Building("TerraceHouse_6x18",t,x,z,side>0?0:180,.92f+(i%3)*.05f);
                if(i%3==0)Tree(new Vector3(x,0,z+side*16),.60f,t);
            }
            for(int i=0;i<10;i++)
            {
                float z=-220-i*14;
                Building("TerraceHouse_6x18",t,-220,z,270);Building("TerraceHouse_6x18",t,-165,z,90);
            }
            // Medium-density residences toward the city centre; setbacks leave generous gardens.
            Building("Apartment_26x22",t,-126,-235,0,.75f);Building("Apartment_26x22",t,-68,-235,0,.85f);
            Building("Apartment_26x22",t,-128,-320,0,.7f);Building("Community_30x18",t,-70,-326);
            Plaza(t,-100,-280,125,20);
            for(int i=0;i<6;i++)Tree(new Vector3(-150+i*20,0,-295),.9f,t);
            for(int i=0;i<5;i++)Building(i%2==0?"House_A":"House_B",t,-342+i*27,-76,0,1,true);
            Label("TAMAN PERMAI",new Vector3(-260,3,-157),180,t,.8f);
        }
        static void Civic()
        {
            Transform t=Group("04 Presint Ilmu - civic campus",districts);
            Plaza(t,-101,282,144,165);
            Building("HospitalWing_64x28",t,-99,265);Building("HospitalWing_64x28",t,-98,324,0,.85f);
            Parking(t,-100,215,126,30,0);
            Label("HOSPITAL MERDEKA",new Vector3(-99,5,250),0,t,.90f);
            Plaza(t,-292,285,155,157);
            Building("SchoolWing_54x14",t,-280,235);Building("SchoolWing_54x14",t,-340,284,90);
            Box("School sports court",t,new Vector3(-275,.16f,308),new Vector3(70,.02f,40),teal,false);
            for(int s=-1;s<=1;s+=2)
                Piece("Court border",t,white,new Vector3(-275+s*34,.18f,308),new Vector3(.15f,.01f,38),Quaternion.identity);
            Label("SEKOLAH KEBANGSAAN",new Vector3(-280,4,227),0,t,.65f);
            Building("Community_30x18",t,-297,118);
            for(int i=0;i<6;i++)Tree(new Vector3(-350+i*25,0,202),.9f,t);
            for(int i=0;i<6;i++)Tree(new Vector3(-163,0,224+i*26),.8f,t);
        }
        static void Park()
        {
            Transform t=Group("05 Taman Tasik - central green",districts);
            Box("Park promenade",t,new Vector3(94,.09f,105),new Vector3(142,.18f,7),concrete,false);
            Box("Park cross path",t,new Vector3(92,.09f,213),new Vector3(7,.18f,222),concrete,false);
            Box("Garden walk",t,new Vector3(111,.09f,320),new Vector3(132,.18f,7),concrete,false);
            // Shallow decorative pool, not a road hazard.
            Box("Pool stone rim",t,new Vector3(132,.10f,207),new Vector3(61,.20f,119),stone,true);
            Box("Reflecting water",t,new Vector3(132,.215f,207),new Vector3(57,.02f,115),water,false);
            Box("Pedestrian bridge",t,new Vector3(131,.32f,223),new Vector3(62,.25f,5),concrete,true);
            Building("Community_30x18",t,135,67,0,.9f);
            Label("TAMAN TASIK",new Vector3(110,3.0f,39),0,t,1.15f);
            for(int i=0;i<72;i++)
            {
                Vector3 p=new Vector3(24+(float)random.NextDouble()*151,0,125+(float)random.NextDouble()*240);
                if((p.x>94&&p.x<167&&p.z>140&&p.z<273)||Mathf.Abs(p.x-92)<9||Mathf.Abs(p.z-320)<9||Mathf.Abs(p.z-105)<9)continue;
                Tree(p,.75f+(float)random.NextDouble()*.35f,t);
            }
            for(int i=0;i<6;i++)
            {
                Prefab(Streetscape+"Slatted park bench.prefab",t,new Vector3(83,.2f,139+i*29),90);
                Prefab(Foundation+"UrbanStreetlight.prefab",t,new Vector3(99,0,134+i*29),90,new Vector3(.65f,.65f,.65f));
            }
        }
        static void Industry()
        {
            Transform t=Group("06 Timur - service and employment",districts);
            Parking(t,287,301,145,107,0);
            for(int row=0;row<2;row++)for(int i=0;i<3;i++)
            {
                float x=238+i*57,z=52+row*112;
                // Reuse broad institutional shells as workshops, with scaled-down height.
                Building("Community_30x18",t,x,z,0,1.2f);
                Box("Workshop loading apron",t,new Vector3(x,.07f,z-28),new Vector3(36,.14f,24),concrete,false);
                for(int j=0;j<2;j++)Box("Service container",t,new Vector3(x-7+j*14,1.6f,z+25),new Vector3(6,3,12),j==0?teal:stone,true);
            }
            Label("KAWASAN INDUSTRI",new Vector3(291,3.5f,225),0,t,.9f);
        }
        static void Parking(Transform t,float x,float z,float w,float h,float yaw)
        {
            Box("Accessible parking surface",t,new Vector3(x,.045f,z),new Vector3(w,.09f,h),asphalt,true);
            for(float px=x-w*.5f+5;px<x+w*.5f-3;px+=3)
            foreach(float side in new[]{-1f,1f})
                Piece("Parking bays",t,white,new Vector3(px,.105f,z+side*(h*.5f-4)),new Vector3(.10f,.01f,5),Quaternion.identity);
            // Access aprons join nearby streets without raised kerbs across driveways.
        }
        static void Tree(Vector3 p,float scale,Transform parent)
        {
            var go=Prefab(Optimized+(random.Next(3)==0?"Tree_01.prefab":"Tree_04.prefab"),parent,p,random.Next(360),Vector3.one*scale);
            var collider=go.AddComponent<CapsuleCollider>();collider.center=new Vector3(0,2,0);collider.radius=.20f;collider.height=4;
        }
        static bool Free(Vector3 p,float roadClearance=5)
        {
            if(network.Any(r=>Distance(p,r)<r.width*.5f+roadClearance)||p.magnitude<45)return false;
            return !buildings.Any(b=>p.x>b.min.x-5&&p.x<b.max.x+5&&p.z>b.min.z-5&&p.z<b.max.z+5);
        }
        static void StreetTreesAndLamps()
        {
            foreach(Road r in network)
            {
                Vector3 d=(r.b-r.a).normalized,right=new Vector3(d.z,0,-d.x);float len=Vector3.Distance(r.a,r.b);
                for(float s=22;s<len-15;s+=29)
                foreach(float side in new[]{-1f,1f})
                {
                    Vector3 p=r.a+d*s+right*side*(r.width*.5f+5.8f);
                    if(!Free(p,4.3f))continue;Tree(p,.74f+(float)random.NextDouble()*.18f,landscape);
                    Vector3 lamp=r.a+d*(s+12)+right*side*(r.width*.5f+2.8f);
                    if(!NearOther(lamp,r,12))Prefab(Foundation+"UrbanStreetlight.prefab",details,lamp,Quaternion.LookRotation(-right*side).eulerAngles.y);
                }
            }
        }
        static void EdgeLandscape()
        {
            // Woodland belt conceals the finite world without placing giant walls beside the road.
            for(int side=0;side<4;side++)for(int i=0;i<48;i++)
            {
                float along=-490+i*21,depth=433+(float)random.NextDouble()*55;
                Vector3 p=side==0?new Vector3(along,0,depth):side==1?new Vector3(along,0,-depth):side==2?new Vector3(depth,0,along):new Vector3(-depth,0,along);
                Tree(p,1.0f+(float)random.NextDouble()*.65f,landscape);
            }
        }
        static void Label(string text,Vector3 p,float yaw,Transform parent,float size)
        {
            var go=new GameObject(text);go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            var tm=go.AddComponent<TextMesh>();tm.text=text;tm.fontSize=64;tm.characterSize=size*.15f;tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.color=new Color(.92f,.91f,.79f);
            tm.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");go.GetComponent<MeshRenderer>().sharedMaterial=tm.font.material;
            float width=Mathf.Max(3,text.Length*size*.095f);
            var sign=Box("Wayfinding board",parent,p+go.transform.forward*.07f,new Vector3(width+.5f,size*.9f,.12f),teal,false);sign.transform.rotation=go.transform.rotation;
        }
        static void Wayfinding()
        {
            Label("ROAD SENSE  /  MERDEKA",new Vector3(-13,3.4f,-330),0,details,.85f);
            Label("PUSAT BANDAR   |   TAMAN TASIK",new Vector3(-13,3.1f,-65),0,details,.58f);
            foreach(float z in new[]{-315f,90f,290f})
            {
                Prefab(Streetscape+"Had laju 50.prefab",details,new Vector3(-10,.2f,z));
                Prefab(Streetscape+"Had laju 50.prefab",details,new Vector3(10,.2f,z+30),180);
            }
            Prefab(Streetscape+"School warning.prefab",details,new Vector3(-250,.2f,182),90);
            Prefab(Streetscape+"Had laju 30.prefab",details,new Vector3(-311,.2f,-235),180);
            // Crosswalks on straight approaches, set back from intersection conflict areas.
            foreach(float z in new[]{-152f,152f})
            for(float x=-7;x<=7;x+=1.3f)Piece("Pedestrian crossings",roads,white,new Vector3(x,.149f,z),new Vector3(.65f,.014f,3.2f),Quaternion.identity);
        }
        static void Lighting()
        {
            var t=Group("06 Daylight",root);
            var go=new GameObject("Afternoon sun");go.transform.SetParent(t,false);go.transform.rotation=Quaternion.Euler(48,-32,0);
            var light=go.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.65f;light.color=new Color(1,.94f,.83f);light.shadows=LightShadows.Soft;light.shadowBias=.045f;RenderSettings.sun=light;
            RenderSettings.skybox=AssetDatabase.LoadAssetAtPath<Material>("Assets/_RoadSense/Training/Materials/DaySky.mat");
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.53f,.65f,.74f);RenderSettings.ambientEquatorColor=new Color(.38f,.42f,.43f);RenderSettings.ambientGroundColor=new Color(.22f,.25f,.20f);
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=new Color(.66f,.75f,.78f);RenderSettings.fogStartDistance=720;RenderSettings.fogEndDistance=1550;
        }
        static void SetPlayerStart(Scene scene)
        {
            var car=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<RoadSense.Training.RoadCarController>(true)).FirstOrDefault(c=>c.gameObject.activeInHierarchy);
            if(car==null)throw new InvalidOperationException("Playable car not found in copied scene.");
            car.transform.SetPositionAndRotation(new Vector3(-5.6f,.65f,-325),Quaternion.identity);
            var camera=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<RoadSense.Training.RoadCarCamera>(true)).FirstOrDefault(c=>c.gameObject.activeInHierarchy);
            if(camera==null)throw new InvalidOperationException("Driving camera not found.");
            camera.target=car;camera.transform.SetPositionAndRotation(car.transform.position+new Vector3(0,2.2f,-5.8f),Quaternion.Euler(8,0,0));
        }
    }
}
