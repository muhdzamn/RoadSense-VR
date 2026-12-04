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
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class PedestrianCrossingResultUiCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Output = "Logs/PedestrianCrossing/result-ui-validation.json", Prefix = "PedestrianCrossingResultUiCheck.";
    static readonly Color Green = new Color(.3f, 1f, .55f), Red = new Color(1f, .38f, .38f);
    [Serializable] sealed class Report
    {
        public string status = "pending", startedUtc, finishedUtc;
        public bool passed, selectionVerified, normalCollisionVerified, unsafeFailVerified, failedStopVerified, passResultVerified;
        public bool normalContentPreserved, passContentPreserved, normalStyleVerified, passStyleVerified, unsafeStyleVerified, failedStopStyleVerified;
        public bool normalCaptureWritten, passCaptureWritten, retryVerified, changeScenarioVerified, cleanupVerified;
        public bool duplicateResultPrevented, normalVehicleStopped, normalNoFallVerified, crossedSafelyVerified, initialSpeedMeasured;
        public string normalText = "", unsafeText = "", failedStopText = "", passText = "";
        public float normalInitialSpeed, normalHeightDelta;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>();
    }
    static Report report;
    static ReferencePedestrianCrossingScenario scenario;
    static BeginnerPorsche player;
    static ScenarioSelectionSystem menu;
    static int phase;
    static float phaseStart;
    static double deadline;
    static bool initialized, startupFallback, writing, collisionPrepared;
    static Vector3 failurePosition;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static PedestrianCrossingResultUiCheck()
    {
        EditorApplication.playModeStateChanged += Mode; EditorApplication.update += Tick; Application.logMessageReceived += Log;
        if (Pending) { try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); } catch { } report ??= new Report(); deadline = EditorApplication.timeSinceStartup + 90; }
    }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending) throw new InvalidOperationException("Idle Edit mode required");
        var scene = SceneManager.GetActiveScene(); if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Open saved Driving alone");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o") }; initialized = startupFallback = collisionPrepared = false;
        Directory.CreateDirectory(Path.GetDirectoryName(Output)); SessionState.SetBool(Prefix + "pending", true); deadline = EditorApplication.timeSinceStartup + 90; Persist(); EditorApplication.isPlaying = true;
    }
    static void Mode(PlayModeStateChange state)
    {
        if (!Pending) return;
        if (state == PlayModeStateChange.ExitingPlayMode && report.status == "running") { report.status = "cleaning"; Persist(); }
        else if (state == PlayModeStateChange.EnteredEditMode && report.status == "cleaning") Cleanup();
    }
    static void Tick()
    {
        if (!Pending || report == null) return;
        if (report.status == "cleaning" && !EditorApplication.isPlayingOrWillChangePlaymode) { Cleanup(); return; }
        if (EditorApplication.timeSinceStartup > deadline) { Fail("watchdog in phase " + phase); Finish(); return; }
        if (!EditorApplication.isPlaying || (report.status != "pending" && report.status != "running") || EditorApplication.isPaused) return;
        try
        {
            if (!initialized) { InitializeRuntime(); return; }
            float elapsed = Time.time - phaseStart;
            switch (phase)
            {
                case 0:
                    if (elapsed < .25f) return;
                    player.Body.linearVelocity = scenario.crossingCenter.forward * 5f; scenario.DetectPlayer(player.GetComponent<Collider>(), true);
                    report.normalInitialSpeed = scenario.InitialSpeedKmh; report.initialSpeedMeasured = report.normalInitialSpeed > 5f;
                    PlacePlayer(scenario.stopLine.position + scenario.crossingCenter.forward, scenario.playerStart.rotation, false, Vector3.zero); Next(1); break;
                case 1:
                    if (!collisionPrepared)
                    {
                        if (elapsed < 1.8f) return;
                        Vector3 collisionPosition = scenario.pedestrianBody.position; collisionPosition.y = scenario.playerStart.position.y;
                        PlacePlayer(collisionPosition, Quaternion.LookRotation(-scenario.crossingCenter.forward, Vector3.up), false, Vector3.zero); collisionPrepared = true; phaseStart = Time.time; return;
                    }
                    if (scenario.CurrentPhase != ReferencePedestrianCrossingScenario.Phase.Result) { if (elapsed > 4f) { Fail("physical pedestrian collision timeout"); Finish(); } return; }
                    report.normalCollisionVerified = !scenario.Passed && scenario.PedestrianCollision && scenario.FailureReason == "Pedestrian Collision";
                    report.normalText = FindText().text;
                    report.normalContentPreserved = report.normalCollisionVerified && report.initialSpeedMeasured && ContainsAll(report.normalText, "Reaction Time:", "Initial Speed:", "Stopped Before Crossing: NO", "Pedestrian Collision: YES", "Pedestrian Crossed Safely: NO", "Reason: Pedestrian Collision", "RESULT: FAIL");
                    report.normalStyleVerified = StyleVerified(Red); report.normalCaptureWritten = Capture("pedestrian-result-fail.png");
                    string once = report.normalText; scenario.RegisterCollision(player.gameObject); report.duplicateResultPrevented = scenario.FailureReason == "Pedestrian Collision" && FindText().text == once;
                    report.normalVehicleStopped = !player.enabled; failurePosition = player.Body.position;
                    Require(report.normalContentPreserved, "normal collision content " + report.normalText); Require(report.normalStyleVerified, "normal collision red style"); Require(report.normalCaptureWritten, "normal collision capture"); Require(report.duplicateResultPrevented, "duplicate collision changed result"); Require(report.normalVehicleStopped, "normal collision did not disable/stop input"); Next(2); break;
                case 2:
                    if (elapsed < .5f) return;
                    report.normalHeightDelta = Mathf.Abs(player.Body.position.y - failurePosition.y); report.normalNoFallVerified = report.normalHeightDelta < .25f && scenario.FailureReason == "Pedestrian Collision";
                    report.normalVehicleStopped &= player.Body.linearVelocity.magnitude < 1f;
                    Require(report.normalNoFallVerified, "normal collision caused an unsupported fall"); FindButton("TRY AGAIN Button").onClick.Invoke();
                    var canvas = FindCanvas(); report.retryVerified = scenario.CurrentPhase == ReferencePedestrianCrossingScenario.Phase.WaitingForApproach && scenario.ReactionTime == 0f && scenario.InitialSpeedKmh == 0f && !scenario.PedestrianCollision && !scenario.PedestrianCrossedSafely && scenario.FailureReason == "" && player.enabled && canvas && !canvas.gameObject.activeSelf && !FindPanel(canvas).activeSelf;
                    Require(report.retryVerified, "retry did not reset scenario state/UI"); Next(3); break;
                case 3:
                    if (elapsed < .2f) return;
                    scenario.DetectPlayer(player.GetComponent<Collider>(), true);
                    Vector3 unsafePosition = scenario.pedestrianBody.position + scenario.crossingCenter.right * 1.4f + scenario.crossingCenter.forward * .3f; unsafePosition.y = scenario.playerStart.position.y;
                    PlacePlayer(unsafePosition, scenario.playerStart.rotation, false, scenario.crossingCenter.forward * 2f); Next(4); break;
                case 4:
                    if (scenario.CurrentPhase != ReferencePedestrianCrossingScenario.Phase.Result) { if (elapsed > 2f) { Fail("unsafe passing timeout"); Finish(); } return; }
                    report.unsafeText = FindText().text; report.unsafeFailVerified = !scenario.Passed && !scenario.PedestrianCollision && scenario.FailureReason == "Unsafe Passing During Crossing" && ContainsAll(report.unsafeText, "Pedestrian Collision: NO", "Reason: Unsafe Passing During Crossing", "RESULT: FAIL");
                    report.unsafeStyleVerified = StyleVerified(Red); Require(report.unsafeFailVerified, "unsafe passing reason/collision flag invalid " + report.unsafeText); Require(report.unsafeStyleVerified, "unsafe passing red style"); FindButton("TRY AGAIN Button").onClick.Invoke(); Next(5); break;
                case 5:
                    if (elapsed < .2f) return;
                    scenario.DetectPlayer(player.GetComponent<Collider>(), true); scenario.DetectPlayer(player.GetComponent<Collider>(), false);
                    report.failedStopText = FindText().text; report.failedStopVerified = !scenario.Passed && !scenario.PedestrianCollision && scenario.FailureReason == "Failed to Stop for Pedestrian" && ContainsAll(report.failedStopText, "Pedestrian Collision: NO", "Reason: Failed to Stop for Pedestrian", "RESULT: FAIL");
                    report.failedStopStyleVerified = StyleVerified(Red); Require(report.failedStopVerified, "failed-to-stop reason invalid " + report.failedStopText); Require(report.failedStopStyleVerified, "failed-to-stop red style"); FindButton("TRY AGAIN Button").onClick.Invoke(); Next(6); break;
                case 6:
                    if (elapsed < .2f) return;
                    scenario.DetectPlayer(player.GetComponent<Collider>(), true);
                    Vector3 stopPosition = scenario.stopLine.position - scenario.crossingCenter.forward; PlacePlayer(stopPosition, scenario.playerStart.rotation, true, Vector3.zero); Next(7); break;
                case 7:
                    if (scenario.CurrentPhase != ReferencePedestrianCrossingScenario.Phase.Result) { if (elapsed > 10f) { Fail("safe PASS timeout"); Finish(); } return; }
                    report.passText = FindText().text; report.passResultVerified = scenario.Passed && scenario.StoppedBeforeCrossing && !scenario.PedestrianCollision;
                    report.crossedSafelyVerified = scenario.PedestrianCrossedSafely && ContainsAll(report.passText, "Pedestrian Crossed Safely: YES", "Pedestrian Collision: NO", "RESULT: PASS");
                    report.passContentPreserved = report.passResultVerified && report.crossedSafelyVerified && ContainsAll(report.passText, "Reaction Time:", "Initial Speed:", "Stopped Before Crossing: YES");
                    report.passStyleVerified = StyleVerified(Green); report.passCaptureWritten = Capture("pedestrian-result-pass.png");
                    Require(report.passContentPreserved, "safe PASS content " + report.passText); Require(report.passStyleVerified, "safe PASS green style"); Require(report.passCaptureWritten, "safe PASS capture");
                    FindButton("CHANGE SCENARIO Button").onClick.Invoke(); report.changeScenarioVerified = menu.State == ScenarioSelectionSystem.ScenarioState.ScenarioSelection && !scenario.participantRoot.activeSelf && !FindCanvas().gameObject.activeSelf;
                    Require(report.changeScenarioVerified, "change scenario failed"); Finish(); break;
            }
            Persist();
        }
        catch (Exception error) { Fail(error.ToString()); Finish(); }
    }
    static void InitializeRuntime()
    {
        if (Time.unscaledTime < 1f) return;
        scenario = UnityEngine.Object.FindAnyObjectByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include); player = scenario ? scenario.player : null; menu = UnityEngine.Object.FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include);
        if (!scenario || !player || !menu) return;
        var button = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == "Pedestrian Crossing Button");
        if (!button && !startupFallback)
        {
            startupFallback = true; const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(ScenarioSelectionSystem).GetField("initialized", flags).SetValue(menu, true); typeof(ScenarioSelectionSystem).GetField("vehicle", flags).SetValue(menu, player); typeof(ScenarioSelectionSystem).GetField("timeScaleBeforeMenu", flags).SetValue(menu, Time.timeScale);
            menu.SendMessage("BuildInterface", SendMessageOptions.RequireReceiver); menu.SendMessage("EnterScenarioSelection", SendMessageOptions.RequireReceiver);
            button = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == "Pedestrian Crossing Button");
        }
        if ((!button || !button.interactable) && Time.unscaledTime < 5f) return;
        Require(button && button.interactable, "Pedestrian Crossing menu button unavailable"); if (!button) { Finish(); return; }
        button.onClick.Invoke(); report.selectionVerified = scenario.CurrentPhase == ReferencePedestrianCrossingScenario.Phase.WaitingForApproach && scenario.participantRoot.activeSelf && player.enabled;
        Require(report.selectionVerified, "scenario selection failed"); report.status = "running"; initialized = true; phase = 0; phaseStart = Time.time; Persist();
    }
    static void PlacePlayer(Vector3 position, Quaternion rotation, bool kinematic, Vector3 velocity)
    {
        player.Body.isKinematic = false; player.Body.linearVelocity = Vector3.zero; player.Body.angularVelocity = Vector3.zero; player.Body.position = position; player.Body.rotation = rotation; player.transform.SetPositionAndRotation(position, rotation); Physics.SyncTransforms(); player.Body.isKinematic = kinematic; if (!kinematic) player.Body.linearVelocity = velocity;
    }
    static void Next(int next) { phase = next; phaseStart = Time.time; }
    static Canvas FindCanvas() => Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(c => c && c.gameObject.scene.IsValid() && c.name == "Reference Crossing Result UI");
    static GameObject FindPanel(Canvas canvas) => canvas ? canvas.transform.Find("Result Panel")?.gameObject : null;
    static Text FindText() { var panel = FindPanel(FindCanvas()); if (!panel) throw new InvalidOperationException("Result panel missing"); var text = panel.transform.Find("Result Details")?.GetComponent<Text>(); if (!text) throw new InvalidOperationException("Result text missing"); return text; }
    static Button FindButton(string name) { var button = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == name); if (!button) throw new InvalidOperationException("Missing button " + name); return button; }
    static bool StyleVerified(Color expected)
    {
        var canvas = FindCanvas(); var panel = FindPanel(canvas); var text = FindText(); if (!canvas || !panel || !panel.activeSelf) return false;
        var rect = panel.GetComponent<RectTransform>(); var image = panel.GetComponent<Image>();
        bool style = canvas.renderMode == RenderMode.ScreenSpaceOverlay && Near(rect.sizeDelta, new Vector2(800, 620)) && Near(rect.anchoredPosition, Vector2.zero) && Near(image.color, new Color(.025f, .04f, .075f, .97f));
        style &= text.fontSize == 31 && text.fontStyle == FontStyle.Bold && text.alignment == TextAnchor.MiddleCenter && Near(text.color, expected);
        foreach (var name in new[] { "TRY AGAIN Button", "CHANGE SCENARIO Button" })
        {
            var button = panel.transform.Find(name)?.GetComponent<Button>(); if (!button) return false; var br = button.GetComponent<RectTransform>(); var label = button.GetComponentInChildren<Text>(true); float x = name.StartsWith("TRY") ? -180f : 180f;
            style &= Near(br.sizeDelta, new Vector2(330, 76)) && Near(br.anchoredPosition, new Vector2(x, -245)) && Near(button.GetComponent<Image>().color, new Color(.16f, .43f, .82f)); style &= label && label.fontSize == 22 && label.fontStyle == FontStyle.Bold && Near(label.color, Color.white);
        }
        return style;
    }
    static bool Capture(string fileName)
    {
        var canvas = FindCanvas(); if (!canvas) return false; RenderTexture rt = null; Texture2D tex = null; var go = new GameObject("Pedestrian Result UI Review Camera", typeof(Camera)); go.hideFlags = HideFlags.HideAndDontSave;
        var cam = go.GetComponent<Camera>(); cam.enabled = false; var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; float oldDistance = canvas.planeDistance;
        try
        {
            var source = player.followCamera ? player.followCamera : Camera.main; if (source) { cam.CopyFrom(source); cam.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation); }
            cam.enabled = false; rt = new RenderTexture(1600, 900, 24); cam.targetTexture = rt; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f; Canvas.ForceUpdateCanvases(); cam.Render(); RenderTexture.active = rt; tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); File.WriteAllBytes("Logs/PedestrianCrossing/" + fileName, tex.EncodeToPNG()); return true;
        }
        catch (Exception error) { Fail("capture " + fileName + ": " + error.Message); return false; }
        finally { canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldDistance; cam.targetTexture = null; RenderTexture.active = null; if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); } if (tex) UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go); }
    }
    static bool ContainsAll(string value, params string[] parts) => parts.All(value.Contains);
    static bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < .01f;
    static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) < .005f && Mathf.Abs(a.g - b.g) < .005f && Mathf.Abs(a.b - b.b) < .005f && Mathf.Abs(a.a - b.a) < .005f;
    static void Require(bool condition, string message) { if (!condition) Fail(message); }
    static void Fail(string message) { if (report != null && !report.failures.Contains(message)) report.failures.Add(message); }
    static void Finish() { report.status = "cleaning"; Persist(); if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false; }
    static void Cleanup()
    {
        if (!Pending || report == null || EditorApplication.isPlayingOrWillChangePlaymode) return; var scene = SceneManager.GetActiveScene(); report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty; Require(report.cleanupVerified, "cleanup");
        report.passed = report.cleanupVerified && report.failures.Count == 0 && report.runtimeErrors.Count == 0 && report.selectionVerified && report.normalCollisionVerified && report.unsafeFailVerified && report.failedStopVerified && report.passResultVerified && report.normalContentPreserved && report.passContentPreserved && report.normalStyleVerified && report.passStyleVerified && report.unsafeStyleVerified && report.failedStopStyleVerified && report.normalCaptureWritten && report.passCaptureWritten && report.retryVerified && report.changeScenarioVerified && report.duplicateResultPrevented && report.normalVehicleStopped && report.normalNoFallVerified && report.crossedSafelyVerified && report.initialSpeedMeasured;
        report.status = report.passed ? "passed" : "failed"; report.finishedUtc = DateTime.UtcNow.ToString("o"); SessionState.SetBool(Prefix + "pending", false); Persist();
    }
    static void Log(string message, string stack, LogType type) { if (!Pending || report == null || writing || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return; string value = type + ": " + message + "\n" + stack; if (!report.runtimeErrors.Contains(value)) report.runtimeErrors.Add(value); }
    static void Persist() { if (report == null) return; writing = true; try { string json = JsonUtility.ToJson(report, true); SessionState.SetString(Prefix + "report", json); File.WriteAllText(Output, json); } finally { writing = false; } }
}
#endif
