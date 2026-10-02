using UnityEditor;
using UnityEditor.Build.Reporting;
using System;
public static class RoadSenseWindowsBuild
{
    public static void Build()
    {
        PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity"},
            locationPathName="C:/Users/zamqt/RoadSenseIntegrationBuild/RoadSenseVR.exe",
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
        });
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("RoadSense Windows build failed");
        UnityEngine.Debug.Log("RoadSense Windows development build succeeded");
    }
}
