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
using UnityEngine.UI;

[InitializeOnLoad]
public static class EmergencyDistinctLeadPlayCheck
{
    const string Prefix="EmergencyDistinctLeadPlayCheck.",ScenePath="Assets/_RoadSense/Scenes/driving.unity";
    [Serializable] sealed class Report{public string status;public bool passed,menu,leadActive,distinctModel,spawned,following,braking,resetKey,parkingScalePreserved,cleanup;public float leadSpeed;public Vector3 parkingScale;public List<string> failures=new(),runtimeErrors=new();}
    static Report r;static int phase;static float since;static double deadline;static bool writing;static bool Pending=>SessionState.GetBool(Prefix+"pending",false);
    static EmergencyDistinctLeadPlayCheck(){EditorApplication.playModeStateChanged+=Mode;EditorApplication.update+=Tick;Application.logMessageReceived+=Log;if(Pending){r=JsonUtility.FromJson<Report>(SessionState.GetString(Prefix+"report",""));deadline=EditorApplication.timeSinceStartup+60;}}
    public static void Run(){EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);r=new Report{status="running"};SessionState.SetBool(Prefix+"pending",true);deadline=EditorApplication.timeSinceStartup+60;Save();EditorApplication.isPlaying=true;}
    static void Mode(PlayModeStateChange m){if(!Pending)return;if(m==PlayModeStateChange.EnteredPlayMode){phase=0;since=Time.time;}if(m==PlayModeStateChange.EnteredEditMode){r.cleanup=SceneManager.GetActiveScene().path==ScenePath&&!SceneManager.GetActiveScene().isDirty;Need(r.cleanup,"cleanup");r.passed=r.failures.Count==0&&r.runtimeErrors.Count==0&&r.menu&&r.leadActive&&r.distinctModel&&r.spawned&&r.following&&r.braking&&r.resetKey&&r.parkingScalePreserved;r.status=r.passed?"passed":"failed";SessionState.SetBool(Prefix+"pending",false);Save();}}
    static void Tick(){if(!Pending||!EditorApplication.isPlaying)return;if(EditorApplication.timeSinceStartup>deadline){Need(false,"watchdog");Finish();return;}try{var em=UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);if(!em)return;if(phase==0){var b=Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(x=>x&&x.gameObject.name=="Emergency Braking Button");if(!b)return;r.menu=b.interactable;b.onClick.Invoke();phase=1;since=Time.time;}else if(phase==1){if(Time.time-since<.25f)return;r.leadActive=em.leadBody.gameObject.activeInHierarchy;r.distinctModel=em.leadBody.name.Contains("BMW")&&em.leadBody.GetComponent<BeginnerPorsche>()==null;r.spawned=Vector3.Distance(em.leadBody.position,em.leadStart.position)<.1f;r.resetKey=em.resetKey==UnityEngine.InputSystem.Key.T;var reverse=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);r.parkingScale=reverse.player.transform.localScale;r.parkingScalePreserved=Vector3.Distance(r.parkingScale,new Vector3(.1216687f,.0828255f,.09739415f))<.001f;Need(r.menu,"menu");Need(r.leadActive,"lead active");Need(r.distinctModel,"BMW distinct");Need(r.spawned,"lead spawn");Need(r.resetKey,"reset key");Need(r.parkingScalePreserved,"parking scale");em.ActivateScenario();phase=2;since=Time.time;}else if(phase==2){if(Time.time-since<1f)return;r.following=em.CurrentPhase==EmergencyBrakingScenario.Phase.Following&&em.LeadSpeedKmh>20f;r.leadSpeed=em.LeadSpeedKmh;Need(r.following,"following");phase=3;since=Time.time;}else if(phase==3){if(Time.time-since<3.1f)return;r.braking=em.CurrentPhase!=EmergencyBrakingScenario.Phase.Following&&em.BrakeLightsActive;Need(r.braking,"emergency braking");Finish();}Save();}catch(Exception x){Need(false,x.ToString());Finish();}}
    static void Need(bool c,string s){if(!c&&!r.failures.Contains(s))r.failures.Add(s);}static void Finish(){r.status="cleaning";Save();EditorApplication.isPlaying=false;}static void Log(string m,string st,LogType t){if(!Pending||r==null||writing||(t!=LogType.Error&&t!=LogType.Exception&&t!=LogType.Assert))return;var v=t+": "+m;if(!r.runtimeErrors.Contains(v))r.runtimeErrors.Add(v);}static void Save(){if(r==null)return;writing=true;try{var j=JsonUtility.ToJson(r,true);SessionState.SetString(Prefix+"report",j);Directory.CreateDirectory("Logs/EmergencyBraking");File.WriteAllText("Logs/EmergencyBraking/distinct-lead-play-validation.json",j);}finally{writing=false;}}
}
#endif
