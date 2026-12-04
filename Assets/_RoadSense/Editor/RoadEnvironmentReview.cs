using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

internal static class RoadEnvironmentReview
{
    internal static void Reopen() { EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity");RoadEnvironmentRepair.Validate();Probe();Capture(); }
    internal static void Probe(){var s=SceneManager.GetActiveScene();var roads=RoadEnvironmentRepair.Roads(s);Physics.SyncTransforms();var lines=new System.Collections.Generic.List<string>();foreach(var g in roads)for(int i=0;i<(g.name.StartsWith("Road_T")?3:g.name.StartsWith("Road_Cross")?4:2);i++){var p=RoadEnvironmentRepair.Port(g,i);var dir=(p-RoadEnvironmentRepair.Center(g)).normalized;var side=Vector3.Cross(Vector3.up,dir);foreach(float along in new[]{-2f,0,2f})foreach(float lane in new[]{-15f,0,15f}){var v=p+dir*along+side*lane;var hits=Physics.RaycastAll(new Vector3(v.x,5,v.z),Vector3.down,6).OrderBy(h=>h.distance).ToArray();if(hits.Length==0||hits[0].point.y<.25f||hits[0].point.y>.36f)lines.Add(g.name+" port="+i+" along="+along+" lane="+lane+" at="+v+" HIT="+(hits.Length>0?hits[0].collider.name+" y="+hits[0].point.y:"NONE"));}}File.WriteAllText("Logs/RoadEnvironment/seam-probes.txt",string.Join("\n",lines));}
    internal static void Scan(){var roads=RoadEnvironmentRepair.Roads(SceneManager.GetActiveScene());Physics.SyncTransforms();var errors=new System.Collections.Generic.List<string>();foreach(var g in roads.Where(v=>v.name.StartsWith("Road_Straight"))){var a=RoadEnvironmentRepair.Port(g,0);var b=RoadEnvironmentRepair.Port(g,1);int count=Mathf.CeilToInt(Vector3.Distance(a,b)/5);for(int i=1;i<count;i++)foreach(float lane in new[]{-15f,0,15f}){var p=Vector3.Lerp(a,b,(float)i/count)+g.transform.right*lane;var h=Physics.RaycastAll(p+Vector3.up*5,Vector3.down,6).OrderBy(v=>v.distance).FirstOrDefault();if(!h.collider||h.point.y<.25f||h.point.y>.37f)errors.Add(g.name+" "+p+" hit="+(h.collider?h.collider.name:"NONE")+" y="+h.point.y);}}File.WriteAllText("Logs/RoadEnvironment/lane-scan.txt",string.Join("\n",errors));}
    internal static void Capture() {
        var scene=SceneManager.GetActiveScene();var roads=RoadEnvironmentRepair.Roads(scene);var b=RoadEnvironmentRepair.RoadBounds(roads[0]);foreach(var road in roads.Skip(1))b.Encapsulate(RoadEnvironmentRepair.RoadBounds(road));
        Render("overview",new Vector3(b.center.x,2500,b.center.z),Quaternion.Euler(90,0,0),Mathf.Max(b.size.z*.57f,b.size.x*.57f),true);
        foreach(var name in new[]{"Road_Cross_01","Road_T_01 (4)","Road_T_01 (12)","Road_Side_01 (6)","Road_Straight_01 (15)"}){var g=roads.Single(v=>v.name==name);var c=RoadEnvironmentRepair.Center(g);var p=c+new Vector3(180,160,-180);Render(name.Replace(' ','_'),p,Quaternion.LookRotation(c-p),0,false);Render(name.Replace(' ','_')+"_top",c+Vector3.up*1000,Quaternion.Euler(90,0,0),200,true);}
        File.WriteAllText("Logs/RoadEnvironment/live-roads.json",JsonUtility.ToJson(new Report{roads=roads.Select(g=>new Road{name=g.name,position=g.transform.position,scale=g.transform.lossyScale,yaw=g.transform.eulerAngles.y,center=RoadEnvironmentRepair.Center(g),ports=Enumerable.Range(0,g.name.StartsWith("Road_T")?3:g.name.StartsWith("Road_Cross")?4:2).Select(i=>RoadEnvironmentRepair.Port(g,i)).ToArray()}).ToArray()},true));
    }
    [Serializable] class Report{public Road[] roads;}
    [Serializable] class Road{public string name;public Vector3 position,scale,center;public float yaw;public Vector3[] ports;}
    static void Render(string label,Vector3 position,Quaternion rotation,float size,bool ortho){var go=new GameObject("Disposable review camera");go.hideFlags=HideFlags.HideAndDontSave;var cam=go.AddComponent<Camera>();cam.transform.SetPositionAndRotation(position,rotation);cam.orthographic=ortho;cam.orthographicSize=size;cam.fieldOfView=65;cam.nearClipPlane=.1f;cam.farClipPlane=10000;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.44f,.64f,.8f);var rt=new RenderTexture(1600,1600,24);var old=RenderTexture.active;try{cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;var tex=new Texture2D(1600,1600,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,1600),0,0);tex.Apply();File.WriteAllBytes("Logs/RoadEnvironment/"+label+".png",tex.EncodeToPNG());Object.DestroyImmediate(tex);}finally{RenderTexture.active=old;cam.targetTexture=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}}
}
