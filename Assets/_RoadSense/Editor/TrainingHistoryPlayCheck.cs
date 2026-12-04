#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TrainingHistoryPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/TrainingHistory/unity-play-validation.json";
    const string Prefix = "TrainingHistoryPlayCheck.";
    [Serializable] sealed class Report
    {
        public string status = "pending", startedUtc, finishedUtc, scenarioResult = "", reporterStatus = "", lastServerMessage = "";
        public bool passed, connected, passResult, saved, duplicateFinishIgnored, unavailableScoreOmitted, cleanupVerified;
        public int pendingCount = -1, connectionAttempts;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), stateEvents = new List<string>();
    }
    static Report report;
    static ReverseParkingScenario scenario;
    static TrainingResultReporter reporter;
    static Task<bool> connection;
    static int phase;
    static double deadline;
    static float phaseStarted;
    static bool initialized, writing;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static TrainingHistoryPlayCheck()
    {
        EditorApplication.playModeStateChanged += Mode;
        EditorApplication.update += Tick;
        Application.logMessageReceived += Log;
        if (Pending)
        {
            try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); } catch { }
            report ??= new Report(); deadline = EditorApplication.timeSinceStartup + 75;
        }
    }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending) throw new InvalidOperationException("Idle Edit mode required");
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (scene.isDirty) throw new InvalidOperationException("Open the saved driving scene without unsaved changes");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o") }; initialized = false; phase = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        SessionState.SetBool(Prefix + "pending", true); deadline = EditorApplication.timeSinceStartup + 75; Persist();
        EditorApplication.isPlaying = true;
    }
    static void Mode(PlayModeStateChange state)
    {
        if (!Pending) return;
        report.stateEvents.Add(state + "/" + report.status);
        if (state == PlayModeStateChange.ExitingPlayMode && report.status == "running") { report.status = "cleaning"; Persist(); }
        else if (state == PlayModeStateChange.EnteredEditMode && report.status == "cleaning") Cleanup();
    }
    static void Tick()
    {
        if (!Pending || report == null) return;
        if (report.status == "cleaning" && !EditorApplication.isPlayingOrWillChangePlaymode) { Cleanup(); return; }
        if (EditorApplication.timeSinceStartup > deadline) { Fail("watchdog"); Finish(); return; }
        if (!EditorApplication.isPlaying || (report.status != "running" && report.status != "pending")) return;
        try
        {
            if (!initialized) { Initialize(); return; }
            float elapsed = Time.time - phaseStarted;
            switch (phase)
            {
                case 0:
                    if (connection == null || !connection.IsCompleted) { if (elapsed > 20) { Fail("connection timeout"); Finish(); } return; }
                    report.connected = connection.Status == TaskStatus.RanToCompletion && connection.Result;
                    report.connectionAttempts = reporter.ConnectionAttempts; report.lastServerMessage = reporter.LastServerMessage;
                    Require(report.connected, "Unity WebSocket authentication failed: " + reporter.Status);
                    if (!report.connected) { Finish(); return; }
                    scenario.TestPass(); phaseStarted = Time.time; phase = 1; break;
                case 1:
                    report.pendingCount = reporter.PendingCount; report.reporterStatus = reporter.Status;
                    if (reporter.PendingCount > 0 || reporter.Status != "History saved") { if (elapsed > 20) { Fail("save timeout: " + reporter.Status); Finish(); } return; }
                    report.saved = true; report.scenarioResult = scenario.resultText.text;
                    report.passResult = scenario.Passed && scenario.CurrentPhase == ReverseParkingScenario.Phase.Result && report.scenarioResult.Contains("PASS");
                    Require(report.passResult, "genuine Reverse Parking PASS was not reported");
                    int before = reporter.PendingCount; scenario.TestPass();
                    report.duplicateFinishIgnored = reporter.PendingCount == before;
                    Require(report.duplicateFinishIgnored, "terminal completion fired more than once");
                    Finish(); break;
            }
        }
        catch (Exception error) { Fail(error.Message); Finish(); }
    }
    static void Initialize()
    {
        initialized = true; report.status = "running";
        reporter = TrainingResultReporter.EnsureInstance();
        scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include);
        if (!scenario) { Fail("Reverse Parking manager missing"); Finish(); return; }
        var probe = TrainingResultData.Capture("Serialization Probe", "PASS", 1.25f).ToJson();
        report.unavailableScoreOmitted = !probe.Contains("\"score\"") && !probe.Contains("\"rulesScore\"") && probe.Contains("\"duration\":1.25");
        Require(report.unavailableScoreOmitted, "unavailable score was fabricated or JSON invalid: " + probe);
        scenario.gameObject.SetActive(true); scenario.StartScenario();
        string code = File.ReadAllText("Logs/TrainingHistory/e2e-link-code.txt").Trim();
        connection = reporter.Connect("ws://127.0.0.1:8086/ws", code); phaseStarted = Time.time; Persist();
    }
    static void Require(bool condition, string message) { if (!condition) Fail(message); }
    static void Fail(string message) { if (!report.failures.Contains(message)) report.failures.Add(message); }
    static void Finish() { report.status = "cleaning"; Persist(); if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false; }
    static void Cleanup()
    {
        if (!Pending || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty;
        Require(report.cleanupVerified, "clean scene restoration");
        report.passed = report.cleanupVerified && report.connected && report.passResult && report.saved && report.duplicateFinishIgnored && report.unavailableScoreOmitted && report.failures.Count == 0 && report.runtimeErrors.Count == 0;
        report.status = report.passed ? "passed" : "failed"; report.finishedUtc = DateTime.UtcNow.ToString("o");
        SessionState.SetBool(Prefix + "pending", false); Persist();
    }
    static void Log(string message, string stack, LogType type)
    {
        if (!Pending || report == null || writing || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
        string value = type + ": " + message + "\n" + stack; if (!report.runtimeErrors.Contains(value)) report.runtimeErrors.Add(value);
    }
    static void Persist()
    {
        if (report == null) return; writing = true;
        try { string json = JsonUtility.ToJson(report, true); SessionState.SetString(Prefix + "report", json); File.WriteAllText(Output, json); }
        finally { writing = false; }
    }
}
#endif
