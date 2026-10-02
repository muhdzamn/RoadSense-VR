using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using RoadSense.Training;
public static class TrainingLocationAudit
{
    public const string Scene="Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity";
    public static void RelocateAndBuild()
    {
        var scene=EditorSceneManager.OpenScene(Scene);
        var zone=UnityEngine.Object.FindObjectsByType<TrainingZone>(FindObjectsSortMode.None).Single(z=>z.ScenarioId=="pedestrian");
        var delta=new Vector3(-1.75f,1,-120)-zone.transform.position;
        var moving=new System.Collections.Generic.HashSet<Transform>{zone.transform};
        foreach(var actor in zone.actors)if(actor!=null){moving.Add(actor.transform);foreach(var point in actor.route)if(point!=null)moving.Add(point);}
        foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if(t.name=="Zebra crossing"&&Mathf.Abs(t.position.z-(zone.transform.position.z+12))<8)moving.Add(t);
        foreach(var t in moving.Where(t=>!moving.Any(parent=>parent!=t&&t.IsChildOf(parent))).ToArray())t.position+=delta;
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Relocation save failed");
        Check();
        Debug.Log("Pedestrian relocated to straight road at (-1.75,1,-120)");
        RoadSenseWindowsBuild.Build();
    }
    public static void Check()
    {
        EditorSceneManager.OpenScene(Scene);
        Physics.SyncTransforms();
        var zone=UnityEngine.Object.FindObjectsByType<TrainingZone>(FindObjectsSortMode.None).Single(z=>z.ScenarioId=="pedestrian");
        for(float distance=-18;distance<=20;distance+=2)
        {
            var p=zone.transform.position+zone.transform.forward*distance;
            if(!Physics.Raycast(p+Vector3.up*20,Vector3.down,out var hit,50,~0,QueryTriggerInteraction.Ignore)||hit.collider.name!="Road surface")
                throw new Exception("Pedestrian approach is not an uninterrupted straight road at offset "+distance);
        }
        var blockers=Physics.OverlapBox(zone.transform.position+zone.transform.forward+Vector3.up*.5f,new Vector3(1.4f,.65f,20),zone.transform.rotation,~0,QueryTriggerInteraction.Ignore).Where(c=>c.GetComponentInParent<RoadCarController>()==null&&c.GetComponentInParent<TrainingActor>()==null).ToArray();
        if(blockers.Length>0)throw new Exception("Pedestrian corridor blocked by "+string.Join(",",blockers.Select(c=>c.name)));
        Debug.Log("PASS: pedestrian corridor straight ground and obstacle clearance");
    }
    public static void Inspect()
    {
        EditorSceneManager.OpenScene(Scene);
        Physics.SyncTransforms();
        var zone=UnityEngine.Object.FindObjectsByType<TrainingZone>(FindObjectsSortMode.None).Single(z=>z.ScenarioId=="pedestrian");
        var car=UnityEngine.Object.FindFirstObjectByType<RoadCarController>();
        Directory.CreateDirectory("IntegrationTestResults");
        using(var output=new StreamWriter("IntegrationTestResults/location-audit.txt"))
        {
            output.WriteLine("ZONE "+zone.name+" position="+zone.transform.position+" forward="+zone.transform.forward+" CAR_Y="+car.transform.position.y);
            foreach(var actor in zone.actors) if(actor!=null){output.WriteLine("ACTOR "+actor.name+" "+actor.transform.position);foreach(var p in actor.route)if(p!=null)output.WriteLine("ROUTE "+p.name+" "+p.position);}
            foreach(float z in new[]{-80f,-120f,-160f,-200f,-240f,80f,120f,160f,200f,240f})
            {
                var center=new Vector3(-1.75f,1,z);
                output.WriteLine("CANDIDATE center="+center);
                for(float distance=-18;distance<=20;distance+=4)
                {
                    var p=center+zone.transform.forward*distance;
                    var hits=Physics.RaycastAll(p+Vector3.up*20,Vector3.down,50,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).ToArray();
                    output.WriteLine("GROUND "+distance+" "+string.Join(";",hits.Take(3).Select(h=>h.collider.name+" y="+h.point.y.ToString("F2"))));
                }
                var blockers=Physics.OverlapBox(center+zone.transform.forward+Vector3.up*1.5f,new Vector3(2,1,20),zone.transform.rotation,~0,QueryTriggerInteraction.Ignore).Where(c=>c.GetComponentInParent<RoadCarController>()==null&&c.GetComponentInParent<TrainingActor>()==null);
                output.WriteLine("OVERLAP "+string.Join(";",blockers.Select(c=>c.name+" minY="+c.bounds.min.y.ToString("F2")+" maxY="+c.bounds.max.y.ToString("F2")).Distinct().Take(30)));
            }
        }
        Debug.Log("Training location audit saved");
    }
}
