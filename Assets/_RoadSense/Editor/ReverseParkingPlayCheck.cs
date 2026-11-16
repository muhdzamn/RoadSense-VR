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
public static class ReverseParkingPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Output = "Logs/ReverseParking/play-validation.json", Prefix = "ReverseParkingPlayCheck.";
    [Serializable] sealed class Report
    {
        public string status = "pending", startedUtc, finishedUtc;
        public bool passed, cleanupVerified, menuVerified, spawnVerified, greenCaptureWritten, naturalPassVerified, resetVerified;
        public bool angledPassVerified, slowPassVerified, outsideFailVerified, collisionFailVerified, dividerCollisionFailVerified, noManualGearPassVerified, replayVerified, changeScenarioVerified, freePlayVerified, inputRestored = true;
        public int groundedWheels, angledInsideCorners, phase;
        public float parkingTime, angledTime, slowTime, playerScale;
        public Vector3 target, spawn;
        public string outsideResult = "", collisionResult = "", dividerResult = "", naturalResult = "";
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), stateEvents = new List<string>();
    }
    static Report report;
    static ReverseParkingScenario scenario;
    static BeginnerPorsche player;
    static ScenarioSelectionSystem menu;
    static int phase;
    static float phaseStart;
    static double deadline;
    static bool initialized, startupFallback, writing, inputConfigured;
    static Vector3 approach, collisionPoint, outsidePoint;
    static Keyboard keyboard, previousKeyboard;
    static InputSettings originalSettings, testSettings;
    static Key[] keys = Array.Empty<Key>();
    static HideFlags originalFlags;
    static bool originalBackground;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static ReverseParkingPlayCheck()
    {
        EditorApplication.playModeStateChanged += Mode; EditorApplication.update += Tick; Application.logMessageReceived += Log;
        if (Pending) { try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); } catch { } report ??= new Report(); deadline = EditorApplication.timeSinceStartup + 180; }
    }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending) throw new InvalidOperationException("Idle Edit mode required");
        var scene = SceneManager.GetActiveScene(); if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Open saved Driving alone");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o"), status = "pending" }; initialized = startupFallback = false;
        Directory.CreateDirectory(Path.GetDirectoryName(Output)); SessionState.SetBool(Prefix + "pending", true); deadline = EditorApplication.timeSinceStartup + 180; Persist(); EditorApplication.isPlaying = true;
    }
    static void Mode(PlayModeStateChange state)
    {
        if (!Pending) return;
        report.stateEvents.Add(state + "/" + report.status);
        if (state == PlayModeStateChange.EnteredPlayMode) ConfigureInput();
        if (state == PlayModeStateChange.ExitingPlayMode && report.status == "running") { report.status = "cleaning"; Persist(); }
        else if (state == PlayModeStateChange.EnteredEditMode && report.status == "cleaning") Cleanup(); else Persist();
    }
    static void Tick()
    {
        if (!Pending || report == null) return;
        if (report.status == "cleaning" && !EditorApplication.isPlayingOrWillChangePlaymode) { Cleanup(); return; }
        if (EditorApplication.timeSinceStartup > deadline) { Fail("watchdog in phase " + phase); Finish(); return; }
        if (!EditorApplication.isPlaying || report.status != "running" && report.status != "pending" || EditorApplication.isPaused) return;
        try
        {
            if (!initialized) { InitializeRuntime(); return; }
            float elapsed = Time.time - phaseStart; report.phase = phase;
            switch (phase)
            {
                case 0:
                    if (elapsed < 1.5f) return;
                    report.groundedWheels = player.wheels.Count(w => w && w.isGrounded);
                    report.spawnVerified = report.groundedWheels >= 3 && player.enabled && !player.Body.isKinematic && Vector3.Distance(player.Body.position, scenario.spawnPoint.position) < .5f;
                    report.playerScale = player.transform.localScale.x; report.spawn = scenario.spawnPoint.position; report.target = scenario.targetParkingSpace.position;
                    Require(report.spawnVerified, "spawn/control/grounding"); CaptureGreen(); approach = scenario.targetParkingSpace.position + scenario.spawnPoint.forward * 1.1f; Next(1); break;
                case 1: if (DriveTo(approach, true, 2.5f, .28f, 18f)) { SetKeys(); Next(2); } break;
                case 2:
                    if (player.SpeedKmh < 1f) { SetKeys(); Next(3); }
                    else if (elapsed > 5f) { Fail("stop before reverse"); Finish(); } break;
                case 3:
                    if (elapsed < .15f) return; SetKeys(); Require(!player.ReverseGearSelected, "manual gear state should remain unused"); Next(4); break;
                case 4: if (DriveTo(scenario.targetParkingSpace.position, false, 1.5f, .27f, 18f)) { SetKeys(); Next(5); } break;
                case 5:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result) { if (elapsed > 5f) { Fail("natural pass timeout " + Diagnostics()); Finish(); } return; }
                    report.parkingTime = scenario.ElapsedSeconds; report.naturalResult = scenario.resultText.text;
                    report.naturalPassVerified = scenario.Passed && scenario.ParkingPositionCorrect && !scenario.ObstacleCollision && !scenario.BoundaryViolation && scenario.resultText.text.Contains("PASS");
                    report.noManualGearPassVerified = report.naturalPassVerified && !player.ReverseGearSelected;
                    Require(report.naturalPassVerified, "natural reverse parking did not PASS " + Diagnostics()); CaptureGreen("parked-result.png"); ClickButton("TRY AGAIN Button");
                    report.resetVerified = scenario.CurrentPhase == ReverseParkingScenario.Phase.Running && !scenario.Passed && !scenario.ObstacleCollision && !scenario.BoundaryViolation && scenario.ElapsedSeconds < .2f && player.enabled;
                    Require(report.resetVerified, "reset after PASS"); PlaceCar(scenario.targetParkingSpace.position + scenario.spawnPoint.forward * .35f, scenario.spawnPoint.rotation * Quaternion.Euler(0, 10, 0)); SetKeys(); Next(6); break;
                case 6: if (elapsed >= .15f) { SetKeys(Key.S); Next(7); } break;
                case 7: if (DriveReverseStraight(scenario.targetParkingSpace.position, .12f, 6f)) { SetKeys(); Next(8); } break;
                case 8:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result) { if (elapsed > 5f) { Fail("angled pass timeout " + Diagnostics()); Finish(); } return; }
                    report.angledTime = scenario.ElapsedSeconds; report.angledInsideCorners = scenario.InsideCornerCount;
                    report.angledPassVerified = scenario.Passed && report.angledInsideCorners >= 3 && !scenario.BoundaryViolation;
                    Require(report.angledPassVerified, "slightly angled safe parking did not PASS " + Diagnostics()); ClickButton("TRY AGAIN Button"); SetKeys(); Next(9); break;
                case 9:
                    if (elapsed < 6f) { if (scenario.CurrentPhase == ReverseParkingScenario.Phase.Result) { Fail("slow parking failed while waiting"); Finish(); } return; }
                    PlaceCar(scenario.targetParkingSpace.position + scenario.spawnPoint.forward * .35f, scenario.spawnPoint.rotation * Quaternion.Euler(0, -8, 0)); SetKeys(); Next(10); break;
                case 10: if (elapsed >= .15f) { SetKeys(Key.S); Next(11); } break;
                case 11: if (DriveReverseStraight(scenario.targetParkingSpace.position, .12f, 6f)) { SetKeys(); Next(12); } break;
                case 12:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result) { if (elapsed > 5f) { Fail("slow pass timeout " + Diagnostics()); Finish(); } return; }
                    report.slowTime = scenario.ElapsedSeconds; report.slowPassVerified = scenario.Passed && report.slowTime > 6f;
                    Require(report.slowPassVerified, "slow parking did not PASS without a time limit " + Diagnostics()); ClickButton("TRY AGAIN Button");
                    outsidePoint = scenario.targetParkingSpace.position + scenario.targetParkingSpace.right * (scenario.baySize.x * .9f);
                    PlaceCar(outsidePoint + scenario.spawnPoint.forward * .25f, scenario.spawnPoint.rotation); SetKeys(); Next(13); break;
                case 13: if (elapsed >= .15f) { SetKeys(Key.S); Next(14); } break;
                case 14: if (DriveReverseStraight(outsidePoint, .12f, 6f)) { SetKeys(); Next(15); } break;
                case 15:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result) { if (elapsed > 5f) { Fail("outside-target FAIL timeout " + Diagnostics()); Finish(); } return; }
                    report.outsideResult = scenario.resultText.text;
                    report.outsideFailVerified = !scenario.Passed && scenario.BoundaryViolation && !scenario.ParkingPositionCorrect && report.outsideResult.Contains("Target Parking: FAILED") && report.outsideResult.Contains("Boundary Violation: YES");
                    Require(report.outsideFailVerified, "outside target did not produce final-position FAIL " + Diagnostics()); ClickButton("TRY AGAIN Button");
                    var car = GameObject.Find("ParkingLotUF").transform.Find("Cars").GetComponentInChildren<Renderer>(); collisionPoint = car.bounds.center;
                    Vector3 collisionSpawn = collisionPoint + scenario.spawnPoint.forward * .85f; collisionSpawn.y = scenario.spawnPoint.position.y;
                    PlaceCar(collisionSpawn, Quaternion.LookRotation(Vector3.ProjectOnPlane(collisionPoint - collisionSpawn, Vector3.up), Vector3.up)); Next(16); break;
                case 16: if (elapsed >= 1.2f) { SetKeys(Key.W); Next(17); } break;
                case 17:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result)
                    {
                        if (player.SpeedKmh < 7f) SetKeys(Key.W); else SetKeys();
                        if (elapsed > 8f) { Fail("parked-vehicle collision timeout " + Diagnostics()); Finish(); } return;
                    }
                    SetKeys(); report.collisionResult = scenario.resultText.text;
                    report.collisionFailVerified = scenario.ObstacleCollision && !scenario.Passed && report.collisionResult.Contains("Obstacle Collision: YES") && report.collisionResult.Contains("FAIL");
                    Require(report.collisionFailVerified, "parked vehicle collision did not FAIL " + Diagnostics()); ClickButton("TRY AGAIN Button");
                    report.replayVerified = scenario.CurrentPhase == ReverseParkingScenario.Phase.Running && !scenario.ObstacleCollision && !scenario.BoundaryViolation && player.enabled;
                    Require(report.replayVerified, "replay after collision");
                    Require(PrepareDividerCollision(), "No existing divider contact point found"); Next(18); break;
                case 18: if (elapsed >= 1.2f) { SetKeys(Key.W); Next(19); } break;
                case 19:
                    if (scenario.CurrentPhase != ReverseParkingScenario.Phase.Result)
                    {
                        if (player.SpeedKmh < 7f) SetKeys(Key.W); else SetKeys();
                        if (elapsed > 6f) { Fail("divider collision timeout " + Diagnostics()); Finish(); } return;
                    }
                    SetKeys(); report.dividerResult = scenario.resultText.text;
                    report.dividerCollisionFailVerified = scenario.ObstacleCollision && scenario.LastObstacleName == "DividerObstacle" && !scenario.Passed && report.dividerResult.Contains("Obstacle Collision: YES") && report.dividerResult.Contains("FAIL");
                    Require(report.dividerCollisionFailVerified, "existing divider collision did not immediately FAIL " + Diagnostics()); ClickButton("TRY AGAIN Button");
                    Require(scenario.CurrentPhase == ReverseParkingScenario.Phase.Running && !scenario.ObstacleCollision && !scenario.BoundaryViolation, "reset after divider collision"); scenario.ChangeScenario(); Next(20); break;
                case 20:
                    report.changeScenarioVerified = menu.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection && !scenario.participantRoot.activeSelf && UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include);
                    Require(report.changeScenarioVerified, "change scenario/disarm"); var free = FindButton("Free Play Button"); Require(free, "Free Play button missing"); if (free) free.onClick.Invoke();
                    report.freePlayVerified = menu.State == ScenarioSelectionSystem.ScenarioState.FreePlay && player.enabled && !player.Body.isKinematic && Time.timeScale > .9f;
                    Require(report.freePlayVerified, "Free Play control recovery"); Finish(); break;
            }
            Persist();
        }
        catch (Exception error) { Fail(error.ToString()); Finish(); }
    }
    static void InitializeRuntime()
    {
        if (Time.unscaledTime < 1f) return;
        scenario = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include); player = scenario ? scenario.player : null; menu = UnityEngine.Object.FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include);
        if (!scenario || !player || !menu) return;
        var reverse = FindButton("Reverse Parking Button");
        if (!reverse && !startupFallback)
        {
            startupFallback = true; const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(ScenarioSelectionSystem).GetField("initialized", flags).SetValue(menu, true); typeof(ScenarioSelectionSystem).GetField("vehicle", flags).SetValue(menu, player); typeof(ScenarioSelectionSystem).GetField("timeScaleBeforeMenu", flags).SetValue(menu, Time.timeScale);
            menu.SendMessage("BuildInterface", SendMessageOptions.RequireReceiver); menu.SendMessage("EnterScenarioSelection", SendMessageOptions.RequireReceiver); reverse = FindButton("Reverse Parking Button");
        }
        if ((!reverse || !reverse.interactable) && Time.unscaledTime < 5f) return;
        Require(reverse && reverse.interactable, "Reverse Parking menu unavailable"); if (!reverse) { Finish(); return; }
        reverse.onClick.Invoke(); report.status = "running"; report.menuVerified = scenario.CurrentPhase == ReverseParkingScenario.Phase.Running; initialized = true; phaseStart = Time.time; SetKeys(); Persist();
    }
    static bool PrepareDividerCollision()
    {
        var divider = scenario.obstacleDetector.transform.Find("DividerObstacle")?.GetComponent<MeshCollider>();
        if (!divider || !divider.sharedMesh) return false;
        var mesh = divider.sharedMesh; var vertices = mesh.vertices; var triangles = mesh.triangles; float best = float.MaxValue; Vector3 point = Vector3.zero, contactNormal = Vector3.zero; bool found = false;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]], center = (a + b + c) / 3f;
            var normal = Vector3.Cross(b - a, c - a).normalized; if (Mathf.Abs(normal.y) > .55f) continue;
            float distance = Vector2.Distance(new Vector2(center.x, center.z), new Vector2(scenario.targetParkingSpace.position.x, scenario.targetParkingSpace.position.z));
            if (distance >= best) continue; best = distance; point = center; contactNormal = new Vector3(normal.x, 0, normal.z).normalized; found = true;
        }
        if (!found) return false;
        Vector3 spawn = point + contactNormal * .75f; spawn.y = scenario.spawnPoint.position.y;
        PlaceCar(spawn, Quaternion.LookRotation(-contactNormal, Vector3.up)); return true;
    }
    static bool DriveTo(Vector3 point, bool forward, float maxSpeed, float tolerance, float timeout)
    {
        if (scenario.CurrentPhase == ReverseParkingScenario.Phase.Result) { Fail("unexpected result while driving " + Diagnostics()); Finish(); return true; }
        if (Time.time - phaseStart > timeout) { Fail("drive timeout " + Diagnostics()); Finish(); return true; }
        Vector3 delta = point - player.Body.position; delta.y = 0;
        if (delta.magnitude <= tolerance) { SetKeys(); return true; }
        Vector3 desiredForward = forward ? delta.normalized : scenario.spawnPoint.forward;
        float angle = Vector3.SignedAngle(player.transform.forward, desiredForward, Vector3.up);
        int steering = Mathf.Abs(angle) < 10f ? 0 : angle > 0 ? 1 : -1; if (!forward) steering = -steering;
        float speedLimit = delta.magnitude < .6f ? Mathf.Min(maxSpeed, 1.0f) : maxSpeed;
        bool throttle = player.SpeedKmh < speedLimit;
        var next = new List<Key>(); if (throttle) next.Add(forward ? Key.W : Key.S); if (steering > 0) next.Add(Key.D); else if (steering < 0) next.Add(Key.A); SetKeys(next.ToArray()); return false;
    }
    static bool DriveReverseStraight(Vector3 point, float tolerance, float timeout)
    {
        if (scenario.CurrentPhase == ReverseParkingScenario.Phase.Result) { Fail("unexpected result while reversing " + Diagnostics()); Finish(); return true; }
        if (Time.time - phaseStart > timeout) { Fail("straight reverse timeout " + Diagnostics()); Finish(); return true; }
        Vector3 delta = point - player.Body.position; delta.y = 0;
        if (delta.magnitude <= tolerance) { SetKeys(); return true; }
        if (player.SpeedKmh < (delta.magnitude < .5f ? 1.25f : 2f)) SetKeys(Key.S); else SetKeys(); return false;
    }
    static void PlaceCar(Vector3 position, Quaternion rotation)
    {
        SetKeys(); player.Body.isKinematic = true; player.Body.position = position; player.Body.rotation = rotation; player.transform.SetPositionAndRotation(position, rotation); Physics.SyncTransforms();
        player.Body.isKinematic = false; player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.enabled = true;
    }
    static string Diagnostics() => $"phase={phase} pos={player.Body.position} speed={player.SpeedKmh} inside={scenario.InsideCornerCount} align={scenario.AlignmentDegrees} reverse={scenario.ReverseParkingCompleted} passed={scenario.Passed} correct={scenario.ParkingPositionCorrect} collision={scenario.ObstacleCollision} obstacle={scenario.LastObstacleName} boundary={scenario.BoundaryViolation} result={scenario.resultText.text}";
    static void Next(int next) { phase = next; phaseStart = Time.time; Persist(); }
    static void ClickButton(string name) { var button = scenario.resultCanvas.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == name); Require(button, "button missing " + name); if (button) button.onClick.Invoke(); }
    static Button FindButton(string name) => Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == name);
    static void CaptureGreen(string fileName = "green-target.png")
    {
        RenderTexture rt = null; Texture2D tex = null; var go = new GameObject("Reverse Parking Green Review", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave;
        var cam = go.GetComponent<Camera>();
        try
        {
            cam.transform.position = scenario.targetParkingSpace.position + Vector3.up * 3f; cam.transform.rotation = Quaternion.LookRotation(Vector3.down, scenario.targetParkingSpace.forward); cam.orthographic = true; cam.orthographicSize = 1.6f; cam.nearClipPlane = .01f;
            rt = new RenderTexture(1200, 900, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; tex = new Texture2D(1200, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); tex.Apply(); File.WriteAllBytes("Logs/ReverseParking/" + fileName, tex.EncodeToPNG()); report.greenCaptureWritten = true;
        }
        catch (Exception error) { Fail("green capture " + error.Message); }
        finally { if (cam) cam.targetTexture = null; RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    static void ConfigureInput()
    {
        if (inputConfigured) return; originalSettings = InputSystem.settings; originalFlags = originalSettings.hideFlags; originalBackground = Application.runInBackground; previousKeyboard = Keyboard.current;
        testSettings = UnityEngine.Object.Instantiate(originalSettings); originalSettings.hideFlags = HideFlags.DontSave; InputSystem.settings = testSettings; testSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate; testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; Application.runInBackground = true;
        keyboard = InputSystem.AddDevice<Keyboard>("ReverseParkingPlayCheckKeyboard"); keyboard.MakeCurrent(); InputSystem.onBeforeUpdate += QueueInput; inputConfigured = true;
    }
    static void QueueInput() { if (keyboard == null || !keyboard.added || InputState.currentUpdateType != InputUpdateType.Dynamic) return; keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
    static void SetKeys(params Key[] input) { keys = input ?? Array.Empty<Key>(); }
    static void ReleaseInput()
    {
        if (!inputConfigured) return; InputSystem.onBeforeUpdate -= QueueInput; keys = Array.Empty<Key>(); if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard); keyboard = null;
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent(); if (originalSettings) { InputSystem.settings = originalSettings; originalSettings.hideFlags = originalFlags; } Application.runInBackground = originalBackground; if (testSettings) UnityEngine.Object.DestroyImmediate(testSettings); originalSettings = testSettings = null;
        report.inputRestored = InputSystem.settings && Application.runInBackground == originalBackground && !InputSystem.devices.Any(d => d.name == "ReverseParkingPlayCheckKeyboard"); inputConfigured = false;
    }
    static void Require(bool condition, string message) { if (!condition) Fail(message); }
    static void Fail(string message) { if (report != null && !report.failures.Contains(message)) report.failures.Add(message); }
    static void Finish() { SetKeys(); if (EditorApplication.isPlaying) ReleaseInput(); report.status = "cleaning"; Persist(); if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false; }
    static void Cleanup()
    {
        if (!Pending || report == null || EditorApplication.isPlayingOrWillChangePlaymode) return; ReleaseInput(); var scene = SceneManager.GetActiveScene(); report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty && report.inputRestored; Require(report.cleanupVerified, "cleanup");
        report.passed = report.cleanupVerified && report.failures.Count == 0 && report.runtimeErrors.Count == 0 && report.menuVerified && report.spawnVerified && report.greenCaptureWritten && report.naturalPassVerified && report.noManualGearPassVerified && report.resetVerified && report.angledPassVerified && report.slowPassVerified && report.outsideFailVerified && report.collisionFailVerified && report.dividerCollisionFailVerified && report.replayVerified && report.changeScenarioVerified && report.freePlayVerified;
        report.status = report.passed ? "passed" : "failed"; report.finishedUtc = DateTime.UtcNow.ToString("o"); SessionState.SetBool(Prefix + "pending", false); Persist();
    }
    static void Log(string message, string stack, LogType type) { if (!Pending || report == null || writing || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return; string value = type + ": " + message + "\n" + stack; if (!report.runtimeErrors.Contains(value)) report.runtimeErrors.Add(value); }
    static void Persist() { if (report == null) return; writing = true; try { string json = JsonUtility.ToJson(report, true); SessionState.SetString(Prefix + "report", json); File.WriteAllText(Output, json); } finally { writing = false; } }
}
#endif
