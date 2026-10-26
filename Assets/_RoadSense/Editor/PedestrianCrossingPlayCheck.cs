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
public static class PedestrianCrossingPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/PedestrianCrossing/play-validation.json";
    const string Prefix = "PedestrianCrossingPlayCheck.";
    [Serializable] sealed class Report
    {
        public string status="pending", scene=ScenePath, startedUtc, finishedUtc;
        public bool passed, selectionVerified, animationVerified, movementVerified, unsafeFailVerified, safePassVerified, resetVerified, resultUiVerified, cleanupVerified;
        public float pedestrianDistance, completionSeconds;
        public List<string> failures=new List<string>(), runtimeErrors=new List<string>();
    }
    static Report report; static PedestrianCrossingScenario scenario; static BeginnerPorsche player; static int phase; static float phaseStart; static Vector3 pedStart; static double deadline; static bool writing;
    static bool Pending => SessionState.GetBool(Prefix+"pending",false);
    static PedestrianCrossingPlayCheck(){EditorApplication.playModeStateChanged+=PlayState;EditorApplication.update+=Tick;Application.logMessageReceived+=Log;if(Pending){try{report=JsonUtility.FromJson<Report>(SessionState.GetString(Prefix+"report",""));}catch{report=null;}report??=new Report();deadline=EditorApplication.timeSinceStartup+100;}}
    [MenuItem("RoadSense/Tests/Pedestrian Crossing")]
    public static void Run()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode||Pending)throw new InvalidOperationException("Pedestrian check requires idle Edit mode");
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);if(scene.isDirty||SceneManager.sceneCount!=1)throw new InvalidOperationException("Open saved driving scene alone");
        report=new Report{startedUtc=DateTime.UtcNow.ToString("o")};Directory.CreateDirectory(Path.GetDirectoryName(Output));SessionState.SetBool(Prefix+"pending",true);deadline=EditorApplication.timeSinceStartup+100;Persist();EditorApplication.isPlaying=true;
    }
    static void PlayState(PlayModeStateChange state)
    {
        if(!Pending)return;
        if(state==PlayModeStateChange.EnteredPlayMode){scenario=UnityEngine.Object.FindFirstObjectByType<PedestrianCrossingScenario>(FindObjectsInactive.Include);player=scenario?scenario.player:null;if(!scenario||!player){Fail("Scenario/player missing");Finish();return;}phase=-1;phaseStart=Time.time;report.status="running";Persist();}
        else if(state==PlayModeStateChange.ExitingPlayMode){report.status="cleaning";Persist();}
        else if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    static void Tick()
    {
        if(!Pending||report==null)return;if(EditorApplication.timeSinceStartup>deadline){Fail("100-second watchdog timeout");Finish();return;}if(!EditorApplication.isPlaying||report.status!="running"||EditorApplication.isPaused)return;
        try
        {
            float elapsed=Time.time-phaseStart;
            if(phase==-1)
            {
                var button=Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b=>b&&b.gameObject.name=="Pedestrian Crossing Button");if(!button||!button.interactable)return;button.onClick.Invoke();if(Time.timeScale<=0)return;
                report.selectionVerified=scenario.CurrentPhase==PedestrianCrossingScenario.Phase.Ready&&scenario.IsArmed&&player.enabled;Require(report.selectionVerified,"Selection did not arm scenario while preserving control");scenario.ActivateScenario();pedStart=scenario.pedestrianBody.position;phase=0;phaseStart=Time.time;
            }
            else if(phase==0)
            {
                if(elapsed<.7f)return;report.pedestrianDistance=Vector3.Distance(pedStart,scenario.pedestrianBody.position);report.movementVerified=report.pedestrianDistance>.25f;report.animationVerified=scenario.pedestrianAnimator.enabled&&scenario.pedestrianAnimator.speed>0;Require(report.movementVerified,"Nathan did not move");Require(report.animationVerified,"Nathan walking animation did not play");scenario.RegisterUnsafeEntry();report.unsafeFailVerified=scenario.CurrentPhase==PedestrianCrossingScenario.Phase.Result&&!scenario.Passed&&scenario.UnsafeEntry;Require(report.unsafeFailVerified,"Unsafe crossing entry did not fail");report.resultUiVerified=GameObject.Find("Pedestrian Crossing UI")!=null;scenario.ResetScenario();report.resetVerified=scenario.CurrentPhase==PedestrianCrossingScenario.Phase.Ready&&scenario.IsArmed&&!scenario.Activated&&Vector3.Distance(scenario.pedestrianBody.position,scenario.pedestrianStart.position)<.05f;Require(report.resetVerified,"Reset did not restore ready state");scenario.ActivateScenario();player.Body.isKinematic=true;player.Body.position=scenario.stopLine.position-scenario.crossingCenter.forward;player.transform.position=player.Body.position;player.Body.linearVelocity=Vector3.zero;phase=1;phaseStart=Time.time;
            }
            else if(phase==1)
            {
                player.Body.linearVelocity=Vector3.zero;if(elapsed<7f&&scenario.CurrentPhase!=PedestrianCrossingScenario.Phase.Result)return;report.safePassVerified=scenario.CurrentPhase==PedestrianCrossingScenario.Phase.Result&&scenario.Passed&&scenario.Yielded&&scenario.PedestrianCleared;report.completionSeconds=elapsed;Require(report.safePassVerified,"Safe stop did not produce PASS after Nathan cleared");Finish();
            }
            Persist();
        }catch(Exception e){Fail(e.ToString());Finish();}
    }
    static void Require(bool c,string m){if(!c)Fail(m);} static void Fail(string m){if(report!=null&&!report.failures.Contains(m))report.failures.Add(m);} static void Finish(){if(EditorApplication.isPlayingOrWillChangePlaymode){report.status="cleaning";Persist();EditorApplication.isPlaying=false;}}
    static void Cleanup(){if(!Pending||report==null||EditorApplication.isPlayingOrWillChangePlaymode)return;var s=SceneManager.GetActiveScene();report.cleanupVerified=s.path==ScenePath&&SceneManager.sceneCount==1&&!s.isDirty;Require(report.cleanupVerified,"Cleanup failed");report.passed=report.cleanupVerified&&report.failures.Count==0&&report.runtimeErrors.Count==0&&report.selectionVerified&&report.animationVerified&&report.movementVerified&&report.unsafeFailVerified&&report.safePassVerified&&report.resetVerified&&report.resultUiVerified;report.status=report.passed?"passed":"failed";report.finishedUtc=DateTime.UtcNow.ToString("o");SessionState.SetBool(Prefix+"pending",false);Persist();}
    static void Log(string m,string st,LogType t){if(!Pending||report==null||writing||(t!=LogType.Error&&t!=LogType.Exception&&t!=LogType.Assert))return;var v=t+": "+m+"\n"+st;if(!report.runtimeErrors.Contains(v))report.runtimeErrors.Add(v);}
    static void Persist(){if(report==null)return;writing=true;try{var j=JsonUtility.ToJson(report,true);SessionState.SetString(Prefix+"report",j);File.WriteAllText(Output,j);}finally{writing=false;}}
}
#endif
