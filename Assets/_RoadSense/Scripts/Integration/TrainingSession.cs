using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using RoadSense.Training;
namespace RoadSense.Integration
{
    public class TrainingSession : MonoBehaviour
    {
        RoadCarController car; TrainingZone[] zones; TrainingZone selected;
        SessionClient client; AssessmentRun run; float started; bool submitted,starting,armed;
        string notice="Choose a scenario; manual practice never uploads.";
        public AssessmentCriteria manualCriteria=new AssessmentCriteria();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Bootstrap()
        {
            if(SceneManager.GetActiveScene().name=="RoadSenseTrainingScene"&&FindFirstObjectByType<TrainingSession>()==null)
                new GameObject("RoadSense Session HUD").AddComponent<TrainingSession>();
        }
        IEnumerator Start()
        {
            car=FindFirstObjectByType<RoadCarController>();zones=FindObjectsByType<TrainingZone>(FindObjectsSortMode.None);client=gameObject.AddComponent<SessionClient>();
            if(car==null){notice="Training vehicle missing";yield break;}
            car.VehicleReset+=OnReset;car.VehicleCollision+=OnVehicleCollision;
            foreach(var zone in zones) zone.Entered+=Entered;
            car.keyboardControl=false;car.SetDriveInput(0,0,1,false);
            // Protocol launcher supplies URI through a short-lived private inbox, not command-line arguments.
            string inbox=System.IO.Path.Combine(Application.persistentDataPath,"launch.inbox");
            string input=Application.absoluteURL;
            if(System.IO.File.Exists(inbox))
            {
                try {input=System.IO.File.ReadAllText(inbox);System.IO.File.Delete(inbox);}catch{notice="Launch inbox unavailable";yield break;}
            }
            if(!string.IsNullOrEmpty(input))
            {
                LaunchContract launch=null;try{launch=LaunchContract.Parse(input);}catch{notice="Launch rejected";}
                if(launch!=null){yield return client.Redeem(launch);if(client.Receipt!=null)Select(client.Receipt.scenarioId);}
            }
            client.RetryPending();
        }
        void Select(string id)
        {
            if(starting||client.Receipt!=null&&id!=client.Receipt.scenarioId)return;
            if(run!=null&&!run.Terminal){run.Cancel();Finish();}
            selected=Array.Find(zones,z=>z.ScenarioId==id);
            if(selected==null){notice="Scenario unavailable";return;}
            foreach(var z in zones){z.ResetScenario();z.GetComponent<Collider>().enabled=z==selected;}
            run=new AssessmentRun(id,client.Receipt!=null?client.Receipt.assessment:manualCriteria);submitted=false;armed=false;
            car.keyboardControl=false;car.SetDriveInput(0,0,1,false);
            // Existing triggers face +Z. Approach begins 18 m upstream in their lane.
            Vector3 position=selected.transform.position-selected.transform.forward*18;position.y=car.transform.position.y;
            var body=car.GetComponent<Rigidbody>();body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            body.position=position;body.rotation=selected.transform.rotation;
            notice=id=="violation"?"Stop before signal line; wait; proceed only on green.":id=="blind-access"?"Approach at <= "+run.Criteria.blindApproachKmh+" km/h. Stop before emerging vehicle.":"Brake when pedestrian emerges. Stop before crossing.";
            if(id=="violation"&&selected.signal!=null)selected.signal.BeginAssessment();
        }
        IEnumerator Arm()
        {
            if(starting||run==null||run.Terminal)yield break;starting=true;
            bool ok=false;yield return client.StartSession(value=>ok=value);starting=false;
            if(ok){started=Time.unscaledTime;armed=true;car.keyboardControl=true;if(run.Scenario=="violation")run.Activate(Time.unscaledTime,car.SpeedKmh);}
        }
        void Entered(RoadCarController driver)
        {
            if(driver!=car||!armed||run==null||run.Terminal)return;
            if(run.Scenario!="violation"&&run.Status=="READY"){run.Activate(Time.unscaledTime,car.SpeedKmh);selected.ActivateActors();}
        }
        void Update()
        {
            if(!armed||run==null||run.Terminal||selected==null)return;
            float projected=Vector3.Dot(car.transform.position-selected.transform.position,selected.transform.forward);
            // Existing pedestrian crossing lies 12 m beyond its trigger; blind access 13 m.
            double distance=(run.Scenario=="violation"?0:run.Scenario=="pedestrian"?12:13)-projected;
            if(run.Scenario=="blind-access")run.ObserveApproach(Time.unscaledTime,car.SpeedKmh,-projected);
            if(run.Status=="READY"&&Time.unscaledTime-started>run.Criteria.timeoutSeconds)run.Fail("approach timeout");
            run.Sample(Time.unscaledTime,car.SpeedKmh,car.BrakeInput>0.05f||car.IsBraking||car.HandbrakeActive,distance,selected.signal!=null&&selected.signal.MainGreen,projected>0);
            if(run.Terminal)Finish();
        }
        void OnReset(){if(run!=null&&!run.Terminal){run.Cancel();Finish();}foreach(var z in zones)z.ResetScenario();}
        void Finish()
        {
            if(submitted||run==null||!run.Terminal)return;
            submitted=true;armed=false;car.keyboardControl=false;car.SetDriveInput(0,0,0,false);
            var body=car.GetComponent<Rigidbody>();body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            client.Submit(new ResultPayload{submissionId=Guid.NewGuid().ToString("N"),status=run.Status,durationSeconds=Math.Max(0,Time.unscaledTime-started),reactionTime=run.ReactionMilliseconds,errorsCount=run.Errors,objectivesCompleted=run.Objectives,objectivesTotal=run.Total,approachSpeed=run.ApproachSpeed,resultDetails=run.Detail});
        }
        void OnVehicleCollision(){if(armed&&run!=null&&!run.Terminal){run.Fail("collision");Finish();}}
        void OnGUI()
        {
            GUI.skin.label.fontSize=18;GUI.skin.button.fontSize=18;
            GUILayout.BeginArea(new Rect(18,18,610,440),GUI.skin.box);
            GUILayout.Label("RoadSense Windows training — provisional practice criteria");
            GUILayout.Label("W/S drive • A/D steer • Shift brake • Space handbrake • R reset/cancel");
            GUILayout.Label(notice);
            if(car!=null)GUILayout.Label("Speed: "+car.SpeedKmh.ToString("F1")+" km/h");
            if(run!=null){GUILayout.Label(run.Scenario+" | "+run.Status+" | Objectives "+run.Objectives+"/"+run.Total+" | Errors "+run.Errors);GUILayout.Label("Reaction: "+(run.ReactionMilliseconds.HasValue?run.ReactionMilliseconds.Value.ToString("F0")+" ms":"not measured"));if(selected!=null&&selected.signal!=null&&run.Scenario=="violation")GUILayout.Label(selected.signal.MainGreen?"SIGNAL GREEN":"SIGNAL STOP");}
            if(run!=null&&run.Terminal){GUILayout.Label("Assessment: "+run.Detail);GUILayout.Label("Driving locked: assessment ended. Launch a new website session to retry.");}
            if(client!=null)GUILayout.Label(client.Message);
            if(client!=null&&client.Receipt==null&&!armed&&!starting)foreach(string id in AssessmentRun.Scenarios)if(GUILayout.Button("Practice: "+id))Select(id);
            if(run!=null&&run.Status=="READY"&&!armed&&!starting&&GUILayout.Button("Start challenge"))StartCoroutine(Arm());
            if(armed&&GUILayout.Button("Cancel assessment")){run.Cancel();Finish();}
            if(client!=null&&GUILayout.Button("Retry pending upload"))client.RetryPending();
            GUILayout.EndArea();
        }
        void OnDestroy(){if(car!=null){car.VehicleReset-=OnReset;car.VehicleCollision-=OnVehicleCollision;}if(zones!=null)foreach(var z in zones)if(z!=null)z.Entered-=Entered;}
    }
}
