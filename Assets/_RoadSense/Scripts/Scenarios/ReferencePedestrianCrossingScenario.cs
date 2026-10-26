using System;
using System.Linq;
using RoadSense.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RoadSense.Scenarios
{
    public sealed class ReferencePedestrianCrossingScenario : MonoBehaviour
    {
        public enum Phase { Ready, WaitingForApproach, Crossing, Cleared, Result }
        public BeginnerPorsche player;
        public Transform playerStart,pedestrianStart,pedestrianEnd,crossingCenter,stopLine;
        public Rigidbody pedestrianBody;
        public Animator pedestrianAnimator;
        public BoxCollider pedestrianDetectionZone,pedestrianCrossingZone,pedestrianSafetyZone;
        public GameObject participantRoot;
        public float pedestrianSpeed=1.35f;
        public Phase CurrentPhase {get;private set;}=Phase.Ready;
        public bool PedestrianMoving {get;private set;}
        public bool PedestrianInsideCrossing {get;private set;}
        public bool StoppedBeforeCrossing {get;private set;}
        public bool PedestrianCollision {get;private set;}
        public bool PedestrianCrossedSafely {get;private set;}
        public bool Passed {get;private set;}
        public float ReactionTime {get;private set;}
        public float InitialSpeedKmh {get;private set;}
        public string FailureReason {get;private set;}
        float activatedAt,stoppedSince=-1f,scenarioStartedAt=-1f;
        bool playerWasKinematic;
        Canvas ui;
        GameObject resultPanel;
        Text message,metrics;
        Button retry,change;
        void Awake()
        {
            if(!player)player=FindAnyObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);
            if(!player||!playerStart||!pedestrianStart||!pedestrianEnd||!crossingCenter||!stopLine||!pedestrianBody||!pedestrianAnimator||!pedestrianDetectionZone||!pedestrianCrossingZone||!pedestrianSafetyZone||!participantRoot){Debug.LogError("Pedestrian Crossing references are incomplete.",this);enabled=false;return;}
            pedestrianAnimator.applyRootMotion=false;
            playerWasKinematic=player.Body.isKinematic;
        }
        void Update()
        {
            if(CurrentPhase!=Phase.Crossing&&CurrentPhase!=Phase.Cleared)return;
            EnsureUI();
            if(CurrentPhase==Phase.Crossing)
            {
                var fromPed=pedestrianBody.position-player.transform.position;
                bool near=Vector3.Dot(player.transform.position-pedestrianBody.position,crossingCenter.forward)<2f&&Vector3.Distance(player.transform.position,pedestrianBody.position)<2.2f;
                if(near&&player.SpeedKmh>1f){Finish(false,"Unsafe Passing During Crossing");return;}
                if(ReactionTime==0&&player.BrakeInputActive)ReactionTime=Time.time-activatedAt;
                float before=Vector3.Dot(stopLine.position-player.transform.position,crossingCenter.forward);
                if(!StoppedBeforeCrossing&&before>.1f&&player.SpeedKmh<=1f){if(stoppedSince<0)stoppedSince=Time.time;if(Time.time-stoppedSince>=.6f)StoppedBeforeCrossing=true;}else if(!StoppedBeforeCrossing)stoppedSince=-1f;
                if(StoppedBeforeCrossing&&player.SpeedKmh>2f){Finish(false,"Unsafe Passing During Crossing");return;}
            }
            if(ui){message.text=CurrentPhase==Phase.Crossing?(StoppedBeforeCrossing?"WAIT — PEDESTRIAN CROSSING":"PEDESTRIAN CROSSING AHEAD — SLOW DOWN"):"CROSSING CLEAR — CONTINUE DRIVING";message.color=CurrentPhase==Phase.Cleared?new Color(.35f,1f,.6f):new Color(1f,.8f,.2f);metrics.text="";metrics.gameObject.SetActive(false);}
        }
        void FixedUpdate()
        {
            if(CurrentPhase!=Phase.Crossing)return;
            PedestrianInsideCrossing=pedestrianCrossingZone.bounds.Contains(pedestrianBody.position);
            var next=Vector3.MoveTowards(pedestrianBody.position,pedestrianEnd.position,pedestrianSpeed*Time.fixedDeltaTime);
            pedestrianBody.MovePosition(next);
            if((next-pedestrianEnd.position).sqrMagnitude<.0064f){pedestrianBody.position=pedestrianEnd.position;PedestrianMoving=false;PedestrianInsideCrossing=false;PedestrianCrossedSafely=StoppedBeforeCrossing&&!PedestrianCollision;pedestrianAnimator.speed=0;CurrentPhase=Phase.Cleared;if(StoppedBeforeCrossing)Finish(true,"");else Finish(false,"Failed to Stop for Pedestrian");}
        }
        public void ArmScenario(){gameObject.SetActive(true);if(!enabled)enabled=true;participantRoot.SetActive(true);ResetScenario();}
        public void DisarmScenario(){CurrentPhase=Phase.Ready;PedestrianMoving=false;if(pedestrianAnimator)pedestrianAnimator.speed=0;if(ui)ui.gameObject.SetActive(false);if(participantRoot)participantRoot.SetActive(false);}
        public void ResetScenario()
        {
            CurrentPhase=Phase.WaitingForApproach;PedestrianMoving=PedestrianInsideCrossing=StoppedBeforeCrossing=PedestrianCollision=PedestrianCrossedSafely=Passed=false;ReactionTime=InitialSpeedKmh=0;FailureReason="";activatedAt=stoppedSince=0;stoppedSince=-1;scenarioStartedAt=Time.time;
            if(player){player.Body.isKinematic=playerWasKinematic;player.Body.linearVelocity=Vector3.zero;player.Body.angularVelocity=Vector3.zero;player.Body.position=playerStart.position;player.Body.rotation=playerStart.rotation;player.transform.SetPositionAndRotation(playerStart.position,playerStart.rotation);Physics.SyncTransforms();player.enabled=true;}
            if(pedestrianBody){pedestrianBody.position=pedestrianStart.position;pedestrianBody.rotation=pedestrianStart.rotation;pedestrianBody.transform.SetPositionAndRotation(pedestrianStart.position,pedestrianStart.rotation);}
            if(pedestrianAnimator){pedestrianAnimator.Rebind();pedestrianAnimator.Update(0);pedestrianAnimator.Play("Walk",0,0);pedestrianAnimator.speed=0;}
            if(resultPanel)resultPanel.SetActive(false);if(message)message.gameObject.SetActive(true);if(metrics)metrics.color=new Color(.3f,1f,.55f);
            if(ui)ui.gameObject.SetActive(false);
        }
        public void DetectPlayer(Collider other,bool approach)
        {
            if(CurrentPhase!=Phase.WaitingForApproach&&CurrentPhase!=Phase.Crossing&&CurrentPhase!=Phase.Cleared)return;
            if(!IsPlayer(other))return;
            if(approach){if(CurrentPhase==Phase.WaitingForApproach)StartCrossing();}
            else if(CurrentPhase==Phase.Crossing&&!StoppedBeforeCrossing)Finish(false,"Failed to Stop for Pedestrian");
        }
        void StartCrossing()
        {
            CurrentPhase=Phase.Crossing;activatedAt=Time.time;InitialSpeedKmh=player.SpeedKmh;ReactionTime=0;PedestrianMoving=true;pedestrianAnimator.speed=1;EnsureUI();ui.gameObject.SetActive(true);
        }
        public void RegisterCollision(GameObject other){if(CurrentPhase!=Phase.Crossing||!IsPlayer(other))return;PedestrianCollision=true;Finish(false,"Pedestrian Collision");}
        bool IsPlayer(Collider c)=>c&&(c.attachedRigidbody==player.Body||c.transform.root==player.transform.root);
        bool IsPlayer(GameObject go)=>go&&(go==player.gameObject||go.transform.root==player.transform.root||go.GetComponentInParent<Rigidbody>()==player.Body);
        void Finish(bool pass,string reason)
        {
            if(CurrentPhase==Phase.Result)return;Passed=pass;FailureReason=reason;CurrentPhase=Phase.Result;PedestrianMoving=false;pedestrianAnimator.speed=0;
            player.Body.linearVelocity=Vector3.zero;player.Body.angularVelocity=Vector3.zero;player.Body.isKinematic=true;player.enabled=false;
            EnsureUI();ui.gameObject.SetActive(true);message.gameObject.SetActive(false);resultPanel.SetActive(true);
            string details=$"Reaction Time: {ReactionTime:0.00} s\nInitial Speed: {InitialSpeedKmh:0} km/h\nStopped Before Crossing: {(StoppedBeforeCrossing?"YES":"NO")}\nPedestrian Collision: {(PedestrianCollision?"YES":"NO")}\nPedestrian Crossed Safely: {(PedestrianCrossedSafely?"YES":"NO")}"+(pass?"":"\nReason: "+reason);
            metrics.text="PEDESTRIAN CROSSING\n\n"+details+"\n\nRESULT: "+(pass?"PASS":"FAIL");metrics.color=pass?new Color(.3f,1f,.55f):new Color(1f,.38f,.38f);metrics.gameObject.SetActive(true);
            retry.gameObject.SetActive(true);change.gameObject.SetActive(true);
            TrainingResultReporter.ReportCompleted("Pedestrian Crossing",pass?"PASS":"FAIL",scenarioStartedAt>=0?Mathf.Max(0f,Time.time-scenarioStartedAt):-1f);
        }
        void EnsureUI()
        {
            if(ui)return;
            var go=new GameObject("Reference Crossing Result UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));go.transform.SetParent(transform,false);ui=go.GetComponent<Canvas>();ui.renderMode=RenderMode.ScreenSpaceOverlay;ui.sortingOrder=710;var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
            message=MakeText(go.transform,"Scenario Message",26,new Vector2(0,-32),new Vector2(900,75));
            resultPanel=new GameObject("Result Panel",typeof(RectTransform),typeof(Image));resultPanel.transform.SetParent(go.transform,false);
            var panelRect=resultPanel.GetComponent<RectTransform>();panelRect.anchorMin=panelRect.anchorMax=new Vector2(.5f,.5f);panelRect.anchoredPosition=Vector2.zero;panelRect.sizeDelta=new Vector2(800,620);resultPanel.GetComponent<Image>().color=new Color(.025f,.04f,.075f,.97f);
            metrics=MakeText(resultPanel.transform,"Result Details",31,Vector2.zero,new Vector2(720,470));var metricsRect=metrics.rectTransform;metricsRect.anchorMin=new Vector2(.05f,.22f);metricsRect.anchorMax=new Vector2(.95f,.95f);metricsRect.offsetMin=metricsRect.offsetMax=Vector2.zero;metrics.gameObject.SetActive(false);
            retry=MakeButton(resultPanel.transform,"TRY AGAIN",new Vector2(-180,-245));retry.onClick.AddListener(ResetScenario);change=MakeButton(resultPanel.transform,"CHANGE SCENARIO",new Vector2(180,-245));change.onClick.AddListener(()=>{DisarmScenario();FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include)?.ReturnToScenarioSelection();});
            resultPanel.SetActive(false);
        }
        Text MakeText(Transform p,string name,int size,Vector2 pos,Vector2 dimensions){var go=new GameObject(name,typeof(RectTransform),typeof(Text));go.transform.SetParent(p,false);var r=go.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.anchoredPosition=pos;r.sizeDelta=dimensions;var t=go.GetComponent<Text>();t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=size;t.fontStyle=FontStyle.Bold;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;return t;}
        Button MakeButton(Transform p,string label,Vector2 pos){var go=new GameObject(label+" Button",typeof(RectTransform),typeof(Image),typeof(Button));go.transform.SetParent(p,false);var r=go.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.anchoredPosition=pos;r.sizeDelta=new Vector2(330,76);go.GetComponent<Image>().color=new Color(.16f,.43f,.82f);var t=MakeText(go.transform,"Label",22,Vector2.zero,new Vector2(310,70));t.text=label;t.rectTransform.anchorMin=Vector2.zero;t.rectTransform.anchorMax=Vector2.one;t.rectTransform.offsetMin=t.rectTransform.offsetMax=Vector2.zero;return go.GetComponent<Button>();}
    }
    public sealed class ReferenceCrossingZoneRelay:MonoBehaviour{public ReferencePedestrianCrossingScenario scenario;public bool approach;void OnTriggerEnter(Collider other){if(scenario)scenario.DetectPlayer(other,approach);}void OnTriggerStay(Collider other){if(scenario)scenario.DetectPlayer(other,approach);}}
    public sealed class ReferencePedestrianCollisionRelay:MonoBehaviour{public ReferencePedestrianCrossingScenario scenario;void OnCollisionEnter(Collision c){if(scenario)scenario.RegisterCollision(c.gameObject);}}
}
