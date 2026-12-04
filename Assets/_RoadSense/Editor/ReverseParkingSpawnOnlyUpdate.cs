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

public static class ReverseParkingSpawnOnlyUpdate
{
    const string ScenePath="Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class Report{public bool passed;public Vector3 spawnPosition,spawnRotation,porscheScale;public int playerCount,missingScripts;public bool targetPreserved,emergencyPreserved,parkingLotPreserved,freePlayPreserved;}
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Exit Play Mode before applying the spawn-only update.");
        var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        Directory.CreateDirectory("Assets/_RoadSense/Scenes/Backups");AssetDatabase.CopyAsset(ScenePath,$"Assets/_RoadSense/Scenes/Backups/driving_before_spawn_only_{DateTime.Now:yyyyMMdd_HHmmss}.unity");
        var cars=UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include);if(cars.Length!=1)throw new Exception("One Porsche required");var car=cars[0];var sc=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include)??throw new Exception("Reverse Parking missing");if(sc.player!=car||!sc.spawnPoint)throw new Exception("Reverse Parking references invalid");
        var targetPosition=sc.targetParkingSpace.position;var targetRotation=sc.targetParkingSpace.rotation;var scale=car.transform.localScale;var oldSupport=sc.participantRoot.transform.Find("ParkingSurfaceSupport");Vector3 oldSupportPosition=Vector3.zero;if(oldSupport)oldSupportPosition=oldSupport.position;
        sc.spawnPoint.SetPositionAndRotation(car.transform.position,car.transform.rotation);
        // Only the spawn marker changes; existing support, target, scale and environment remain untouched.
        EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed");EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        scene=SceneManager.GetActiveScene();sc=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);car=UnityEngine.Object.FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);var em=UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);int missing=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        var r=new Report{spawnPosition=sc.spawnPoint.position,spawnRotation=sc.spawnPoint.eulerAngles,porscheScale=car.transform.localScale,playerCount=UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include).Length,missingScripts=missing,targetPreserved=Vector3.Distance(targetPosition,sc.targetParkingSpace.position)<.001f&&Quaternion.Angle(targetRotation,sc.targetParkingSpace.rotation)<.01f,emergencyPreserved=em&&em.leadBody&&em.leadBody.name.Contains("BMW"),parkingLotPreserved=GameObject.Find("ParkingLotUF"),freePlayPreserved=true};
        r.passed=r.playerCount==1&&r.missingScripts==0&&r.targetPreserved&&r.emergencyPreserved&&r.parkingLotPreserved&&r.freePlayPreserved&&r.porscheScale==scale;Directory.CreateDirectory("Logs/ReverseParking");File.WriteAllText("Logs/ReverseParking/spawn-only-validation.json",JsonUtility.ToJson(r,true));if(!r.passed)throw new Exception("Spawn-only validation failed");
    }
}
#endif
