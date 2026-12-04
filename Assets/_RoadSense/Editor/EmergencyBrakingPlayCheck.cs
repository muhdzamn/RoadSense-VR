#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class EmergencyBrakingPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/EmergencyBraking/play-validation.json";
    const string Prefix = "EmergencyBrakingPlayCheck.";
    [Serializable] sealed class Report
    {
        public string status = "pending", scene = ScenePath, startedUtc, finishedUtc;
        public bool passed, cleanupVerified, entryVerified, playerControlPreserved, spawnSettled, startupFallbackUsed;
        public bool followingVerified, brakingVerified, leadStopped, brakeLightsVerified;
        public bool reactionMeasured, stoppingDistanceMeasured, safePassVerified, passUiVerified;
        public bool resetVerified, collisionFailVerified, failUiVerified, replayVerified, inputRestored = true;
        public bool brakeLightsOffBeforeEvent, brakeLightsStayOnStopped, targetPassVerified, outsideTargetFailVerified, noStopFailVerified, navigationVerified, zoneCaptureWritten;
        public string outsideResult = "", noStopResult = "";
        public float noStopSpeed;
        public int groundedWheels, runtimeScenarioCount, inputQueueCallbacks, testPhase;
        public bool wKeyPressed;
        public float driveOutput, motorTorque;
        public string requestedKeys = "", failResultText = "";
        public Vector3 failPlayerPosition, failLeadPosition;
        public float initialSpeedKmh, leadSpeedAtBrakeKmh, leadStopSeconds, reactionTime;
        public float brakingResponseSpeedKmh, stoppingDistance, measuredStoppingDistance, finalGap;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), stateEvents = new List<string>();
    }
    static Report report;
    static EmergencyBrakingScenario scenario;
    static ScenarioSelectionSystem menu;
    static BeginnerPorsche player;
    static int phase;
    static float phaseStart, eventStart, lastEventStart;
    static double deadline;
    static bool writing, initialized, startupFallback;
    static Vector3 eventPlayerPosition;
    static Keyboard keyboard, previousKeyboard;
    static InputSettings originalSettings, testSettings;
    static Key[] keys = Array.Empty<Key>();
    static HideFlags originalSettingsFlags;
    static bool originalRunInBackground, inputConfigured;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static EmergencyBrakingPlayCheck()
    {
        EditorApplication.playModeStateChanged += PlayState;
        EditorApplication.update += Tick;
        Application.logMessageReceived += Log;
        if (Pending)
        {
            try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); } catch { report = null; }
            report ??= new Report(); deadline = EditorApplication.timeSinceStartup + 150;
        }
    }

    [MenuItem("RoadSense/Tests/Emergency Braking Natural Controls")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending) throw new InvalidOperationException("Emergency check requires idle Edit mode.");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Open saved Driving alone.");
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        if (SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Open saved Driving alone.");
        initialized = false; startupFallback = false; phase = 0; scenario = null; player = null;
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o") };
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        SessionState.SetBool(Prefix + "pending", true); deadline = EditorApplication.timeSinceStartup + 150;
        Persist(); EditorApplication.isPlaying = true;
    }

    static void PlayState(PlayModeStateChange state)
    {
        if (!Pending) return;
        report.stateEvents.Add(state + " status=" + report.status + " initialized=" + initialized);
        if (state == PlayModeStateChange.EnteredPlayMode) ConfigureInput();
        if (state == PlayModeStateChange.ExitingPlayMode && report.status == "running") { report.status = "cleaning"; Persist(); }
        else if (state == PlayModeStateChange.EnteredEditMode && report.status == "cleaning") Cleanup();
        else Persist();
    }

    static void Tick()
    {
        if (!Pending || report == null) return;
        if (report.status == "cleaning" && !EditorApplication.isPlayingOrWillChangePlaymode) { Cleanup(); return; }
        if (EditorApplication.timeSinceStartup > deadline) { Fail("150-second watchdog timeout in phase " + phase); Finish(); return; }
        if (!EditorApplication.isPlaying || report.status == "cleaning" || EditorApplication.isPaused) return;
        try
        {
            if (!initialized)
            {
                if (Time.unscaledTime < 1f) return;
                var scenarios = UnityEngine.Object.FindObjectsByType<EmergencyBrakingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                report.runtimeScenarioCount = scenarios.Length; scenario = scenarios.FirstOrDefault(); player = scenario ? scenario.player : null;
                Require(report.runtimeScenarioCount == 1 && scenario && player, "Runtime scenario/player missing.");
                if (report.failures.Count > 0) { Finish(); return; }
                menu = UnityEngine.Object.FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include);
                var emergency = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == "Emergency Braking Button");
                if (!emergency && menu && !startupFallback)
                {
                    startupFallback = report.startupFallbackUsed = true;
                    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    typeof(ScenarioSelectionSystem).GetField("initialized", flags).SetValue(menu, true);
                    typeof(ScenarioSelectionSystem).GetField("vehicle", flags).SetValue(menu, player);
                    typeof(ScenarioSelectionSystem).GetField("timeScaleBeforeMenu", flags).SetValue(menu, Time.timeScale);
                    menu.SendMessage("BuildInterface", SendMessageOptions.RequireReceiver);
                    menu.SendMessage("EnterScenarioSelection", SendMessageOptions.RequireReceiver);
                    emergency = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == "Emergency Braking Button");
                }
                if ((!emergency || !emergency.interactable) && Time.unscaledTime < 5f) return;
                int buttonCount = Resources.FindObjectsOfTypeAll<Button>().Count(b => b && b.gameObject.scene.IsValid());
                Require(emergency && emergency.interactable, "Emergency Braking menu button unavailable; menu=" + menu + " buttons=" + buttonCount + " timeScale=" + Time.timeScale);
                if (!emergency) { Finish(); return; }
                emergency.onClick.Invoke();
                report.status = "running"; initialized = true; phase = 0; phaseStart = Time.time;
                report.entryVerified = scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following && scenario.leadBody.gameObject.activeSelf;
                report.playerControlPreserved = player.enabled && !player.Body.isKinematic;
                Require(report.entryVerified, "Menu did not start Following with an active BMW.");
                Require(report.playerControlPreserved, "Existing Porsche control/dynamic body not preserved.");
                SetKeys(); Persist(); return;
            }

            float elapsed = Time.time - phaseStart;
            report.wKeyPressed = keyboard != null && keyboard.wKey.isPressed;
            report.driveOutput = player.Drive;
            report.motorTorque = player.wheels.Max(w => Mathf.Abs(w.motorTorque));
            report.requestedKeys = string.Join(",", keys);
            report.testPhase = phase;
            if (phase == 0)
            {
                if (elapsed < 1.5f) return;
                report.groundedWheels = player.wheels.Count(w => w && w.isGrounded);
                report.spawnSettled = report.groundedWheels >= 3 && player.SpeedKmh < 2f && Vector3.Distance(player.Body.position, scenario.playerStart.position) < 1f;
                Require(report.spawnSettled, "Porsche did not settle on the bridge spawn; wheels=" + report.groundedWheels + " speed=" + player.SpeedKmh + " offset=" + Vector3.Distance(player.Body.position, scenario.playerStart.position));
                if (!report.spawnSettled) { Finish(); return; }
                SetKeys(Key.W); phase = 1; phaseStart = Time.time;
            }
            else if (phase == 1)
            {
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following)
                {
                    report.brakeLightsOffBeforeEvent = !scenario.BrakeLightsActive && scenario.brakeLights.All(g => g && !g.activeSelf);
                    if (player.SpeedKmh >= 25f && scenario.LeadSpeedKmh >= 20f && scenario.FollowingDistance >= 12f && scenario.FollowingDistance <= 26f) report.followingVerified = true;
                    if (report.followingVerified && !report.zoneCaptureWritten) report.zoneCaptureWritten = CaptureZone();
                    if (elapsed > 30f) { Fail("PASS run did not reach braking; speed=" + player.SpeedKmh + " lead=" + scenario.LeadSpeedKmh + " gap=" + scenario.FollowingDistance + " playerPos=" + player.Body.position + " leadPos=" + scenario.leadBody.position + " grounded=" + player.wheels.Count(w => w && w.isGrounded) + " followElapsed=" + scenario.FollowElapsed); Finish(); }
                    return;
                }
                Require(scenario.CurrentPhase == EmergencyBrakingScenario.Phase.EmergencyBraking, "Unexpected phase before PASS braking.");
                Require(report.followingVerified, "Stable 40 km/h following was not observed.");
                Require(report.brakeLightsOffBeforeEvent, "BMW brake lights were ON before the emergency event.");
                eventStart = lastEventStart = Time.time; eventPlayerPosition = player.Body.position;
                report.initialSpeedKmh = scenario.InitialSpeedKmh; report.leadSpeedAtBrakeKmh = scenario.LeadSpeedKmh;
                report.brakingVerified = true; report.brakeLightsVerified = scenario.BrakeLightsActive && scenario.brakeLights.All(g => g && g.activeSelf);
                Require(report.brakeLightsVerified, "BMW brake lights did not activate.");
                phase = 2; phaseStart = Time.time; Persist(); return;
            }
            else if (phase == 2)
            {
                if (!scenario.PlayerReacted)
                {
                    float remaining = Vector3.Dot(scenario.brakingZone.position - player.Body.position, scenario.leadStart.forward);
                    float brakeDistance = 2f + Mathf.Max(0f, player.SpeedKmh - 42f) * 1.1f;
                    if (remaining <= brakeDistance) SetKeys(Key.Space); else if (player.SpeedKmh < 42f) SetKeys(Key.W); else SetKeys();
                }
                else SetKeys(Key.Space);
                if (scenario.LeadSpeedKmh <= 1f && !report.leadStopped) { report.leadStopped = true; report.leadStopSeconds = Time.time - eventStart; report.brakeLightsStayOnStopped = scenario.BrakeLightsActive && scenario.brakeLights.All(g => g && g.activeSelf); report.zoneCaptureWritten = CaptureZone(); }
                if (scenario.CurrentPhase != EmergencyBrakingScenario.Phase.Result)
                {
                    if (elapsed > 10f) { Fail("PASS run did not stop safely; speed=" + player.SpeedKmh + " gap=" + scenario.FollowingDistance + " collision=" + scenario.Collision); Finish(); }
                    return;
                }
                SetKeys();
                report.reactionTime = scenario.ReactionTime; report.brakingResponseSpeedKmh = scenario.BrakingResponseSpeedKmh;
                report.stoppingDistance = scenario.StoppingDistance; report.measuredStoppingDistance = Horizontal(eventPlayerPosition, player.Body.position); report.finalGap = scenario.FollowingDistance;
                report.reactionMeasured = scenario.PlayerReacted && report.reactionTime >= .05f && report.reactionTime <= 4f;
                report.stoppingDistanceMeasured = report.stoppingDistance > .5f && Mathf.Abs(report.stoppingDistance - report.measuredStoppingDistance) < .05f;
                report.safePassVerified = scenario.Passed && !scenario.Collision && scenario.TargetPositionCorrect && report.finalGap >= scenario.safeFollowingDistance;
                report.targetPassVerified = report.safePassVerified && scenario.InsideTargetCornerCount >= 3;
                report.passUiVerified = scenario.resultCanvas.gameObject.activeSelf && scenario.resultText.text.Contains("EMERGENCY BRAKING TEST") && scenario.resultText.text.Contains("SAFE STOP") && scenario.resultText.text.Contains("Target Zone: SUCCESS") && scenario.resultText.text.Contains("PASS");
                Require(report.leadStopped && report.leadStopSeconds < 2f, "BMW did not stop with realistic short deceleration.");
                Require(report.reactionMeasured, "Reaction time incorrect: " + report.reactionTime);
                Require(report.stoppingDistanceMeasured, "Stopping distance mismatch: " + report.stoppingDistance + " vs " + report.measuredStoppingDistance);
                Require(report.safePassVerified, "Natural safe stop did not PASS inside the target zone.");
                Require(report.targetPassVerified, "Final Porsche collider is not inside the red target zone.");
                Require(report.brakeLightsStayOnStopped, "BMW brake lights did not remain ON while stopped.");
                Require(report.passUiVerified, "PASS result UI incorrect.");
                ClickResultButton("TRY AGAIN (T) Button");
                report.resetVerified = scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following && !scenario.Collision && !scenario.Passed && !scenario.BrakeLightsActive && !scenario.resultCanvas.gameObject.activeSelf && player.enabled && player.Body.linearVelocity.magnitude < .05f && Vector3.Distance(player.Body.position, scenario.playerStart.position) < .05f && Vector3.Distance(scenario.leadBody.position, scenario.leadStart.position) < .05f;
                Require(report.resetVerified, "Retry did not fully reset the scenario.");
                ReleaseInput(); ConfigureInput();
                SetKeys(Key.W); phase = 6; phaseStart = Time.time;
            }
            else if (phase == 6)
            {
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following)
                {
                    report.brakeLightsOffBeforeEvent = !scenario.BrakeLightsActive && scenario.brakeLights.All(g => g && !g.activeSelf);
                    if (elapsed > 30f) { Fail("Outside-target run did not reach braking"); Finish(); } return;
                }
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.EmergencyBraking) { eventStart = Time.time; eventPlayerPosition = player.Body.position; phase = 7; phaseStart = Time.time; return; }
                Fail("Unexpected result before outside-target test"); Finish();
            }
            else if (phase == 7)
            {
                if (Time.time - eventStart >= .35f && !scenario.PlayerReacted) SetKeys(Key.Space);
                if (scenario.CurrentPhase != EmergencyBrakingScenario.Phase.Result)
                {
                    if (elapsed > 12f) { Fail("Outside-target run did not finish"); Finish(); } return;
                }
                SetKeys(); report.outsideResult = scenario.resultText.text;
                report.outsideTargetFailVerified = !scenario.Passed && !scenario.Collision && !scenario.TargetPositionCorrect && scenario.FailureReason == "OutsideTarget" && report.outsideResult.Contains("STOPPED OUTSIDE TARGET ZONE") && report.outsideResult.Contains("Target Zone: FAILED") && report.outsideResult.Contains("FAIL");
                Require(report.outsideTargetFailVerified, "Stopped outside target did not FAIL correctly: " + report.outsideResult);
                ClickResultButton("TRY AGAIN (T) Button");
                report.resetVerified &= scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following && !scenario.BrakeLightsActive && !scenario.TargetPositionCorrect && scenario.FailureReason == "";
                ReleaseInput(); ConfigureInput(); SetKeys(); phase = 5; phaseStart = Time.time;
            }
            else if (phase == 5)
            {
                if (elapsed < .3f) return;
                SetKeys(Key.W); phase = 3; phaseStart = Time.time;
            }
            else if (phase == 3)
            {
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following)
                {
                    if (elapsed > 30f) { Fail("FAIL run did not reach braking; speed=" + player.SpeedKmh + " lead=" + scenario.LeadSpeedKmh + " gap=" + scenario.FollowingDistance + " playerPos=" + player.Body.position + " leadPos=" + scenario.leadBody.position + " grounded=" + player.wheels.Count(w => w && w.isGrounded) + " followElapsed=" + scenario.FollowElapsed); Finish(); }
                    return;
                }
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.EmergencyBraking) { lastEventStart = Time.time; phase = 4; phaseStart = Time.time; return; }
                Fail("Unexpected result before FAIL collision."); Finish();
            }
            else if (phase == 4)
            {
                if (scenario.CurrentPhase != EmergencyBrakingScenario.Phase.Result)
                {
                    if (elapsed > 10f) { Fail("No-collision FAIL run did not collide; speed=" + player.SpeedKmh + " gap=" + scenario.FollowingDistance); Finish(); }
                    return;
                }
                SetKeys();
                report.failResultText = scenario.resultText.text; report.failPlayerPosition = player.Body.position; report.failLeadPosition = scenario.leadBody.position;
                report.collisionFailVerified = scenario.Collision && !scenario.Passed && !player.enabled && player.Body.linearVelocity.magnitude < .05f;
                report.failUiVerified = scenario.resultCanvas.gameObject.activeSelf && scenario.resultText.text.Contains("COLLISION DETECTED") && scenario.resultText.text.Contains("FAIL") && scenario.resultText.text.Contains("Collision: YES");
                report.replayVerified = report.resetVerified && report.collisionFailVerified;
                Require(report.collisionFailVerified, "Natural Porsche/BMW collision did not produce terminal FAIL.");
                Require(report.failUiVerified, "FAIL result UI incorrect.");
                ClickResultButton("TRY AGAIN (T) Button");
                report.resetVerified &= scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following && !scenario.Collision && !scenario.BrakeLightsActive && scenario.FailureReason == "";
                ReleaseInput(); ConfigureInput(); SetKeys(Key.W); phase = 8; phaseStart = Time.time;
            }
            else if (phase == 8)
            {
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.Following)
                {
                    SetKeys(Key.W);
                    report.brakeLightsOffBeforeEvent = !scenario.BrakeLightsActive && scenario.brakeLights.All(g => g && !g.activeSelf);
                    if (elapsed > 30f) { Fail("No-stop run did not reach braking"); Finish(); } return;
                }
                if (scenario.CurrentPhase == EmergencyBrakingScenario.Phase.EmergencyBraking)
                {
                    Require(TryParallelRoadPosition(scenario.leadBody.position, out Vector3 parallel), "No supported parallel road lane for no-stop test"); scenario.leadBody.position = parallel; scenario.leadBody.transform.position = parallel; Physics.SyncTransforms(); SetKeys(Key.W); lastEventStart = Time.time; phase = 9; phaseStart = Time.time; return;
                }
                Fail("No-stop run ended before the evaluation deadline"); Finish();
            }
            else if (phase == 9)
            {
                if (scenario.CurrentPhase != EmergencyBrakingScenario.Phase.Result)
                {
                    report.noStopSpeed = player.SpeedKmh;
                    if (player.SpeedKmh < 15f) SetKeys(Key.W); else SetKeys();
                    if (elapsed > 15f) { Fail("No-stop evaluation deadline did not trigger"); Finish(); } return;
                }
                SetKeys(); report.noStopResult = scenario.resultText.text;
                report.noStopFailVerified = !scenario.Passed && !scenario.Collision && scenario.FailureReason == "NoStop" && report.noStopSpeed > 1f && report.noStopResult.Contains("NO STOP BEFORE DEADLINE") && report.noStopResult.Contains("FAIL");
                Require(report.noStopFailVerified, "Moving past deadline did not produce NoStop FAIL: " + report.noStopResult + " speed=" + report.noStopSpeed);
                ClickResultButton("CHANGE SCENARIO Button");
                report.navigationVerified = menu && menu.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection;
                Require(report.navigationVerified, "Change Scenario navigation failed"); Finish();
            }
            Persist();
        }
        catch (Exception error) { Fail(error.ToString()); Finish(); }
    }

    static bool TryParallelRoadPosition(Vector3 current, out Vector3 parallel)
    {
        foreach (float offset in new[] { -3.2f, 3.2f, -4f, 4f, -5f, 5f })
        {
            var candidate = current + scenario.leadStart.right * offset;
            foreach (var hit in Physics.RaycastAll(candidate + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                if (hit.normal.y < .75f || !hit.collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City")) continue;
                var renderer = hit.collider.GetComponent<Renderer>() ?? hit.collider.GetComponentInChildren<Renderer>(); string texture = renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture ? renderer.sharedMaterial.mainTexture.name : "";
                if (!texture.StartsWith("FL_Road", StringComparison.OrdinalIgnoreCase)) continue;
                parallel = new Vector3(candidate.x, current.y, candidate.z); return true;
            }
        }
        parallel = current; return false;
    }
    static bool CaptureZone()
    {
        RenderTexture rt = null; Texture2D tex = null; var go = new GameObject("Emergency Red Zone Review", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave; var cam = go.GetComponent<Camera>();
        try
        {
            var zone = scenario.brakingZone; cam.transform.position = zone.position - scenario.leadStart.forward * 8f + Vector3.up * 4f; cam.transform.rotation = Quaternion.LookRotation(zone.position + scenario.leadStart.forward * 2f - cam.transform.position); cam.fieldOfView = 50f; cam.nearClipPlane = .05f;
            rt = new RenderTexture(1400, 900, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply(); File.WriteAllBytes("Logs/EmergencyBraking/red-zone-review.png", tex.EncodeToPNG()); return true;
        }
        catch (Exception error) { Fail("Zone capture failed: " + error.Message); return false; }
        finally { cam.targetTexture = null; RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    static void ConfigureInput()
    {
        if (inputConfigured) return;
        originalSettings = InputSystem.settings;
        originalSettingsFlags = originalSettings.hideFlags;
        originalRunInBackground = Application.runInBackground;
        previousKeyboard = Keyboard.current;
        testSettings = UnityEngine.Object.Instantiate(originalSettings);
        originalSettings.hideFlags = HideFlags.DontSave;
        InputSystem.settings = testSettings;
        testSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
        testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        Application.runInBackground = true;
        keyboard = InputSystem.AddDevice<Keyboard>("EmergencyBrakingPlayCheckKeyboard");
        keyboard.MakeCurrent();
        InputSystem.onBeforeUpdate += QueueInput;
        inputConfigured = true;
    }
    static void QueueInput()
    {
        if (keyboard == null || !keyboard.added || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        keyboard.MakeCurrent();
        report.inputQueueCallbacks++;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
    }
    static void ReleaseInput()
    {
        if (!inputConfigured) return;
        InputSystem.onBeforeUpdate -= QueueInput;
        keys = Array.Empty<Key>();
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        keyboard = null;
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (originalSettings)
        {
            InputSystem.settings = originalSettings;
            originalSettings.hideFlags = originalSettingsFlags;
        }
        Application.runInBackground = originalRunInBackground;
        if (testSettings) UnityEngine.Object.DestroyImmediate(testSettings);
        originalSettings = testSettings = null;
        report.inputRestored = InputSystem.settings != null && Application.runInBackground == originalRunInBackground && !InputSystem.devices.Any(d => d.name == "EmergencyBrakingPlayCheckKeyboard");
        inputConfigured = false;
    }
    static void SetKeys(params Key[] input) { keys = input ?? Array.Empty<Key>(); Debug.Log("Emergency test keys=" + string.Join(",", keys) + " phase=" + phase); }
    static void ClickResultButton(string name)
    {
        var button = scenario.resultCanvas.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == name);
        Require(button, "Result button missing: " + name); if (button) button.onClick.Invoke();
    }
    static float Horizontal(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    static void Require(bool condition, string message) { if (!condition) Fail(message); }
    static void Fail(string message) { if (report != null && !report.failures.Contains(message)) report.failures.Add(message); }
    static void Finish() { if (!EditorApplication.isPlayingOrWillChangePlaymode) return; SetKeys(); if (EditorApplication.isPlaying) ReleaseInput(); report.status = "cleaning"; Persist(); EditorApplication.isPlaying = false; }
    static void Cleanup()
    {
        if (!Pending || report == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        ReleaseInput();
        var scene = SceneManager.GetActiveScene(); report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty && report.inputRestored;
        Require(report.cleanupVerified, "Cleanup failed");
        report.passed = report.cleanupVerified && report.failures.Count == 0 && report.runtimeErrors.Count == 0 && report.entryVerified && report.playerControlPreserved && report.spawnSettled && report.followingVerified && report.brakingVerified && report.leadStopped && report.brakeLightsVerified && report.reactionMeasured && report.stoppingDistanceMeasured && report.safePassVerified && report.passUiVerified && report.resetVerified && report.collisionFailVerified && report.failUiVerified && report.replayVerified && report.brakeLightsOffBeforeEvent && report.brakeLightsStayOnStopped && report.targetPassVerified && report.outsideTargetFailVerified && report.noStopFailVerified && report.navigationVerified && report.zoneCaptureWritten;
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
        try { string json = JsonUtility.ToJson(report, true); SessionState.SetString(Prefix + "report", json); File.WriteAllText(Output, json); } finally { writing = false; }
    }
}
#endif
