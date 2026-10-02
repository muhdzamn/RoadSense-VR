using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
public class IntegrationTests
{
    static Type T(string name)=>Type.GetType("RoadSense.Integration."+name+", Assembly-CSharp",true);
    [TestCase("https://launch?sessionId=a&launchToken=abcdefghijklmnop")]
    [TestCase("roadsensevr://launch?sessionId=a&launchToken=abcdefghijklmnop&scene=arbitrary")]
    [TestCase("roadsensevr://launch?sessionId=a&sessionId=b&launchToken=abcdefghijklmnop")]
    [TestCase("roadsensevr://launch?sessionId=../a&launchToken=abcdefghijklmnop")]
    [TestCase("roadsensevr://launch?sessionId=a&launchToken=x")]
    public void RejectUntrustedLaunch(string input){var e=Assert.Throws<TargetInvocationException>(()=>T("LaunchContract").GetMethod("Parse").Invoke(null,new object[]{input}));Assert.That(e.InnerException,Is.InstanceOf<ArgumentException>());}
    [Test] public void LaunchPreservesOpaqueSession(){var t=T("LaunchContract");var v=t.GetMethod("Parse").Invoke(null,new object[]{"roadsensevr://launch?sessionId=abc-123&launchToken=abcdefghijklmnop"});Assert.That(t.GetField("sessionId").GetValue(v),Is.EqualTo("abc-123"));}
    [TestCase("pedestrian")][TestCase("violation")][TestCase("blind-access")]
    public void ActivationIsNotCompletion(string id){var t=T("AssessmentRun");var run=Activator.CreateInstance(t,new object[]{id});if(id=="blind-access"){t.GetMethod("ObserveApproach").Invoke(run,new object[]{0d,0d,3d});t.GetMethod("ObserveApproach").Invoke(run,new object[]{1.5d,0d,3d});}t.GetMethod("Activate").Invoke(run,new object[]{3d,5d});Assert.That(t.GetProperty("Status").GetValue(run),Is.EqualTo("ACTIVE"));}
    [Test] public void BlindAccessRequiresStopBeforeEmergence()
    {
        var t=T("AssessmentRun");var r=Activator.CreateInstance(t,new object[]{"blind-access"});t.GetMethod("Activate").Invoke(r,new object[]{0d,5d});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("FAILED"));
        r=Activator.CreateInstance(t,new object[]{"blind-access"});t.GetMethod("ObserveApproach").Invoke(r,new object[]{0d,0d,3d});t.GetMethod("ObserveApproach").Invoke(r,new object[]{1.1d,0d,3d});t.GetMethod("Activate").Invoke(r,new object[]{2d,5d});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("ACTIVE"));
    }
    [Test] public void SignalRequiresNearLineStopThenGreenCrossing()
    {
        var t=T("AssessmentRun");var r=Activator.CreateInstance(t,new object[]{"violation"});t.GetMethod("Activate").Invoke(r,new object[]{0d,0d});var sample=t.GetMethod("Sample");sample.Invoke(r,new object[]{0d,0d,true,18d,false,false});sample.Invoke(r,new object[]{2d,0d,true,18d,false,false});sample.Invoke(r,new object[]{3d,5d,false,-1d,true,true});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("FAILED"));
        r=Activator.CreateInstance(t,new object[]{"violation"});t.GetMethod("Activate").Invoke(r,new object[]{0d,10d});sample.Invoke(r,new object[]{0.5d,0d,true,3d,false,false});sample.Invoke(r,new object[]{2d,0d,true,3d,false,false});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("ACTIVE"));sample.Invoke(r,new object[]{3d,5d,false,-1d,true,true});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("COMPLETED"));
    }
    [Test] public void PedestrianRecordsMeasuredBrakeThenHeldStop()
    {
        var t=T("AssessmentRun");var r=Activator.CreateInstance(t,new object[]{"pedestrian"});t.GetMethod("Activate").Invoke(r,new object[]{0d,20d});var sample=t.GetMethod("Sample");sample.Invoke(r,new object[]{0.5d,15d,true,5d,false,false});sample.Invoke(r,new object[]{1d,0d,true,3d,false,false});sample.Invoke(r,new object[]{2.1d,0d,true,3d,false,false});Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("COMPLETED"));Assert.That(t.GetProperty("ReactionMilliseconds").GetValue(r),Is.EqualTo(500d));t.GetMethod("Cancel").Invoke(r,null);Assert.That(t.GetProperty("Status").GetValue(r),Is.EqualTo("COMPLETED"));
    }
    [Test] public void RegistryRejectsArbitraryScene(){Assert.Throws<TargetInvocationException>(()=>Activator.CreateInstance(T("AssessmentRun"),new object[]{"DrivingScene"}));}
    [Test] public void DpapiRoundTripDoesNotStorePlainCredential(){var m=T("SessionClient").GetMethod("Protect",BindingFlags.Static|BindingFlags.NonPublic);byte[] input=System.Text.Encoding.UTF8.GetBytes("test-only-ephemeral-credential");var encrypted=(byte[])m.Invoke(null,new object[]{input,false});Assert.That(encrypted,Is.Not.EqualTo(input));Assert.That((byte[])m.Invoke(null,new object[]{encrypted,true}),Is.EqualTo(input));}
    [Test] public void ResultIncludesNullReactionAndNoClientScore(){var t=T("ResultPayload");var r=Activator.CreateInstance(t);t.GetField("submissionId").SetValue(r,"test");var json=(string)t.GetMethod("Json").Invoke(r,null);Assert.That(json,Does.Contain("\"reactionTime\":null"));Assert.That(json,Does.Contain("\"resultVersion\":1"));Assert.That(json,Does.Not.Contain("score"));}
    [Test] public void ResultDetailsMatchesBackendObjectContract()
    {
        var t=T("ResultPayload");var r=Activator.CreateInstance(t);t.GetField("resultDetails").SetValue(r,"passed hazard before stop");
        var json=(string)t.GetMethod("Json").Invoke(r,null);
        Assert.That(json,Does.Contain("\"resultDetails\":{\"reason\":\"passed hazard before stop\"}"));
    }
    [Test] public void ApproachLaneHasGroundAndSignalVisuals()
    {
        EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity");
        var ground=GameObject.Find("Compact ground 64 x 128m");Assert.That(ground,Is.Not.Null,"Existing compact ground is inactive; origin triggers are not driveable");
        var junction=GameObject.Find("02 Signal Junction");Assert.That(junction,Is.Not.Null,"Existing signal visuals inactive");
    }
    [Test] public void SceneHasOneActiveVehicleAndThreeEnabledZones()
    {
        EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity");
        var car=Type.GetType("RoadSense.Training.RoadCarController, Assembly-CSharp",true);
        Assert.That(UnityEngine.Object.FindObjectsByType(car,FindObjectsSortMode.None).Length,Is.EqualTo(1));
        var zones=UnityEngine.Object.FindObjectsByType(Type.GetType("RoadSense.Training.TrainingZone, Assembly-CSharp",true),FindObjectsSortMode.None);
        Assert.That(zones.Length,Is.EqualTo(3));foreach(Behaviour z in zones){Assert.That(z.enabled,Is.True);Assert.That(z.GetComponent<Collider>().enabled,Is.True);}
        var legacy=UnityEngine.Object.FindObjectsByType(Type.GetType("RoadSense.Training.TrainingDriver, Assembly-CSharp",true),FindObjectsSortMode.None);
        foreach(Behaviour driver in legacy)Assert.That(driver.enabled,Is.False);
    }
}
