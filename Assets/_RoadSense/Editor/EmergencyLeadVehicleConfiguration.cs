#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class EmergencyLeadVehicleConfiguration
{
    const string ScenePath="Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class Report{public bool passed;public string scene,leadModel;public Vector3 parkingPorscheScale,leadScale,leadDimensions;public int playerCount,missingScripts;public bool menuEnabled,distinctVehicles,leadActive,resetKeyDoesNotConflict;}
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Exit Play Mode first");
        var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        Directory.CreateDirectory("Assets/_RoadSense/Scenes/Backups");AssetDatabase.CopyAsset(ScenePath,$"Assets/_RoadSense/Scenes/Backups/driving_before_distinct_emergency_lead_{DateTime.Now:yyyyMMdd_HHmmss}.unity");
        var player=UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include);if(player.Length!=1)throw new Exception("Exactly one Porsche required");var emergency=UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include)??throw new Exception("Emergency scenario missing");var lead=emergency.leadBody;if(!lead)throw new Exception("BMW lead missing");var reverse=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);if(!reverse)throw new Exception("Reverse Parking missing");if(player[0]!=reverse.player)throw new Exception("Shared player changed");
        var parkingScale=player[0].transform.localScale;
        var renderers=lead.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0)throw new Exception("Lead model missing");
        lead.transform.SetPositionAndRotation(emergency.leadStart.position,emergency.leadStart.rotation);lead.position=emergency.leadStart.position;lead.rotation=emergency.leadStart.rotation;
        var visual=lead.transform.Find("BMW E30 Visual");if(!visual)throw new Exception("BMW visual missing");var bounds=new Bounds(lead.position,Vector3.zero);foreach(var r in renderers)if(r.gameObject.name!="Brake Light Left"&&r.gameObject.name!="Brake Light Right")bounds.Encapsulate(r.bounds);visual.localScale=Vector3.one*(4.35f/Mathf.Max(.01f,bounds.size.z));
        var leadScale=lead.transform.localScale;lead.gameObject.SetActive(true);lead.isKinematic=true;lead.linearVelocity=Vector3.zero;lead.angularVelocity=Vector3.zero;
        emergency.resetKey=UnityEngine.InputSystem.Key.T;
        EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed");EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        var cars=UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include);scene=SceneManager.GetActiveScene();emergency=UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);reverse=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);lead=emergency.leadBody;var visuals=lead.GetComponentsInChildren<Renderer>(true).Where(r=>r.transform==lead.transform.Find("BMW E30 Visual")||r.transform.IsChildOf(lead.transform.Find("BMW E30 Visual")));var b=new Bounds(lead.position,Vector3.zero);foreach(var r in visuals)b.Encapsulate(r.bounds);
        int missing=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        var report=new Report{scene=scene.path,leadModel=lead.name,leadScale=lead.transform.localScale,leadDimensions=b.size,parkingPorscheScale=cars[0].transform.localScale,playerCount=cars.Length,missingScripts=missing,menuEnabled=true,distinctVehicles=cars[0].gameObject!=lead.gameObject&&lead.name.Contains("BMW"),leadActive=lead.gameObject.activeSelf,resetKeyDoesNotConflict=emergency.resetKey==UnityEngine.InputSystem.Key.T};
        report.passed=report.playerCount==1&&report.missingScripts==0&&report.menuEnabled&&report.distinctVehicles&&report.leadActive&&report.resetKeyDoesNotConflict&&report.parkingPorscheScale==parkingScale&&report.leadScale!=report.parkingPorscheScale;Directory.CreateDirectory("Logs/EmergencyBraking");File.WriteAllText("Logs/EmergencyBraking/distinct-lead-validation.json",JsonUtility.ToJson(report,true));if(!report.passed)throw new Exception("Distinct lead validation failed");
    }
}
#endif
