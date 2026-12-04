using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class RoadEnvironmentInspection
{
    internal const string Output = "Logs/RoadEnvironment";
    [Serializable] internal class Data { public string scene; public bool dirty; public Item[] roots; public string[] treeAssets; public string[] scripts; }
    [Serializable] internal class Item { public string id,name,prefab; public Vector3 position,scale,euler; public Part[] parts; public string[] scripts; public int colliders,missingScripts; }
    [Serializable] internal class Part { public string name,mesh; public Vector3 center,size,localCenter,localSize; public string[] materials; public int vertices; }
    internal static void Inspect()
    {
        var scene = SceneManager.GetActiveScene();
        if(scene.path != "Assets/_RoadSense/Scenes/latestscene.unity" || EditorApplication.isPlaying) throw new InvalidOperationException("latestscene Edit mode required");
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output+"/hierarchy.txt",string.Join("\n",scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Select(t=>t.name+" | parent="+(t.parent?t.parent.name:"ROOT")+" | "+GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject))));
        if(!File.Exists(Output + "/original.unity")) {
            if(!EditorSceneManager.SaveScene(scene,Output + "/original.unity",true)) throw new IOException("Backup failed");
            File.Copy(scene.path + ".meta",Output + "/original.unity.meta",true);
        }
        var data = new Data { scene=scene.path,dirty=scene.isDirty,
            treeAssets=AssetDatabase.FindAssets("t:Model",new[]{"Assets/_RoadSense/Models/Props"}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.ToLowerInvariant().Contains("tree")).ToArray(),
            scripts=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MonoBehaviour>(true)).Where(s=>s).Select(s=>s.GetType().FullName).ToArray(),
            roots=scene.GetRootGameObjects().Select(g=>new Item { id=GlobalObjectId.GetGlobalObjectIdSlow(g).ToString(),name=g.name,prefab=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g),position=g.transform.position,scale=g.transform.lossyScale,euler=g.transform.eulerAngles,
                scripts=g.GetComponentsInChildren<MonoBehaviour>(true).Where(s=>s).Select(s=>s.GetType().FullName).ToArray(),colliders=g.GetComponentsInChildren<Collider>(true).Length,
                missingScripts=g.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)),
                parts=g.GetComponentsInChildren<Renderer>(true).Select(r=> { var f=r.GetComponent<MeshFilter>(); var m=f?f.sharedMesh:null; return new Part { name=r.name,mesh=m?AssetDatabase.GetAssetPath(m):"",center=r.bounds.center,size=r.bounds.size,localCenter=m?m.bounds.center:Vector3.zero,localSize=m?m.bounds.size:Vector3.zero,vertices=m?m.vertexCount:0,materials=r.sharedMaterials.Select(v=>v?v.name:"NULL").ToArray() }; }).ToArray() }).ToArray() };
        File.WriteAllText(Output+"/inspection.json",JsonUtility.ToJson(data,true));
    }
}
