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

public static class ReferenceCrossingProportionRepair
{
    const string ScenePath="Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class Measurement{public Vector3 position;public string objectName;public Vector3 point;public bool hit;}
    [Serializable] sealed class Report{public bool passed;public Vector3 crossingCenter,porscheScale,pedestrianVisualScale;public float measuredRoadWidth,crossingWidth,crossingLength,pedestrianHeight,pedestrianFootOffset;public int stripeCount,playerCount,missingScripts;public bool uniformPedestrianScale,triggersResized,pathAligned,roadPreserved;}
    static Bounds Bounds(GameObject go){var rs=go.GetComponentsInChildren<Renderer>(true);if(rs.Length==0)throw new Exception("No renderers: "+go.name);var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);return b;}
    public static void Repair()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Exit Play Mode first");var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);var s=UnityEngine.Object.FindAnyObjectByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include)??throw new Exception("Reference crossing missing");var car=UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include)??throw new Exception("Porsche missing");var lot=GameObject.Find("ParkingLotUF");Vector3 lotPosition=lot?lot.transform.position:Vector3.zero,lotScale=lot?lot.transform.localScale:Vector3.one;Quaternion lotRotation=lot?lot.transform.rotation:Quaternion.identity;var playerScale=car.transform.localScale;
        Directory.CreateDirectory("Assets/_RoadSense/Scenes/Backups");AssetDatabase.CopyAsset(ScenePath,$"Assets/_RoadSense/Scenes/Backups/driving_before_crossing_proportions_{DateTime.Now:yyyyMMdd_HHmmss}.unity");
        var visual=s.pedestrianBody.transform.Find("Nathan Animated Visual");if(!visual)throw new Exception("Nathan visual missing");
        // Restore the prefab's original local scale before deriving a single uniform factor.
        var prefab=PrefabUtility.GetCorrespondingObjectFromSource(visual.gameObject);if(prefab)visual.localScale=prefab.transform.localScale;
        var bounds=Bounds(visual.gameObject);float factor=1.7f/bounds.size.y;visual.localScale*=factor;
        float footCorrection=visual.position.y-(Bounds(visual.gameObject).min.y-s.pedestrianBody.position.y)+.005f;visual.position=new Vector3(visual.position.x,footCorrection,visual.position.z);
        bounds=Bounds(visual.gameObject);float pedestrianHeight=bounds.size.y,footOffset=bounds.min.y-s.pedestrianBody.position.y;
        // Measure the asphalt corridor from actual Sunshine Keys road meshes/colliders.
        var center=s.crossingCenter.position;var right=s.crossingCenter.right;float roadHalf=0;for(float x=.25f;x<=20;x+=.25f){bool supported=false;foreach(var origin in new[]{center+right*x,center-right*x})foreach(var h in Physics.RaycastAll(origin+Vector3.up*5,Vector3.down,10,~0,QueryTriggerInteraction.Ignore))if(h.normal.y>.9f&&h.collider.GetComponentsInParent<Transform>(true).Any(t=>t.name=="SunshineKeys_City")){supported=true;break;}if(supported)roadHalf=x;}
        float roadWidth=roadHalf>0?Mathf.Clamp(roadHalf*2f,6f,8f):7.2f;float width=Mathf.Clamp(roadWidth,6f,8f);float length=3f;const float pitch=.5f;const float stripeDepth=.22f;
        var stripes=s.crossingCenter.Cast<Transform>().Where(t=>t.name.StartsWith("Zebra Stripe")).OrderBy(t=>t.name).ToArray();if(stripes.Length!=11)throw new Exception("Expected 11 zebra stripes");for(int i=0;i<stripes.Length;i++){stripes[i].localPosition=new Vector3(0,0,(i-5)*pitch);stripes[i].localRotation=Quaternion.identity;stripes[i].localScale=new Vector3(width,.012f,stripeDepth);}
        s.pedestrianCrossingZone.size=new Vector3(width+1f,2.2f,length+.5f);s.pedestrianCrossingZone.center=new Vector3(0,0,0);s.pedestrianSafetyZone.size=new Vector3(width+2f,2.2f,length+3f);s.pedestrianSafetyZone.center=Vector3.zero;
        // Keep the current path and endpoint heights, and only align Nathan to its marker.
        s.pedestrianBody.transform.SetPositionAndRotation(s.pedestrianStart.position,s.pedestrianStart.rotation);s.pedestrianBody.position=s.pedestrianStart.position;
        EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed");EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);scene=SceneManager.GetActiveScene();s=UnityEngine.Object.FindAnyObjectByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include);car=UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);visual=s.pedestrianBody.transform.Find("Nathan Animated Visual");bounds=Bounds(visual.gameObject);int missing=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        var r=new Report{crossingCenter=s.crossingCenter.position,porscheScale=car.transform.localScale,pedestrianVisualScale=visual.localScale,measuredRoadWidth=roadWidth,crossingWidth=width,crossingLength=10*pitch+stripeDepth,pedestrianHeight=bounds.size.y,pedestrianFootOffset=bounds.min.y-s.pedestrianBody.position.y,stripeCount=stripes.Length,playerCount=UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include).Length,missingScripts=missing,uniformPedestrianScale=Mathf.Abs(visual.localScale.x-visual.localScale.y)<.0001f&&Mathf.Abs(visual.localScale.y-visual.localScale.z)<.0001f,triggersResized=s.pedestrianCrossingZone.size.x<=width+1f&&s.pedestrianSafetyZone.size.x<=width+2f,pathAligned=Mathf.Abs(Vector3.Angle(s.crossingCenter.forward,s.pedestrianEnd.position-s.pedestrianStart.position)-90)<3,roadPreserved=!lot||(lot.transform.position==lotPosition&&lot.transform.localScale==lotScale&&lot.transform.rotation==lotRotation)};
        r.passed=r.playerCount==1&&r.missingScripts==0&&r.stripeCount==11&&r.pedestrianHeight>=1.55f&&r.pedestrianHeight<=1.85f&&Mathf.Abs(r.pedestrianFootOffset)<.05f&&r.uniformPedestrianScale&&r.triggersResized&&r.pathAligned&&r.roadPreserved&&r.porscheScale==playerScale;Directory.CreateDirectory("Logs/PedestrianCrossing");File.WriteAllText("Logs/PedestrianCrossing/proportion-validation.json",JsonUtility.ToJson(r,true));if(!r.passed)throw new Exception("Proportion validation failed");
    }
}
#endif
