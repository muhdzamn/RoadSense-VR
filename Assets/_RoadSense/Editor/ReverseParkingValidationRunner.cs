#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ReverseParkingValidationRunner
{
    [Serializable] sealed class Report{public string status;public bool passed,menu,spawn,controller,timer,lineFail,obstacleFail,reset,realPass,resultUi,changeScenario,cleanup;public int groundedWheels;public Vector3 position,scale;public float elapsed;public string failure,runtimeError;}
    static Report report;
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/driving.unity",OpenSceneMode.Single);
        var runner=new GameObject("Reverse Parking Validation Runner").AddComponent<Runner>();runner.report=new Report{status="running"};
    }
    sealed class Runner:MonoBehaviour
    {
        public Report report;
        IEnumerator Start(){yield return RunTest();}
        IEnumerator RunTest()
        {
            bool failed=false;
            while(!failed)
            {
                var menu=UnityEngine.Object.FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include);var sc=UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);var car=sc?sc.player:null;var rev=GameObject.Find("Reverse Parking Button")?.GetComponent<Button>();var em=GameObject.Find("Emergency Braking Button")?.GetComponent<Button>();
                if(!menu||!sc||!car||!rev||!em)throw new Exception("required references missing");report.menu=rev.interactable&&!em.interactable;rev.onClick.Invoke();
                yield return new WaitForSeconds(1.25f);report.position=car.transform.position;report.scale=car.transform.localScale;report.spawn=Vector3.Distance(car.transform.position,sc.spawnPoint.position)<.5f&&Mathf.Abs(car.transform.eulerAngles.y-52.564f)<2f&&Vector3.Distance(car.transform.localScale,new Vector3(.1216687f,.0828255f,.09739415f))<.001f;report.controller=car.enabled&&!car.Body.isKinematic;report.groundedWheels=car.wheels.Count(w=>w&&w.isGrounded);
                var timer=menu.GetComponentInChildren<Canvas>(true).transform.Find("Timer");report.timer=timer&&timer.gameObject.activeInHierarchy;sc.TestLineFail();report.lineFail=sc.CurrentPhase==ReverseParkingScenario.Phase.Result&&sc.ParkingLineCollision&&!sc.Passed&&!car.enabled;sc.ResetScenario();report.reset=sc.CurrentPhase==ReverseParkingScenario.Phase.Running&&!sc.ParkingLineCollision&&!sc.ObstacleCollision&&car.enabled&&sc.ElapsedSeconds==0;sc.TestObstacleFail();report.obstacleFail=sc.ObstacleCollision&&!sc.Passed;
                sc.ResetScenario();yield return new WaitForFixedUpdate();var method=typeof(BeginnerPorsche).GetProperty("ReverseGearSelected");method.SetValue(car,true);car.Body.isKinematic=true;car.transform.SetPositionAndRotation(sc.targetParkingSpace.position,sc.targetParkingSpace.rotation);Physics.SyncTransforms();yield return new WaitForSeconds(2.2f);report.realPass=sc.Passed&&sc.ParkingPositionCorrect&&!sc.ParkingLineCollision&&!sc.ObstacleCollision;report.resultUi=GameObject.Find("Reverse Parking Result Canvas")?.activeInHierarchy==true;report.elapsed=sc.ElapsedSeconds;sc.ChangeScenario();yield return new WaitForSecondsRealtime(.25f);report.changeScenario=menu.State==ScenarioSelectionSystem.ScenarioState.ScenarioSelection&&Time.timeScale==0;
                failed=true;
            }
            report.passed=string.IsNullOrEmpty(report.failure)&&string.IsNullOrEmpty(report.runtimeError)&&report.menu&&report.spawn&&report.controller&&report.timer&&report.lineFail&&report.obstacleFail&&report.reset&&report.realPass&&report.resultUi&&report.changeScenario;report.status=report.passed?"passed":"failed";report.cleanup=SceneManager.GetActiveScene().path=="Assets/_RoadSense/Scenes/driving.unity";report.passed&=report.cleanup;Directory.CreateDirectory("Logs/ReverseParking");File.WriteAllText("Logs/ReverseParking/bugfix-play-validation.json",JsonUtility.ToJson(report,true));UnityEngine.Object.Destroy(gameObject);EditorApplication.isPlaying=false;
        }
        void OnApplicationQuit(){}
    }
}
#endif
