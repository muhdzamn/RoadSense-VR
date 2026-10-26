#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WebGLReleaseBuild
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    public static void BuildBaseline() => Build("Builds/WebGL-Baseline", 32, WebGLExceptionSupport.FullWithStacktrace, "baseline", false);
    public static void BuildOptimized() => Build("Builds/WebGL-Optimized", 512, WebGLExceptionSupport.FullWithStacktrace, "optimized", true);
    public static void BuildRelease() => Build("Builds/WebGL", 512, WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly, "release", true);

    static void Build(string outputPath, int initialMemoryMB, WebGLExceptionSupport exceptions, string label, bool staticBatching)
    {
        if (!File.Exists(ScenePath)) throw new FileNotFoundException("Driving scene missing", ScenePath);
        if (!File.Exists("Assets/WebGLTemplates/RoadSense/index.html")) throw new FileNotFoundException("RoadSense WebGL template missing");
        if (Directory.Exists(outputPath)) Directory.Delete(outputPath, true);
        Directory.CreateDirectory(outputPath);
        Directory.CreateDirectory("Logs/WebGLRelease");
        string settingsPath = "ProjectSettings/ProjectSettings.asset";
        string settingsYaml = File.ReadAllText(settingsPath);
        const string batchingPrefix = "  - m_BuildTarget: WebGL\n    m_StaticBatching: ";
        int batchingIndex = settingsYaml.IndexOf(batchingPrefix, StringComparison.Ordinal);
        if (batchingIndex < 0) throw new InvalidOperationException("WebGL batching settings block not found");
        int batchingValueIndex = batchingIndex + batchingPrefix.Length;
        settingsYaml = settingsYaml.Remove(batchingValueIndex, 1).Insert(batchingValueIndex, staticBatching ? "1" : "0");
        File.WriteAllText(settingsPath, settingsYaml);
        PlayerSettings.WebGL.template = "PROJECT:RoadSense";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.showDiagnostics = false;
        PlayerSettings.WebGL.debugSymbols = false;
        PlayerSettings.WebGL.initialMemorySize = initialMemoryMB;
        PlayerSettings.WebGL.maximumMemorySize = 2048;
        PlayerSettings.WebGL.exceptionSupport = exceptions;
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        EditorUserBuildSettings.development = false;
        EditorUserBuildSettings.allowDebugging = false;
        EditorUserBuildSettings.connectProfiler = false;
        EditorUserBuildSettings.buildWithDeepProfilingSupport = false;
        var scenes = EditorBuildSettings.scenes.ToList();
        foreach (var scene in scenes) scene.enabled = scene.path == ScenePath;
        EditorBuildSettings.scenes = scenes.ToArray();
        int batchedCityObjects = 0;
        if (staticBatching)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var city = GameObject.Find("SunshineKeys_City");
            if (!city) throw new InvalidOperationException("SunshineKeys_City root missing");
            foreach (var transform in city.GetComponentsInChildren<Transform>(true))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(transform.gameObject);
                GameObjectUtility.SetStaticEditorFlags(transform.gameObject, flags | StaticEditorFlags.BatchingStatic);
                batchedCityObjects++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save WebGL static city pass");
        }
        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        var json = "{\n" +
            "  \"label\": " + Quote(label) + ",\n" +
            "  \"result\": " + Quote(summary.result.ToString()) + ",\n" +
            "  \"outputPath\": " + Quote(outputPath) + ",\n" +
            "  \"unityVersion\": " + Quote(Application.unityVersion) + ",\n" +
            "  \"scene\": " + Quote(ScenePath) + ",\n" +
            "  \"totalSizeBytes\": " + summary.totalSize + ",\n" +
            "  \"totalTimeSeconds\": " + summary.totalTime.TotalSeconds + ",\n" +
            "  \"totalErrors\": " + summary.totalErrors + ",\n" +
            "  \"totalWarnings\": " + summary.totalWarnings + ",\n" +
            "  \"development\": false,\n" +
            "  \"debugging\": false,\n" +
            "  \"compression\": \"Brotli\",\n" +
            "  \"decompressionFallback\": true,\n" +
            "  \"staticBatching\": " + (staticBatching ? "true" : "false") + ",\n" +
            "  \"batchedCityObjects\": " + batchedCityObjects + ",\n" +
            "  \"initialMemoryMB\": " + initialMemoryMB + ",\n" +
            "  \"maximumMemoryMB\": 2048\n" +
            "}";
        File.WriteAllText("Logs/WebGLRelease/build-" + label + "-report.json", json);
        if (summary.result != BuildResult.Succeeded) throw new InvalidOperationException("WebGL build failed: " + summary.result + "; see log");
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }
    static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
#endif
