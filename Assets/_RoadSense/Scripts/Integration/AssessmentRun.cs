using System;
namespace RoadSense.Integration
{
    // Provisional training heuristics, not clinical/safety certification. Units: km/h, metres, seconds.
    [Serializable] public class AssessmentCriteria
    {
        public double stopSpeedKmh=1, stopHoldSeconds=1, blindApproachKmh=10, timeoutSeconds=90, maxReactionMilliseconds=2000;
        public void Validate()
        {
            foreach(double v in new[]{stopSpeedKmh,stopHoldSeconds,blindApproachKmh,timeoutSeconds,maxReactionMilliseconds})
                if(double.IsNaN(v)||double.IsInfinity(v)||v<=0) throw new ArgumentException("Invalid assessment thresholds.");
        }
    }
    public sealed class AssessmentRun
    {
        public static readonly string[] Scenarios={"pedestrian","violation","blind-access"};
        public string Scenario {get;}
        public string Status {get;private set;}="READY";
        public int Errors {get;private set;}
        public int Objectives {get;private set;}
        public int Total => 2;
        public double? ReactionMilliseconds {get;private set;}
        public double ApproachSpeed {get;private set;}
        public string Detail {get;private set;}="";
        public readonly AssessmentCriteria Criteria;
        double started, stoppedAt=-1;
        bool stopped, priorStop;
        double priorStopAt=-1;
        public void ObserveApproach(double now,double speed,double distance)
        {
            if(Status!="READY")return;
            if(speed<=Criteria.stopSpeedKmh&&distance>0&&distance<=6)
            {if(priorStopAt<0)priorStopAt=now;if(now-priorStopAt>=Criteria.stopHoldSeconds)priorStop=true;}
            else priorStopAt=-1;
        }
        public bool Terminal => Status=="COMPLETED"||Status=="FAILED"||Status=="CANCELLED";
        public AssessmentRun(string scenario):this(scenario,new AssessmentCriteria()){}
        public AssessmentRun(string scenario,AssessmentCriteria criteria)
        {
            if(Array.IndexOf(Scenarios,scenario)<0) throw new ArgumentException("Unknown scenario.");
            criteria.Validate(); Scenario=scenario; Criteria=criteria;
        }
        public void Activate(double now,double speed)
        {
            if(Status!="READY")return;
            started=now; ApproachSpeed=speed; Status="ACTIVE";
            if(Scenario=="blind-access"&&(speed>Criteria.blindApproachKmh||!priorStop))Fail("must slow and stop before emergence");
        }
        public void Sample(double now,double speed,bool braking,double distance,bool green,bool crossed)
        {
            if(Status!="ACTIVE")return;
            if(now-started>Criteria.timeoutSeconds){Fail("timeout");return;}
            if(braking&&!ReactionMilliseconds.HasValue)ReactionMilliseconds=Math.Max(0,(now-started)*1000);
            if(distance<=0&&!stopped){Fail(Scenario=="violation"?"crossed before stop":"passed hazard before stop");return;}
            if(speed<=Criteria.stopSpeedKmh&&distance>0&&(Scenario!="violation"||distance<=6))
            {
                if(stoppedAt<0)stoppedAt=now;
                if(now-stoppedAt>=Criteria.stopHoldSeconds){stopped=true;Objectives=1;}
            }
            else stoppedAt=-1;
            if(Scenario=="violation")
            {
                if(crossed){if(green&&stopped){Objectives=2;Status="COMPLETED";}else Fail("signal violation");}
            }
            else if(stopped)
            {
                if(!ReactionMilliseconds.HasValue||ReactionMilliseconds.Value>Criteria.maxReactionMilliseconds)Fail("late or unmeasured braking");
                else {Objectives=2;Status="COMPLETED";}
            }
        }
        public void Fail(string reason){if(Terminal)return;Status="FAILED";Errors++;Detail=reason;}
        public void Cancel(){if(Terminal)return;Status="CANCELLED";Detail="driver reset/cancel";}
    }
}
