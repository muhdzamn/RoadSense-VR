using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class EnvironmentPopulate
{
    const string ScenePath="Assets/_RoadSense/Scenes/latestscene.unity", Out="Logs/EnvironmentPopulate";
    static Bounds BoundsOf(GameObject g) { var rs=g.GetComponentsInChildren<Renderer>(true); if(rs.Length==0)throw new Exception("No renderers: "+g.name); var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);return b; }
    static Rect Foot(Bounds b,float margin=0)=>Rect.MinMaxRect(b.min.x-margin,b.min.z-margin,b.max.x+margin,b.max.z+margin);
    static IEnumerable<Transform> All(Scene s)=>s.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true));
    static string Snapshot(Scene s)=>string.Join("\n",All(s).Where(t=>t.root.name=="Roads"||t.root.name=="Sidewalks").SelectMany(t=>t.GetComponents<Component>()).Where(c=>c).Select(c=>GlobalObjectId.GetGlobalObjectIdSlow(c)+"|"+EditorJsonUtility.ToJson(c)).OrderBy(x=>x,StringComparer.Ordinal));
    static List<Rect> Forbidden(Scene s)=>All(s).Where(t=>t.name=="Roads"||t.name=="Sidewalks"||t.name=="Parking"||t.name=="Buildings"||t.name=="Trees").SelectMany(t=>t.GetComponentsInChildren<Renderer>(true)).Where(r=>r.name!="Native road seam caps").Distinct().Select(r=>Foot(r.bounds,2)).ToList();
    static Collider Ground()=>GameObject.Find("Ground support and soil verge").GetComponent<Collider>();
    static bool Supported(Bounds b,out float height) { height=0;var ground=Ground(); foreach(var p in new[]{new Vector3(b.min.x,0,b.min.z),new Vector3(b.max.x,0,b.min.z),new Vector3(b.min.x,0,b.max.z),new Vector3(b.max.x,0,b.max.z),b.center}) {if(!ground.Raycast(new Ray(new Vector3(p.x,100,p.z),Vector3.down),out var hit,200))return false;height=hit.point.y+.015f;}return true; }
    [MenuItem("RoadSense/Populate Environment")]
    internal static void Populate()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Edit mode required");
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)scene=EditorSceneManager.OpenScene(ScenePath);
        if(scene.isDirty)throw new Exception("Unsaved scene; reopen saved scene before population");
        if(scene.GetRootGameObjects().Any(g=>g.name=="EnvironmentAdded"))throw new Exception("EnvironmentAdded already exists; refusing replacement");
        Directory.CreateDirectory(Out);File.Copy(ScenePath,Out+"/latestscene.before."+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".unity",false);
        var before=Snapshot(scene);File.WriteAllText(Out+"/protected.before.txt",before);var forbidden=Forbidden(scene);var roads=RoadEnvironmentRepair.Roads(scene);if(roads.Length==0)throw new Exception("No recursive roads");
        var lamp=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_RoadSense/Prefabs/Props/lampu_jalan.prefab");
        var buildings=AssetDatabase.FindAssets("t:GameObject",new[]{"Assets/_RoadSense/Models/Buildings"}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)).Distinct().OrderBy(p=>p).Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(g=>g).ToArray();
        if(!lamp||buildings.Length<3)throw new Exception("Missing existing lamp or diverse buildings");
        var root=new GameObject("EnvironmentAdded");int lamps=0,houses=0;var used=new HashSet<string>();
        try {
            foreach(var road in roads.Where(g=>g.name.StartsWith("Road_Straight")).OrderBy(g=>g.name)) {
                var rb=RoadEnvironmentRepair.RoadBounds(road);bool horizontal=rb.size.x>rb.size.z;float length=horizontal?rb.size.x:rb.size.z;var along=horizontal?Vector3.right:Vector3.forward;var side=horizontal?Vector3.forward:Vector3.right;
                for(float d=-length*.5f+28;d<length*.5f-24;d+=55)foreach(int sign in new[]{-1,1}) {
                    var edge=rb.center+along*d+side*sign*((horizontal?rb.extents.z:rb.extents.x)+27);
                    if(lamps<100&&TryPlace(lamp,edge,Quaternion.LookRotation(-side*sign),11,true,root.transform,forbidden,"Streetlight_"+(lamps+1)))lamps++;
                }
                for(float d=-length*.5f+40;d<length*.5f-35;d+=75)foreach(int sign in new[]{-1,1}) {
                    var asset=buildings[houses%buildings.Length];var pos=rb.center+along*d+side*sign*((horizontal?rb.extents.z:rb.extents.x)+62);
                    if(TryPlace(asset,pos,Quaternion.LookRotation(-side*sign),18+(houses%3)*3,false,root.transform,forbidden,"Building_"+(houses+1))) {houses++;used.Add(AssetDatabase.GetAssetPath(asset));}
                }
            }
            if(lamps<8||houses<5||used.Count<3)throw new Exception("Insufficient placements: "+lamps+" lamps "+houses+" buildings "+used.Count+" assets");
            if(before!=Snapshot(scene))throw new Exception("Existing component state changed");
            if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed");
        } catch {Object.DestroyImmediate(root);throw;}
        EditorSceneManager.OpenScene(ScenePath);Validate();
    }
    static bool TryPlace(GameObject asset,Vector3 p,Quaternion rotation,float height,bool lamp,Transform parent,List<Rect> forbidden,string name)
    {
        var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent.gameObject.scene);go.name=name;go.transform.SetParent(parent,false);go.transform.rotation=rotation;
        var b=BoundsOf(go);go.transform.localScale*=height/Mathf.Max(.01f,b.size.y);b=BoundsOf(go);go.transform.position+=new Vector3(p.x-b.center.x,0,p.z-b.center.z);b=BoundsOf(go);
        if(forbidden.Any(r=>r.Overlaps(Foot(b,1)))||!Supported(b,out var y)){Object.DestroyImmediate(go);return false;}
        go.transform.position+=Vector3.up*(y-b.min.y);b=BoundsOf(go);
        if(lamp) {var lights=go.GetComponentsInChildren<Light>(true);if(lights.Length==0){var fixture=new GameObject("Fixture light");fixture.transform.SetParent(go.transform,true);fixture.transform.position=new Vector3(b.center.x,b.max.y-.5f,b.center.z);var l=fixture.AddComponent<Light>();l.type=LightType.Point;l.range=22;l.intensity=2;l.color=new Color(1,.86f,.67f);}else foreach(var l in lights){l.enabled=true;l.intensity=Mathf.Max(1,l.intensity);}}
        forbidden.Add(Foot(b,3));return true;
    }
    internal static void Validate()
    {
        var scene=SceneManager.GetActiveScene();if(File.ReadAllText(Out+"/protected.before.txt")!=Snapshot(scene))throw new Exception("Protected roads changed after reopening");var root=scene.GetRootGameObjects().Single(g=>g.name=="EnvironmentAdded");var forbidden=Forbidden(scene);int lamps=0,houses=0,probes=0;float error=0;var assets=new HashSet<string>();
        foreach(Transform child in root.transform){var b=BoundsOf(child.gameObject);if(forbidden.Any(r=>r.Overlaps(Foot(b,1))))throw new Exception("Footprint overlap: "+child.name);if(!Supported(b,out var y))throw new Exception("Unsupported: "+child.name);error=Mathf.Max(error,Mathf.Abs(b.min.y-y));if(Mathf.Abs(b.min.y-y)>.025f)throw new Exception("Ground contact: "+child.name);probes+=5;forbidden.Add(Foot(b,3));if(child.name.StartsWith("Streetlight")){lamps++;if(!child.GetComponentsInChildren<Light>(true).Any(l=>l.enabled&&l.intensity>0))throw new Exception("Unlit lamp");}else{houses++;assets.Add(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject));}}
        if(lamps<8||houses<5||assets.Count<3)throw new Exception("Population incomplete");
        File.WriteAllText(Out+"/validation.txt","savedScene="+scene.path+"\nreopened=true\nroads="+RoadEnvironmentRepair.Roads(scene).Length+"\nlamps="+lamps+"\nbuildings="+houses+"\nbuildingAssets="+assets.Count+"\nfootprintOverlaps=0\ngroundProbes="+probes+"\nmaxGroundContactError="+error+"\n"+string.Join("\n",assets));
    }
}
