using System;
using System.Reflection;
static class AssessmentCheck
{
    public static void Run()
    {
        var t=Type.GetType("RoadSense.Integration.AssessmentRun");
        if(t==null) throw new Exception("FAIL: terminal assessment missing");
        dynamic pedestrian=Activator.CreateInstance(t,new object[]{"pedestrian"});
        pedestrian.Activate(0d,20d);
        if(pedestrian.Status!="ACTIVE") throw new Exception("FAIL: activation counted as completion");
        pedestrian.Sample(0.5d,15d,true,5d,false,false);
        pedestrian.Sample(1d,0d,true,3d,false,false);
        pedestrian.Sample(2.1d,0d,true,3d,false,false);
        if(pedestrian.Status!="COMPLETED" || pedestrian.ReactionMilliseconds!=500d) throw new Exception("FAIL: measured stop/reaction");
        pedestrian.Cancel(); if(pedestrian.Status!="COMPLETED") throw new Exception("FAIL: terminal mutated");
        dynamic blind=Activator.CreateInstance(t,new object[]{"blind-access"});
        blind.Activate(0d,25d); if(blind.Status!="FAILED") throw new Exception("FAIL: fast blind emergence accepted");
        dynamic violation=Activator.CreateInstance(t,new object[]{"violation"});
        violation.Activate(0d,10d);
        violation.Sample(0.5d,0d,true,3d,false,false);
        violation.Sample(2d,0d,true,3d,false,false);
        if(violation.Status!="ACTIVE") throw new Exception("FAIL: signal stop completed without green crossing");
        violation.Sample(3d,5d,false,-1d,true,true);
        if(violation.Status!="COMPLETED") throw new Exception("FAIL: valid green crossing");
        dynamic red=Activator.CreateInstance(t,new object[]{"violation"}); red.Activate(0d,10d);red.Sample(1d,5d,false,-1d,false,true);
        if(red.Status!="FAILED") throw new Exception("FAIL: red crossing accepted");
        dynamic collision=Activator.CreateInstance(t,new object[]{"pedestrian"});collision.Activate(0d,10d);collision.Fail("collision");
        if(collision.Status!="FAILED" || collision.Errors!=1) throw new Exception("FAIL: collision ignored");
        try { Activator.CreateInstance(t,new object[]{"arbitrary"}); throw new Exception("FAIL: registry not allowlisted"); } catch(TargetInvocationException e) when(e.InnerException is ArgumentException){}
        dynamic early=Activator.CreateInstance(t,new object[]{"blind-access"});early.Activate(0d,5d);early.Sample(0.1d,5d,false,10d,false,false);
        if(early.Status!="FAILED") throw new Exception("FAIL: blind emergence without prior stop");
        dynamic far=Activator.CreateInstance(t,new object[]{"violation"});far.Activate(0d,0d);far.Sample(0d,0d,true,18d,false,false);far.Sample(2d,0d,true,18d,false,false);far.Sample(3d,5d,false,-1d,true,true);
        if(far.Status!="FAILED") throw new Exception("FAIL: distant spawn stop accepted as signal stop");
        Console.WriteLine("assessment checks passed");
    }
}
