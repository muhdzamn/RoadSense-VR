#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using RoadSense.Scenarios;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Focused runtime regression for the scenario-selection flow. It drives the actual uGUI
/// Button callbacks and never edits or saves the scene.
/// </summary>
[InitializeOnLoad]
public static class DrivingScenarioPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/DrivingScenario/scenario-play-validation.json";
    const string Prefix = "DrivingScenarioPlayCheck.";

    [Serializable]
    sealed class Report
    {
        public string status = "pending";
        public string scene = ScenePath;
        public string startedUtc;
        public string finishedUtc;
        public bool passed;
        public bool cleanupVerified;
        public List<string> failures = new List<string>();
        public List<string> runtimeErrors = new List<string>();
        public bool initialSelectionVerified;
        public bool emergencyBrakingEntryVerified;
        public bool freePlayVerified;
        public bool settingsPausedVerified;
        public bool resumeVerified;
        public bool exitToSelectionVerified;
        public bool vehiclePositionPreserved;
    }

    static Report report;
    static double enteredAt;
    static bool writing;
    static bool completed;

    static DrivingScenarioPlayCheck()
    {
        EditorApplication.playModeStateChanged += PlayState;
        EditorApplication.update += Tick;
        Application.logMessageReceived += Log;
        if (!SessionState.GetBool(Prefix + "pending", false)) return;
        try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); }
        catch { report = null; }
        report ??= new Report();
    }

    [MenuItem("Tools/RoadSense/Run Driving Scenario Play Check")]
    public static void Run()
    {
        if (SessionState.GetBool(Prefix + "pending", false)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Prefix + "pending", false))
            throw new InvalidOperationException("Scenario play check requires idle Edit mode");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty)
            throw new InvalidOperationException("Open saved latestscene alone before the scenario play check");

        report = new Report { startedUtc = DateTime.UtcNow.ToString("o"), status = "pending" };
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        SessionState.SetBool(Prefix + "pending", true);
        Persist();
        EditorApplication.isPlaying = true;
    }

    static void PlayState(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Prefix + "pending", false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            enteredAt = EditorApplication.timeSinceStartup;
            report.status = "running";
            Persist();
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            report.status = "cleaning";
            Persist();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            Cleanup();
        }
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Prefix + "pending", false) || report == null) return;
        if (!EditorApplication.isPlaying || report.status != "running") return;
        if (EditorApplication.timeSinceStartup - enteredAt < 1.0) return;

        try
        {
            RunAssertions();
            Finish();
        }
        catch (Exception e)
        {
            AddFailure(e.ToString());
            Finish();
        }
    }

    static void RunAssertions()
    {
        var sceneObjects = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        var existingObjects = sceneObjects.Where(t=>t.root.name!="Scenario Selection System" && t.root.name!="EventSystem").Select(t=>t.gameObject).ToArray();
        var manager = UnityEngine.Object.FindFirstObjectByType<ScenarioSelectionSystem>();
        Require(UnityEngine.Object.FindObjectsByType<ScenarioSelectionSystem>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"Duplicate scenario managers");
        Require(UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"Duplicate Porsche/controller");
        Require(UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"Duplicate cameras");
        Require(UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"Duplicate canvases");
        Require(UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length==1,"Duplicate EventSystems");
        Require(manager != null, "ScenarioSelectionSystem did not bootstrap in latestscene");
        if (!manager) return;

        var selection = FindObject("Scenario Selection Menu");
        var settingsPanel = FindObject("Settings Panel");
        var settingsButton = FindButton("Settings Button");
        var pedestrian = FindButton("Pedestrian Crossing Button");
        var emergency = FindButton("Emergency Braking Button");
        var freePlay = FindButton("Free Play Button");
        var resume = FindButton("Resume Button");
        var exit = FindButton("Exit Free Play / Change Scenario Button");
        var vehicle = UnityEngine.Object.FindFirstObjectByType<BeginnerPorsche>(FindObjectsInactive.Include);

        Require(selection != null && selection.activeSelf, "Scenario Selection Menu is not visible at startup");
        Require(settingsPanel != null && !settingsPanel.activeSelf, "Settings Panel is visible before Free Play");
        Require(settingsButton != null && !settingsButton.gameObject.activeSelf, "Settings button is visible before Free Play");
        Require(pedestrian != null && !pedestrian.interactable, "Pedestrian Crossing is not disabled");
        Require(emergency != null && emergency.interactable, "Emergency Braking is missing or disabled");
        Require(freePlay != null && freePlay.interactable, "Free Play button is missing or disabled");
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection, "Initial scenario state is incorrect");
        Require(Mathf.Abs(Time.timeScale) < .001f, "Gameplay is not paused at scenario selection");
        report.initialSelectionVerified = selection != null && selection.activeSelf &&
            pedestrian != null && !pedestrian.interactable && emergency != null && emergency.interactable &&
            freePlay != null && freePlay.interactable && manager.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection &&
            Mathf.Abs(Time.timeScale) < .001f;

        Require(emergency != null, "Cannot exercise Emergency Braking without its button");
        if (!emergency) return;
        emergency.onClick.Invoke();
        var brakingScenario = UnityEngine.Object.FindFirstObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.EmergencyBraking, "Emergency Braking callback did not enter EmergencyBraking state");
        Require(selection != null && !selection.activeSelf, "Scenario Selection Menu remained visible in Emergency Braking");
        Require(brakingScenario != null && brakingScenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following, "Emergency Braking scenario did not start its following phase");
        Require(brakingScenario != null && Mathf.Abs(brakingScenario.InitialSpeedKmh) < .001f, "Emergency Braking recorded speed before the braking event");
        report.emergencyBrakingEntryVerified = manager.State == ScenarioSelectionSystem.ScenarioState.EmergencyBraking && selection != null && !selection.activeSelf && brakingScenario != null && brakingScenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following;
        if (brakingScenario) brakingScenario.ResetScenario();
        manager.SendMessage("EnterScenarioSelection", SendMessageOptions.RequireReceiver);

        Require(freePlay != null, "Cannot exercise Free Play without its button");
        if (!freePlay) return;
        freePlay.onClick.Invoke();
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.FreePlay, "Free Play callback did not enter FreePlay state");
        Require(selection != null && !selection.activeSelf, "Scenario Selection Menu remained visible in Free Play");
        Require(settingsButton != null && settingsButton.gameObject.activeSelf, "Settings button did not appear in Free Play");
        Require(Mathf.Abs(Time.timeScale - 1f) < .001f, "Free Play did not resume time");
        Require(vehicle != null && vehicle.enabled, "Existing Porsche vehicle was not enabled for Free Play");
        report.freePlayVerified = manager.State == ScenarioSelectionSystem.ScenarioState.FreePlay &&
            selection != null && !selection.activeSelf && settingsButton != null && settingsButton.gameObject.activeSelf &&
            Mathf.Abs(Time.timeScale - 1f) < .001f && vehicle != null && vehicle.enabled;

        var positionBeforePause = vehicle != null ? vehicle.transform.position : Vector3.zero;
        Require(settingsButton != null, "Settings button is missing");
        if (!settingsButton) return;
        settingsButton.onClick.Invoke();
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.Settings, "Settings callback did not enter Settings state");
        Require(settingsPanel != null && settingsPanel.activeSelf, "Settings Panel did not open");
        Require(settingsButton != null && !settingsButton.gameObject.activeSelf, "Settings button remained visible behind Settings Panel");
        Require(Mathf.Abs(Time.timeScale) < .001f, "Settings did not pause gameplay");
        report.settingsPausedVerified = manager.State == ScenarioSelectionSystem.ScenarioState.Settings &&
            settingsPanel != null && settingsPanel.activeSelf && settingsButton != null && !settingsButton.gameObject.activeSelf &&
            Mathf.Abs(Time.timeScale) < .001f;

        Require(resume != null, "Resume button is missing");
        if (!resume) return;
        resume.onClick.Invoke();
        var positionAfterResume = vehicle != null ? vehicle.transform.position : Vector3.zero;
        report.vehiclePositionPreserved = vehicle != null && Vector3.Distance(positionBeforePause, positionAfterResume) < .01f;
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.FreePlay, "Resume callback did not return to FreePlay");
        Require(settingsPanel != null && !settingsPanel.activeSelf, "Settings Panel remained visible after Resume");
        Require(settingsButton != null && settingsButton.gameObject.activeSelf, "Settings button did not return after Resume");
        Require(Mathf.Abs(Time.timeScale - 1f) < .001f, "Resume did not restore time");
        Require(report.vehiclePositionPreserved, "Resume changed the vehicle position");
        report.resumeVerified = manager.State == ScenarioSelectionSystem.ScenarioState.FreePlay &&
            settingsPanel != null && !settingsPanel.activeSelf && settingsButton != null && settingsButton.gameObject.activeSelf &&
            Mathf.Abs(Time.timeScale - 1f) < .001f && report.vehiclePositionPreserved;

        settingsButton.onClick.Invoke();
        Require(exit != null, "Exit Free Play / Change Scenario button is missing");
        if (!exit) return;
        exit.onClick.Invoke();
        Require(existingObjects.All(g=>g && g.scene==SceneManager.GetActiveScene()),"Exit destroyed or recreated original scene objects");
        freePlay.onClick.Invoke();
        Require(vehicle.enabled && Time.timeScale==1f,"Second Free Play entry failed");
        settingsButton.onClick.Invoke();exit.onClick.Invoke();
        Require(existingObjects.All(g=>g),"Repeated flow lost original scene objects");
        var settingsRect=settingsButton.GetComponent<RectTransform>();
        Require(settingsRect.anchorMin==Vector2.one && settingsRect.anchorMax==Vector2.one,"Settings not anchored top-right");
        Require(manager.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection, "Exit callback did not return to Scenario Selection");
        Require(selection != null && selection.activeSelf, "Scenario Selection Menu did not return after Exit");
        Require(settingsPanel != null && !settingsPanel.activeSelf, "Settings Panel remained visible after Exit");
        Require(settingsButton != null && !settingsButton.gameObject.activeSelf, "Settings button remained visible after Exit");
        Require(Mathf.Abs(Time.timeScale) < .001f, "Exit returned to selection without pausing gameplay");
        report.exitToSelectionVerified = manager.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection &&
            selection != null && selection.activeSelf && settingsPanel != null && !settingsPanel.activeSelf &&
            settingsButton != null && !settingsButton.gameObject.activeSelf && Mathf.Abs(Time.timeScale) < .001f;
    }

    static Button FindButton(string name)
    {
        return Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.gameObject.name == name);
    }

    static GameObject FindObject(string name)
    {
        return Resources.FindObjectsOfTypeAll<GameObject>().FirstOrDefault(g => g && g.scene.IsValid() && g.name == name);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) AddFailure(message);
    }

    static void AddFailure(string message)
    {
        if (report != null && !report.failures.Contains(message)) report.failures.Add(message);
    }

    static void Log(string message, string stack, LogType type)
    {
        if (!SessionState.GetBool(Prefix + "pending", false) || report == null || writing) return;
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        var error = type + ": " + message + "\n" + stack;
        if (!report.runtimeErrors.Contains(error)) report.runtimeErrors.Add(error);
    }

    static void Finish()
    {
        report.status = "cleaning";
        Persist();
        EditorApplication.isPlaying = false;
    }

    static void Cleanup()
    {
        if (!SessionState.GetBool(Prefix + "pending", false) || report == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        try
        {
            var scene = SceneManager.GetActiveScene();
            report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty;
            if (!report.cleanupVerified) AddFailure("Cleanup did not restore saved latestscene and normal time scale");
        }
        catch (Exception e) { AddFailure("Cleanup: " + e); }
        finally
        {
            report.passed = report.cleanupVerified && report.failures.Count == 0 && report.runtimeErrors.Count == 0;
            report.status = report.passed ? "passed" : "failed";
            report.finishedUtc = DateTime.UtcNow.ToString("o");
            SessionState.SetBool(Prefix + "pending", false);
            Persist();
        }
    }

    static void Persist()
    {
        if (report == null) return;
        writing = true;
        try
        {
            var json = JsonUtility.ToJson(report, true);
            SessionState.SetString(Prefix + "report", json);
            File.WriteAllText(Output, json);
        }
        finally { writing = false; }
    }
}
#endif
