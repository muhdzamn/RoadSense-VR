#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-shot, unsaved scene fixture. Call Run from the existing Edit-mode dispatcher.
[InitializeOnLoad]
internal static class RoadEnvironmentPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/latestscene.unity";
    const string SourcePath = "Assets/Scenes/RoadSenceNewMap.unity";
    const string Output = "Logs/RoadEnvironment/play-validation.json";
    const string Pending = "RoadEnvironmentPlayCheck.pending";
    const string State = "RoadEnvironmentPlayCheck.report";
    const string CarName = "__RoadEnvironmentPlayCheck_Player";
    const string CameraName = "__RoadEnvironmentPlayCheck_Camera";

    [Serializable] sealed class Segment
    {
        public string road, neighbour;
        public Vector3 join, start, direction;
        public bool grounded, accelerate, brake, steerRight, steerLeft, reset, chaseCamera, cockpitCamera, cameraToggleBack, crossedJoin;
        public int settledGroundedWheels, samples, supportedSamples;
        public float distance, peakSpeedKmh, brakeStartKmh, brakeEndKmh, peakBrake, rightAngle, leftAngle, rightYaw, leftYaw, resetError, cameraDistance;
    }
    [Serializable] sealed class Report
    {
        public string status = "pending", scene = ScenePath, source = SourcePath, startedUtc, finishedUtc;
        public bool passed, cleanupVerified;
        public Segment[] segments;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), unityServiceErrors = new List<string>();
    }

    static Report report;
    static PlayerCar car;
    static LearnerCamera camera;
    static Keyboard keyboard, previousKeyboard;
    static InputSettings originalSettings, testSettings;
    static bool oldRunInBackground, inputConfigured;
    static int segmentIndex, phase, lastFrame = -1;
    static float phaseStart, yaw;
    static double deadline;
    static Key[] keys = Array.Empty<Key>();

    static RoadEnvironmentPlayCheck()
    {
        EditorApplication.playModeStateChanged += PlayState;
        EditorApplication.update += Tick;
        // Capture Awake errors too: this registration survives the entry domain reload.
        Application.logMessageReceived += Log;
        if (SessionState.GetBool(Pending, false))
        {
            report = JsonUtility.FromJson<Report>(SessionState.GetString(State, ""));
            deadline = EditorApplication.timeSinceStartup + 180;
            // A script reload during a running test is not a fresh successful run.
            if (EditorApplication.isPlaying && report != null && report.status == "running")
                EditorApplication.delayCall += () => Finish("Assembly reloaded during driving check");
        }
    }

    public static void Run()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Pending, false))
            throw new InvalidOperationException("Driving check requires idle Edit mode");
        // Never discard the user's unsaved work or unrelated additive scenes.
        if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty)
            throw new InvalidOperationException("Open saved latestscene alone before Run()");
        if (Components<PlayerCar>(scene).Any()) throw new InvalidOperationException("latestscene already contains a PlayerCar");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o"), segments = Routes(scene) };
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        Persist();
        SessionState.SetBool(Pending, true);
        deadline = EditorApplication.timeSinceStartup + 180;
        Scene source = default;
        try
        {
            source = EditorSceneManager.OpenScene(SourcePath, OpenSceneMode.Additive);
            var configured = Components<PlayerCar>(source).Single();
            var configuredCamera = Components<LearnerCamera>(source).Single(c => c.target == configured);
            SceneManager.SetActiveScene(scene);
            var clone = Object.Instantiate(configured.gameObject);
            clone.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(clone, scene);
            clone.name = CarName;
            car = clone.GetComponent<PlayerCar>();
            if (car.wheels.Length != 4 || car.wheels.Any(w => !w || !w.transform.IsChildOf(clone.transform)) ||
                car.wheelVisuals.Length != 4 || car.wheelVisuals.Any(w => !w || !w.IsChildOf(clone.transform)))
                throw new InvalidOperationException("Configured clone has missing/external wheel references");
            var camClone = Object.Instantiate(configuredCamera.gameObject);
            camClone.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(camClone, scene);
            camClone.name = CameraName;
            camera = camClone.GetComponent<LearnerCamera>();
            camera.target = car;
            camera.cockpit = false;
            // Disable scene cameras/listeners only in this unsaved fixture.
            foreach (var c in Components<Camera>(scene)) if (c.gameObject != camClone) c.enabled = false;
            foreach (var l in Components<AudioListener>(scene)) if (l.gameObject != camClone) l.enabled = false;
            Place(false);
            if (!EditorSceneManager.CloseScene(source, true)) throw new InvalidOperationException("Could not close source scene");
            source = default;
            Persist(); // Carry source-load errors through the entry domain reload.
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            if (source.IsValid() && source.isLoaded) EditorSceneManager.CloseScene(source, true);
            Finish(e.ToString());
            Cleanup();
            throw;
        }
    }

    static IEnumerable<T> Components<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true));

    static Segment[] Routes(Scene scene)
    {
        var roads = RoadEnvironmentRepair.Roads(scene);
        var routes = new List<Segment>();
        foreach (var road in roads.Where(g => g.name.StartsWith("Road_Straight", StringComparison.Ordinal))
                     .OrderByDescending(g => g.name == "Road_Straight_01 (21)").ThenByDescending(g => g.name.Contains("Repair")))
        {
            for (int i = 0; i < 2; i++)
            {
                var p = RoadEnvironmentRepair.Port(road, i);
                GameObject neighbour = null;
                foreach (var other in roads.Where(g => g != road))
                {
                    int count = other.name.StartsWith("Road_Cross") ? 4 : other.name.StartsWith("Road_T") ? 3 : 2;
                    for (int j = 0; j < count; j++)
                        if (FlatDistance(p, RoadEnvironmentRepair.Port(other, j)) < .1f) neighbour = other;
                }
                if (!neighbour) continue;
                var direction = p - RoadEnvironmentRepair.Center(road);
                direction.y = 0;
                if (direction.magnitude < 20) continue;
                direction.Normalize();
                routes.Add(new Segment { road = road.name, neighbour = neighbour.name, join = p, direction = direction, start = p - direction * 10 });
                break;
            }
            if (routes.Count == 3) break;
        }
        if (routes.Count == 0) throw new InvalidOperationException("No connected straight-road ports found");
        // ponytail: sample up to three joins; exhaustive route/traffic coverage belongs in a separate test suite.
        return routes.ToArray();
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    static Segment Current => report.segments[segmentIndex];

    static void Place(bool playing)
    {
        var s = Current;
        var rotation = Quaternion.LookRotation(s.direction);
        car.transform.SetPositionAndRotation(new Vector3(s.start.x, 0, s.start.z), rotation);
        float wheelBottom = car.wheels.Min(w => w.transform.TransformPoint(w.center).y - w.radius * w.transform.lossyScale.y - w.suspensionDistance * .5f);
        s.start.y = .3f - wheelBottom + .35f;
        if (playing) car.Teleport(s.start, rotation); // Setup only; reset assertion uses queued R, never ResetVehicle.
        else car.transform.SetPositionAndRotation(s.start, rotation);
        camera.cockpit = false;
        camera.transform.SetPositionAndRotation(car.transform.TransformPoint(camera.chaseOffset), rotation);
        Physics.SyncTransforms();
    }

    static void PlayState(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Pending, false)) return;
        try
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                car = GameObject.Find(CarName)?.GetComponent<PlayerCar>();
                camera = GameObject.Find(CameraName)?.GetComponent<LearnerCamera>();
                if (!car || !car.Body || !camera || camera.target != car) throw new InvalidOperationException("Temporary player/camera did not survive Play entry");
                originalSettings = InputSystem.settings;
                testSettings = Object.Instantiate(originalSettings);
                InputSystem.settings = testSettings; // No edits to the project's InputSettings asset.
                testSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
                testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                oldRunInBackground = Application.runInBackground;
                inputConfigured = true;
                Application.runInBackground = true;
                previousKeyboard = Keyboard.current;
                keyboard = InputSystem.AddDevice<Keyboard>("RoadEnvironmentPlayCheck");
                keyboard.MakeCurrent();
                InputSystem.onBeforeUpdate += QueueInput;
                segmentIndex = 0;
                report.status = "running";
                Place(true);
                Next(0);
                Persist();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                if (report != null && report.status != "completed") Finish("Play mode exited before check completed");
                ReleaseInput();
                Persist();
            }
            else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
        }
        catch (Exception e) { Finish(e.ToString()); if (!EditorApplication.isPlayingOrWillChangePlaymode) Cleanup(); }
    }

    static void QueueInput()
    {
        if (keyboard != null && InputState.currentUpdateType == InputUpdateType.Dynamic)
        {
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }
    }

    static void Next(int next, params Key[] input)
    {
        phase = next;
        phaseStart = Time.time;
        keys = input;
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        if (deadline != 0 && EditorApplication.timeSinceStartup > deadline)
        {
            Finish("180-second Editor watchdog timeout");
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Cleanup();
            return;
        }
        if (!EditorApplication.isPlaying || report == null || report.status != "running" || EditorApplication.isPaused || lastFrame == Time.frameCount) return;
        lastFrame = Time.frameCount;
        try
        {
            if (!car || !camera) throw new InvalidOperationException("Temporary fixture destroyed");
            var s = Current;
            float elapsed = Time.time - phaseStart;
            int grounded = car.wheels.Count(w => w.isGrounded && w.GetGroundHit(out var hit) &&
                hit.collider && hit.collider.transform.GetComponentsInParent<Transform>()
                    .Any(t => t.name.StartsWith("Road_", StringComparison.Ordinal)));
            if (phase >= 1 && phase <= 4)
            {
                s.samples++;
                if (grounded == 4) s.supportedSamples++;
            }
            switch (phase)
            {
                case 0:
                    if (elapsed < 2) break;
                    s.settledGroundedWheels = grounded;
                    s.grounded = grounded == 4;
                    s.chaseCamera = Chase(s);
                    Next(1, Key.W);
                    break;
                case 1:
                    s.peakSpeedKmh = Mathf.Max(s.peakSpeedKmh, car.SpeedKmh);
                    s.distance = FlatDistance(s.start, car.transform.position);
                    s.crossedJoin |= Vector3.Dot(car.transform.position - s.join, s.direction) > 3 && grounded >= 3;
                    if (elapsed < 6) break;
                    s.accelerate = car.Throttle > .9f && s.peakSpeedKmh > 5 && s.distance > 12;
                    s.chaseCamera &= Chase(s);
                    s.brakeStartKmh = car.SpeedKmh;
                    Next(2, Key.S);
                    break;
                case 2:
                    s.peakBrake = Mathf.Max(s.peakBrake, car.Brake);
                    if (elapsed < .7f) break;
                    s.brakeEndKmh = car.SpeedKmh;
                    s.brake = s.peakBrake > .9f && s.brakeStartKmh - s.brakeEndKmh > 1;
                    yaw = car.transform.eulerAngles.y;
                    Next(3, Key.W, Key.D);
                    break;
                case 3:
                    s.rightAngle = Mathf.Max(s.rightAngle, car.wheels[0].steerAngle);
                    if (elapsed < 1.5f) break;
                    s.rightYaw = Mathf.DeltaAngle(yaw, car.transform.eulerAngles.y);
                    s.steerRight = car.Steer > .9f && s.rightAngle > 5 && s.rightYaw > 1;
                    yaw = car.transform.eulerAngles.y;
                    Next(4, Key.W, Key.A);
                    break;
                case 4:
                    s.leftAngle = Mathf.Min(s.leftAngle, car.wheels[0].steerAngle);
                    if (elapsed < 2) break;
                    s.leftYaw = Mathf.DeltaAngle(yaw, car.transform.eulerAngles.y);
                    s.steerLeft = car.Steer < -.9f && s.leftAngle < -5 && s.leftYaw < -1;
                    Next(5, Key.R);
                    break;
                case 5:
                    if (elapsed < .15f) break;
                    s.resetError = Vector3.Distance(car.transform.position, s.start + Vector3.up * .2f);
                    s.reset = s.distance > 12 && s.resetError < .5f && car.Body.linearVelocity.magnitude < 2 &&
                        Quaternion.Angle(car.transform.rotation, Quaternion.LookRotation(s.direction)) < 3;
                    Next(6);
                    break;
                case 6:
                    if (elapsed >= 2) Next(7, Key.C);
                    break;
                case 7:
                    if (elapsed < .25f) break;
                    s.cockpitCamera = camera.cockpit && camera.GetComponent<Camera>().isActiveAndEnabled &&
                        Vector3.Distance(camera.transform.position, car.transform.TransformPoint(camera.cockpitOffset)) < .08f &&
                        Quaternion.Angle(camera.transform.rotation, car.transform.rotation) < 1;
                    Next(8); // Release C before a second press.
                    break;
                case 8:
                    if (elapsed >= .2f) Next(9, Key.C);
                    break;
                case 9:
                    if (elapsed < .25f) break;
                    s.cameraToggleBack = !camera.cockpit;
                    Next(10);
                    break;
                case 10:
                    if (elapsed < 1) break;
                    Check(s);
                    Persist();
                    if (++segmentIndex == report.segments.Length) { Finish(null); break; }
                    Place(true);
                    Next(0);
                    break;
            }
        }
        catch (Exception e) { Finish(e.ToString()); }
    }

    static bool Chase(Segment s)
    {
        s.cameraDistance = Vector3.Distance(camera.transform.position, car.transform.position);
        var focus = car.transform.position + Vector3.up;
        return !camera.cockpit && camera.target == car && camera.GetComponent<Camera>().isActiveAndEnabled &&
            s.cameraDistance > 1 && s.cameraDistance < 15 && Vector3.Dot(camera.transform.forward, (focus - camera.transform.position).normalized) > .95f;
    }

    static void Check(Segment s)
    {
        foreach (var check in new[] { ("grounded", s.grounded), ("accelerate", s.accelerate), ("brake", s.brake),
            ("steerRight", s.steerRight), ("steerLeft", s.steerLeft), ("reset", s.reset), ("chaseCamera", s.chaseCamera),
            ("cockpitCamera", s.cockpitCamera), ("cameraToggleBack", s.cameraToggleBack), ("crossedJoin", s.crossedJoin),
            ("wheelSupportDuringDrive", s.samples > 0 && s.supportedSamples >= s.samples * .9f) })
            if (!check.Item2) report.failures.Add(s.road + " / " + s.neighbour + ": " + check.Item1);
    }

    static void Log(string message, string stack, LogType type)
    {
        if (!SessionState.GetBool(Pending, false) || report == null || (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)) return;
        string error = type + ": " + message + "\n" + stack;
        // Exclude only explicit Unity-service transport errors, never general player exceptions.
        bool service = (message == "Android SDK Build-tools component is not found. Make sure all tools are installed in the SDK manager." && stack.Contains("UnityEditor.Hardware.Usb:OnDevicesChanged")) || (stack.Contains("UnityEditor.Connect") || stack.Contains("Unity.Services.Core") || stack.Contains("Unity.AI.") ||
            message.Contains("UnityConnectWebRequestException") || message.Contains("Unity Services")) &&
            (message.IndexOf("network", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
             message.IndexOf("connect", StringComparison.OrdinalIgnoreCase) >= 0 || message.Contains("HTTP") || message.Contains("SSL"));
        var errors = service ? report.unityServiceErrors : report.runtimeErrors;
        if (!errors.Contains(error)) errors.Add(error);
    }

    static void Persist()
    {
        var json = JsonUtility.ToJson(report, true);
        SessionState.SetString(State, json);
        File.WriteAllText(Output, json);
    }

    static void Finish(string failure)
    {
        if (report == null) return;
        if (failure != null && !report.failures.Contains(failure)) report.failures.Add(failure);
        report.status = "completed";
        report.finishedUtc = DateTime.UtcNow.ToString("o");
        report.passed = report.failures.Count == 0 && report.runtimeErrors.Count == 0;
        keys = Array.Empty<Key>();
        try { Persist(); }
        finally { if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false; }
    }

    static void ReleaseInput()
    {
        InputSystem.onBeforeUpdate -= QueueInput;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        keyboard = null;
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (originalSettings != null) InputSystem.settings = originalSettings;
        if (testSettings != null) Object.DestroyImmediate(testSettings);
        originalSettings = testSettings = null;
        if (inputConfigured) Application.runInBackground = oldRunInBackground;
        inputConfigured = false;
    }

    static void Cleanup()
    {
        try
        {
            ReleaseInput();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); // Explicitly discard, never SaveScene.
            report.cleanupVerified = scene.path == ScenePath && !scene.isDirty &&
                !Components<PlayerCar>(scene).Any() && !Components<Transform>(scene).Any(t => t.name == CarName || t.name == CameraName);
            if (!report.cleanupVerified) report.failures.Add("Temporary fixture cleanup failed");
        }
        catch (Exception e) { report.failures.Add("Cleanup: " + e); }
        finally
        {
            report.passed = report.failures.Count == 0 && report.runtimeErrors.Count == 0 && report.cleanupVerified;
            SessionState.SetBool(Pending, false);
            Persist();
        }
    }
}
#endif
