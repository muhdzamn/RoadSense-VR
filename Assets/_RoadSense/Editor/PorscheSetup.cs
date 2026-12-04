using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class PorscheSetup
{
    const string Folder = "Assets/_RoadSense/Porsche";
    [Serializable] class Model { public string source; public Part[] groups; public Surface[] materials; }
    [Serializable] class Part { public string name; public float[] center,min,max; public int vertices; }
    [Serializable] class Surface { public string name,image; public float[] color; public float metallic,smoothness; public bool transparent,cutout,doubleSided; }
    static Vector3 V(float[] v) => new Vector3(v[0],v[1],v[2]);
    internal static void Build()
    {
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlayingOrWillChangePlaymode || scene.path!="Assets/_RoadSense/Scenes/latestscene.unity" || scene.isDirty)
            throw new InvalidOperationException("Porsche setup requires saved latestscene in Edit mode");
        if(scene.GetRootGameObjects().Any(g=>g.name=="Porsche Player"))throw new InvalidOperationException("Porsche already configured");
        Directory.CreateDirectory("Logs/Porsche");
        File.Copy(scene.path,"Logs/Porsche/before.unity",true);
        var model=JsonUtility.FromJson<Model>(File.ReadAllText(Folder+"/model.json"));
        if(!File.Exists(model.source))throw new FileNotFoundException("Existing Porsche source missing",model.source);
        var materials=model.materials.Select((s,i)=>Material(s,i)).ToArray();
        var root=new GameObject("Porsche Player");Undo.RegisterCreatedObjectUndo(root,"Add existing Porsche player");
        var rb=root.AddComponent<Rigidbody>();rb.mass=1450;
        var car=root.AddComponent<BeginnerPorsche>();
        var body=root.AddComponent<BoxCollider>();body.center=new Vector3(0,.49f,-.04f);body.size=new Vector3(1.78f,.65f,4.35f);
        var roof=new GameObject("Cabin collider");roof.transform.SetParent(root.transform,false);var cabin=roof.AddComponent<BoxCollider>();cabin.center=new Vector3(0,1.03f,-.15f);cabin.size=new Vector3(1.45f,.5f,1.75f);
        for(int i=0;i<model.groups.Length;i++)
        {
            var part=model.groups[i];var go=Geometry(part,materials);go.transform.SetParent(root.transform,false);go.transform.localPosition=V(part.center);
            if(part.name=="Body")continue;
            int n=Array.IndexOf(new[]{"FL","FR","RL","RR"},part.name);car.wheelVisuals[n]=go.transform;
            var wheel=new GameObject("WheelCollider "+part.name);wheel.transform.SetParent(root.transform,false);
            wheel.transform.localPosition=V(part.center)+Vector3.up*.1f;
            var w=wheel.AddComponent<WheelCollider>();w.radius=(part.max[1]-part.min[1])*.5f;w.mass=25;w.suspensionDistance=.2f;
            var spring=w.suspensionSpring;spring.spring=35000;spring.damper=4500;spring.targetPosition=.5f;w.suspensionSpring=spring;
            w.forceAppPointDistance=.1f;var sideways=w.sidewaysFriction;sideways.stiffness=1.4f;w.sidewaysFriction=sideways;
            car.wheels[n]=w;
        }
        var road=RoadEnvironmentRepair.Roads(scene).Single(g=>g.name=="Road_Straight_01 (21)");
        var center=RoadEnvironmentRepair.Center(road);var forward=Vector3.right;var right=Vector3.Cross(Vector3.up,forward);
        var spawn=center-right*10;spawn.y=.45f;root.transform.SetPositionAndRotation(spawn,Quaternion.LookRotation(forward));
        Physics.SyncTransforms();foreach(var w in car.wheels)if(!Physics.Raycast(w.transform.position+Vector3.up*3,Vector3.down,out var hit,5)||hit.point.y<.25f)throw new InvalidOperationException("Porsche spawn lacks road support");
        var camera=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>(true)).Single(c=>c.enabled);
        Undo.RecordObject(camera,"Configure Porsche camera");Undo.RecordObject(camera.transform,"Frame Porsche");
        camera.tag="MainCamera";camera.orthographic=false;camera.fieldOfView=62;camera.nearClipPlane=.1f;camera.farClipPlane=3000;
        camera.transform.position=root.transform.TransformPoint(new Vector3(0,3,-7));camera.transform.LookAt(root.transform.position+Vector3.up);car.followCamera=camera;
        EditorUtility.SetDirty(car);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new IOException("Porsche scene save failed");
        Selection.activeGameObject=root;SceneView.lastActiveSceneView?.Frame(new Bounds(root.transform.position,new Vector3(12,6,12)),false);
        File.WriteAllText("Logs/Porsche/setup.json",JsonUtility.ToJson(new SetupReport{scene=scene.path,source=model.source,spawn=spawn,wheelCount=car.wheels.Length,bodyBounds=new Bounds(new Vector3(0,.7f,0),new Vector3(2.03f,1.4f,4.57f))},true));
    }
    internal static void Appearance()
    {
        var scene=EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity");
        var root=scene.GetRootGameObjects().Single(g=>g.name=="Porsche Player");
        var glassPaths=new[]{"Assets/_RoadSense/Porsche/Material_6.mat","Assets/_RoadSense/Porsche/Material_96.mat","Assets/_RoadSense/Porsche/Material_97.mat"};
        foreach(var path in glassPaths)
        {
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m)throw new InvalidOperationException("Missing Porsche glass material: "+path);
            ConfigureClearGlass(m);
        }
        foreach(var path in new[]{"Assets/_RoadSense/Porsche/Material_89.mat","Assets/_RoadSense/Porsche/Material_91.mat"})
        {
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m)throw new InvalidOperationException("Missing Porsche tire material: "+path);
            ConfigureBlackTire(m);
        }
        var renderers=root.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0)throw new InvalidOperationException("Porsche renderers missing");
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new IOException("Porsche appearance save failed");
        File.WriteAllText("Logs/Porsche/appearance.json",JsonUtility.ToJson(new AppearanceReport{scene=scene.path,glassMaterials=glassPaths,tireMaterials=new[]{"Assets/_RoadSense/Porsche/Material_89.mat","Assets/_RoadSense/Porsche/Material_91.mat"},rendererCount=renderers.Length},true));
    }
    static void ConfigureClearGlass(Material m)
    {
        m.SetTexture("_BaseMap",null); m.SetTexture("_MainTex",null);
        var tint=new Color(.72f,.88f,.98f,.14f);
        m.SetColor("_BaseColor",tint); m.SetColor("_Color",tint);
        m.SetFloat("_Surface",1f); m.SetFloat("_Blend",0f); m.SetFloat("_SrcBlend",1f); m.SetFloat("_DstBlend",10f); m.SetFloat("_ZWrite",0f);
        m.SetOverrideTag("RenderType","Transparent"); m.renderQueue=3000;
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        EditorUtility.SetDirty(m);
    }
    static void ConfigureBlackTire(Material m)
    {
        m.SetColor("_BaseColor",new Color(.008f,.008f,.008f,1f)); m.SetColor("_Color",new Color(.008f,.008f,.008f,1f));
        m.SetFloat("_Surface",0f); m.SetFloat("_Metallic",0f); m.SetFloat("_Smoothness",.28f); m.SetFloat("_SrcBlend",1f); m.SetFloat("_DstBlend",0f); m.SetFloat("_ZWrite",1f);
        m.SetOverrideTag("RenderType","Opaque"); m.renderQueue=-1;
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        EditorUtility.SetDirty(m);
    }
    [Serializable] class AppearanceReport { public string scene; public string[] glassMaterials,tireMaterials; public int rendererCount; }
    internal static void ResizeAndSave()
    {
        var scene=EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity");
        var root=scene.GetRootGameObjects().Single(g=>g.name=="Porsche Player");
        Undo.RecordObject(root.transform,"Scale Porsche to road");
        root.transform.localScale=Vector3.one*2.5f;
        var car=root.GetComponent<BeginnerPorsche>();
        var cam=car.followCamera;
        Undo.RecordObject(cam.transform,"Frame scaled Porsche");
        cam.transform.position=root.transform.TransformPoint(new Vector3(0,7.5f,-17.5f));
        cam.transform.LookAt(root.transform.position+Vector3.up*2.5f);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new IOException("Scaled Porsche save failed");
        File.WriteAllText("Logs/Porsche/scale.json",JsonUtility.ToJson(new ScaleReport{scene=scene.path,scale=2.5f,bodyWidth=5.075f,bodyLength=11.425f},true));
    }
    [Serializable] class ScaleReport { public string scene; public float scale,bodyWidth,bodyLength; }
    internal static void FixWinding()
    {
        if(File.Exists("Logs/Porsche/winding-fixed.txt"))throw new InvalidOperationException("Porsche winding already corrected");
        foreach(var name in new[]{"Body","FL","FR","RL","RR"})
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"/"+name+".asset");
            for(int sub=0;sub<mesh.subMeshCount;sub++){var ids=mesh.GetTriangles(sub);for(int i=0;i<ids.Length;i+=3){int t=ids[i+1];ids[i+1]=ids[i+2];ids[i+2]=t;}mesh.SetTriangles(ids,sub);}
            mesh.RecalculateTangents();EditorUtility.SetDirty(mesh);
        }
        AssetDatabase.SaveAssets();File.WriteAllText("Logs/Porsche/winding-fixed.txt","GLB handedness and Unity front-face correction");Review();
    }
    internal static void Review()
    {
        var scene=EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity");
        var car=scene.GetRootGameObjects().Select(g=>g.GetComponent<BeginnerPorsche>()).Single(c=>c);
        if(car.wheels.Any(w=>!w)||car.wheelVisuals.Any(w=>!w)||!car.followCamera)throw new InvalidOperationException("Saved Porsche references missing");
        RoadEnvironmentRepair.Validate();
        var cam=car.followCamera;var rt=new RenderTexture(1280,720,24);var previous=RenderTexture.active;
        try {cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes("Logs/Porsche/setup.png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}
        finally {cam.targetTexture=null;RenderTexture.active=previous;Object.DestroyImmediate(rt);}
        Selection.activeGameObject=car.gameObject;
    }
    [Serializable] class SetupReport {public string scene,source;public Vector3 spawn;public int wheelCount;public Bounds bodyBounds;}
    static Material Material(Surface s,int i)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=s.name};
        m.SetColor("_BaseColor",new Color(s.color[0],s.color[1],s.color[2],s.color[3]));m.SetFloat("_Metallic",s.metallic);m.SetFloat("_Smoothness",s.smoothness);
        if(!string.IsNullOrEmpty(s.image)){var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/"+s.image);if(!tex)throw new InvalidOperationException("Porsche texture import missing: "+s.image);m.SetTexture("_BaseMap",tex);}
        m.SetFloat("_Cull",s.doubleSided?0:2);m.enableInstancing=true;
        if(s.transparent){m.SetFloat("_Surface",1);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;}
        if(s.cutout){m.SetFloat("_AlphaClip",1);m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;}
        AssetDatabase.CreateAsset(m,Folder+"/Material_"+i+".mat");return m;
    }
    static GameObject Geometry(Part part,Material[] materials)
    {
        var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var tris=new SortedDictionary<int,List<int>>();
        using(var r=new BinaryReader(File.OpenRead(Folder+"/"+part.name+".bytes")))
        {
            int count=r.ReadInt32();for(int j=0;j<count;j++)
            {
                int mat=r.ReadInt32(),n=r.ReadInt32(),indices=r.ReadInt32(),start=vertices.Count;if(!tris.ContainsKey(mat))tris[mat]=new List<int>();
                for(int v=0;v<n;v++){vertices.Add(new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()));normals.Add(new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()));float u=r.ReadSingle(),t=r.ReadSingle();uv.Add(new Vector2(u,1-t));}
                for(int k=0;k<indices;k++)tris[mat].Add(start+r.ReadInt32());
            }
            if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Porsche mesh length mismatch");
        }
        var mesh=new Mesh{name="Existing Porsche "+part.name,indexFormat=IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.subMeshCount=tris.Count;
        int sub=0;foreach(var t in tris.Values)mesh.SetTriangles(t,sub++);mesh.RecalculateBounds();mesh.RecalculateTangents();
        AssetDatabase.CreateAsset(mesh,Folder+"/"+part.name+".asset");var go=new GameObject(part.name);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterials=tris.Keys.Select(k=>materials[k]).ToArray();return go;
    }
}
