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
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Dispatcher integration: case "play-porsche": DrivingPorschePlayCheck.Run(); break;
// Open saved latestscene alone. Poll Logs/DrivingPorsche/play-validation.json until status is passed/failed.
// This test never creates a car, teleports it, calls ResetVehicle, or saves a scene.
[InitializeOnLoad]
public static class DrivingPorschePlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string Output = "Logs/DrivingPorsche/play-validation.json";
    const string Screenshot = "Logs/DrivingPorsche/gameplay.png";
    const string Prefix = "DrivingPorschePlayCheck.";
    const string DeviceName = "DrivingPorschePlayCheckKeyboard";

    [Serializable] sealed class Measurements
    {
        public Vector3 spawn, settledPosition;
        public Quaternion spawnRotation;
        public int permanentCars, groundedWheels, driveSamples, supportedSamples, cameraSamples, comfortableCameraSamples, smoothingSamples;
        public float peakSpeedKmh, forwardDistance, spaceStartKmh, spaceEndKmh;
        public float sStartForwardSpeed, sMinimumForwardSpeed, sBrakingDrop, reverseDistance, restoredForwardSpeed, restoredForwardDistance;
        public float rightAngle, leftAngle, rightYaw, leftYaw, resetPositionError, resetAngleError, resetSpeedKmh;
        public float maximumDriveStep, maximumSteeringStep, maximumMotorTorqueStep, peakMotorTorque;
        public float minimumCameraDistance = float.MaxValue, maximumCameraDistance, maximumCameraRoll, maximumCameraJump;
        public bool sBrakedBeforeReverse, torqueSmoothingObserved, screenshotWritten, permanentCarAndCameraRestored;
        public bool inputRestored = true;
        public string screenshot = Screenshot, integration = "Edit-mode dispatcher: DrivingPorschePlayCheck.Run(); poll status passed/failed.";
    }
    [Serializable] sealed class Report
    {
        public string status = "pending", scene = ScenePath, startedUtc, finishedUtc;
        public bool passed, cleanupVerified;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), unityServiceErrors = new List<string>();
        public Measurements measurements = new Measurements();
    }

    static Report report;
    static BeginnerPorsche car;
    static Camera camera;
    static Keyboard keyboard;
    static InputSettings originalSettings, testSettings;
    static Key[] keys = Array.Empty<Key>();
    static int phase, lastFrame = -1;
    static float phaseStart, previousTime, previousDrive, previousSteering, previousTorque, yawStart;
    static Vector3 segmentStart, direction, reverseStart, restoreStart, previousCamera;
    static bool havePrevious, reverseStarted, restoringStarted, leftBaseline, writing;
    static double deadline;
    static Measurements M => report.measurements;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static DrivingPorschePlayCheck()
    {
        EditorApplication.playModeStateChanged += PlayState;
        EditorApplication.update += Tick;
        Application.logMessageReceived += Log;
        if (!Pending) return;
        try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); }
        catch (Exception) { report = null; }
        report ??= new Report();
        deadline = EditorApplication.timeSinceStartup + 150;
        // Entry reload is expected. A reload after input setup is an interrupted test, not a new run.
        if (SessionState.GetBool(Prefix + "input", false))
            EditorApplication.delayCall += () => Finish("Assembly reload interrupted Porsche check");
        else if (!EditorApplication.isPlayingOrWillChangePlaymode)
            EditorApplication.delayCall += Cleanup;
    }

    [MenuItem("RoadSense/Tests/Driving Porsche")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending)
            throw new InvalidOperationException("Porsche check requires idle Edit mode");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || SceneManager.sceneCount != 1 || scene.isDirty)
            throw new InvalidOperationException("Open saved latestscene alone before DrivingPorschePlayCheck.Run(); unsaved work is never discarded");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o") };
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        if (File.Exists(Screenshot)) File.Delete(Screenshot); // Never mistake an earlier image for this run.
        SessionState.SetBool(Prefix + "pending", true);
        deadline = EditorApplication.timeSinceStartup + 150;
        Persist();
        try
        {
            var cars = Components<BeginnerPorsche>(scene).ToArray();
            M.permanentCars = cars.Length;
            if (cars.Length != 1) throw new InvalidOperationException("Saved latestscene requires exactly one permanent BeginnerPorsche; found " + cars.Length);
            car = cars[0];
            ValidateCar();
            M.spawn = car.transform.position;
            M.spawnRotation = car.transform.rotation;
            Persist();
            EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Finish(e.ToString()); }
    }

    static IEnumerable<T> Components<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true));

    static void ValidateCar()
    {
        if (!car || !car.isActiveAndEnabled || car.wheels == null || car.wheels.Length != 4 ||
            car.wheels.Any(w => !w || !w.enabled || !w.transform.IsChildOf(car.transform)) ||
            car.wheels.Distinct().Count() != 4 || car.wheelVisuals == null || car.wheelVisuals.Length != 4 ||
            car.wheelVisuals.Any(w => !w || !w.IsChildOf(car.transform)) || car.wheelVisuals.Distinct().Count() != 4)
            throw new InvalidOperationException("Permanent Porsche requires four distinct enabled WheelColliders and four assigned wheel visuals");
        camera = car.followCamera;
        if (!camera || !camera.isActiveAndEnabled || camera.gameObject.scene != car.gameObject.scene)
            throw new InvalidOperationException("Permanent Porsche followCamera is missing, disabled, or external to latestscene");
    }

    static void PlayState(PlayModeStateChange state)
    {
        if (!Pending) return;
        try
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                car = Components<BeginnerPorsche>(SceneManager.GetActiveScene()).Single();
                ValidateCar();
                if (!car.Body || car.Body.isKinematic) throw new InvalidOperationException("Porsche has no dynamic runtime Rigidbody");
                ConfigureInput();
                phase = 0;
                lastFrame = -1;
                havePrevious = reverseStarted = restoringStarted = leftBaseline = false;
                phaseStart = Time.time;
                report.status = "running";
                Persist();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                if (report.status != "cleaning") AddFailure("Play mode exited before check completed");
                report.status = "cleaning";
                ReleaseInput();
                Persist();
            }
            else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
        }
        catch (Exception e) { Finish(e.ToString()); }
    }

    static void ConfigureInput()
    {
        originalSettings = InputSystem.settings;
        testSettings = Object.Instantiate(originalSettings);
        // InputManager destroys HideAndDontSave settings when replacing them.
        SessionState.SetInt(Prefix + "settingsFlags", (int)originalSettings.hideFlags);
        originalSettings.hideFlags = HideFlags.DontSave;
        SessionState.SetString(Prefix + "settings", EntityId.ToULong(originalSettings.GetEntityId()).ToString());
        SessionState.SetString(Prefix + "clone", EntityId.ToULong(testSettings.GetEntityId()).ToString());
        SessionState.SetInt(Prefix + "keyboard", Keyboard.current?.deviceId ?? -1);
        SessionState.SetString(Prefix + "devices", string.Join(",", InputSystem.devices.Select(d => d.deviceId)));
        SessionState.SetBool(Prefix + "background", Application.runInBackground);
        SessionState.SetBool(Prefix + "input", true);
        InputSystem.settings = testSettings;
        testSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
        testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        Application.runInBackground = true;
        keyboard = InputSystem.AddDevice<Keyboard>(DeviceName);
        SessionState.SetInt(Prefix + "testDevice", keyboard.deviceId);
        keyboard.MakeCurrent();
        InputSystem.onBeforeUpdate += QueueInput;
    }

    static void QueueInput()
    {
        if (keyboard == null || !keyboard.added || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        keyboard.MakeCurrent();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
    }

    static void Next(int next, params Key[] input)
    {
        phase = next;
        phaseStart = Time.time;
        keys = input;
        Persist();
    }

    static int RoadGrounded() => car.wheels.Count(w => w.isGrounded && w.GetGroundHit(out var hit) && hit.collider &&
        hit.collider.GetComponentsInParent<Transform>(true).Any(t => t.name == "SunshineKeys_City"));

    static void Tick()
    {
        if (!Pending || report == null) return;
        if (deadline != 0 && EditorApplication.timeSinceStartup > deadline)
        {
            deadline = EditorApplication.timeSinceStartup + 30;
            Finish("150-second Editor watchdog timeout (paused or stalled Play mode also fails)");
            return;
        }
        if (!EditorApplication.isPlaying || report.status != "running" || EditorApplication.isPaused || Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        try
        {
            if (!car || !car.Body || !camera) throw new InvalidOperationException("Permanent Porsche/camera destroyed during check");
            float elapsed = Time.time - phaseStart;
            float dt = Time.time - previousTime;
            int grounded = RoadGrounded();
            if (phase >= 1 && phase <= 7)
            {
                M.driveSamples++;
                if (grounded == 4) M.supportedSamples++;
                if(grounded<4 && Time.frameCount%30==0) File.AppendAllText("Logs/DrivingPorsche/support-debug.txt", "phase="+phase+" grounded="+grounded+" pos="+car.transform.position+" up="+car.transform.up+" speed="+car.SpeedKmh+"\n");
                CheckCamera();
            }
            float torque = car.wheels.Max(w => Mathf.Abs(w.motorTorque));
            if (havePrevious && dt > 0 && dt < .2f)
            {
                // Drive/steering are normalized controller outputs, sampled after real InputSystem updates.
                if (phase == 1)
                {
                    M.smoothingSamples++;
                    M.maximumDriveStep = Mathf.Max(M.maximumDriveStep, Mathf.Abs(car.Drive - previousDrive));
                    M.maximumMotorTorqueStep = Mathf.Max(M.maximumMotorTorqueStep, Mathf.Abs(torque - previousTorque));
                    M.peakMotorTorque = Mathf.Max(M.peakMotorTorque, torque);
                    if (car.Drive > .03f && car.Drive < .95f && torque > 0) M.torqueSmoothingObserved = true;
                    Require(Mathf.Abs(car.Drive - previousDrive) <= 1.5f * dt + .10f, "Drive jumped instead of ramping at approximately 1.5/sec");
                }
                if (phase == 6 || phase == 7)
                {
                    M.maximumSteeringStep = Mathf.Max(M.maximumSteeringStep, Mathf.Abs(car.Steering - previousSteering));
                    Require(Mathf.Abs(car.Steering - previousSteering) <= 1.8f * dt + .10f, "Steering jumped instead of ramping at approximately 1.8/sec");
                }
            }
            previousTime = Time.time;
            previousDrive = car.Drive;
            previousSteering = car.Steering;
            previousTorque = torque;
            havePrevious = true;
            switch (phase)
            {
                case 0:
                    if (elapsed < 2 || (grounded != 4 && elapsed < 6)) break;
                    M.groundedWheels = grounded;
                    Require(grounded == 4, "Settle: four wheels must contact road colliders");
                    M.settledPosition = car.transform.position;
                    segmentStart = car.transform.position;
                    direction = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
                    CheckCamera();
                    CaptureGameplay();
                    Next(1, Key.W);
                    break;
                case 1:
                    M.peakSpeedKmh = Mathf.Max(M.peakSpeedKmh, car.SpeedKmh);
                    M.forwardDistance = Vector3.Dot(car.transform.position - segmentStart, direction);
                    if (elapsed < 2.5f && (elapsed < 1 || car.SpeedKmh < 12 || M.forwardDistance < 4)) break;
                    Require(M.peakSpeedKmh > 5 && M.forwardDistance > 2 && car.ForwardSpeed > 1, "W did not accelerate above 5 km/h with real forward displacement");
                    Require(M.smoothingSamples > 0 && M.torqueSmoothingObserved, "W produced no observable intermediate drive/torque ramp");
                    Require(M.peakMotorTorque > 0 && M.maximumMotorTorqueStep < M.peakMotorTorque * .9f, "W motor torque jumped almost directly to its measured peak");
                    M.spaceStartKmh = car.SpeedKmh;
                    Next(2, Key.Space);
                    break;
                case 2:
                    if (elapsed < .8f) break;
                    M.spaceEndKmh = car.SpeedKmh;
                    Require(M.spaceStartKmh - M.spaceEndKmh > 1, "Space service brake did not reduce speed by more than 1 km/h");
                    Next(3, Key.W);
                    break;
                case 3:
                    if (elapsed < 1.5f || (car.ForwardSpeed < 2 && elapsed < 4)) break;
                    M.sStartForwardSpeed = car.ForwardSpeed;
                    Require(M.sStartForwardSpeed > 1, "S braking setup never achieved forward velocity");
                    M.sMinimumForwardSpeed = car.ForwardSpeed;
                    Next(4, Key.S);
                    break;
                case 4:
                    M.sMinimumForwardSpeed = Mathf.Min(M.sMinimumForwardSpeed, car.ForwardSpeed);
                    if (car.ForwardSpeed >= 0)
                    {
                        M.sBrakingDrop = Mathf.Max(M.sBrakingDrop, M.sStartForwardSpeed - car.ForwardSpeed);
                        M.sBrakedBeforeReverse |= M.sBrakingDrop > .5f;
                    }
                    if (!reverseStarted && car.ForwardSpeed < 0) { reverseStarted = true; reverseStart = car.transform.position; }
                    if (reverseStarted) M.reverseDistance = Vector3.Dot(reverseStart - car.transform.position, direction);
                    if (elapsed < 9 && (car.ForwardSpeed >= -1 || M.reverseDistance < 2)) break;
                    Require(M.sBrakedBeforeReverse, "S did not measurably brake forward motion before reverse");
                    Require(M.sMinimumForwardSpeed < -1 && M.reverseDistance > 1, "S did not reverse below -1 m/s with actual reverse displacement");
                    Next(5, Key.W);
                    break;
                case 5:
                    if (!restoringStarted && car.ForwardSpeed > 0) { restoringStarted = true; restoreStart = car.transform.position; }
                    M.restoredForwardSpeed = car.ForwardSpeed;
                    if (restoringStarted) M.restoredForwardDistance = Vector3.Dot(car.transform.position - restoreStart, direction);
                    if (elapsed < 9 && (car.ForwardSpeed < 2 || M.restoredForwardDistance < 2)) break;
                    Require(M.restoredForwardSpeed > 1 && M.restoredForwardDistance > 1, "W did not restore forward velocity/displacement after reverse");
                    yawStart = car.transform.eulerAngles.y;
                    Next(6, Key.D);
                    break;
                case 6:
                    M.rightAngle = Mathf.Max(M.rightAngle, car.wheels.Max(w => w.steerAngle));
                    if (elapsed < .65f) break;
                    M.rightYaw = Mathf.DeltaAngle(yawStart, car.transform.eulerAngles.y);
                    Require(M.rightAngle > 5 && M.rightYaw > 1, "D failed positive wheel angle and signed right body yaw");
                    Next(7, Key.W, Key.A);
                    break;
                case 7:
                    M.leftAngle = Mathf.Min(M.leftAngle, car.wheels.Min(w => w.steerAngle));
                    // Measure left yaw after the smoothed right-to-left steering reversal, not residual right momentum.
                    if (!leftBaseline && elapsed >= 1.2f) { leftBaseline = true; yawStart = car.transform.eulerAngles.y; }
                    if (elapsed < 2.5f) break;
                    M.leftYaw = Mathf.DeltaAngle(yawStart, car.transform.eulerAngles.y);
                    Require(M.leftAngle < -5 && M.leftYaw < -1, "A failed negative wheel angle and signed left body yaw");
                    Require(Vector3.Distance(car.transform.position, M.spawn) > 2, "R reset setup insufficiently displaced from saved spawn");
                    Next(8, Key.R);
                    break;
                case 8:
                    if (elapsed < .12f) break;
                    M.resetPositionError = Vector3.Distance(car.transform.position, M.spawn);
                    M.resetAngleError = Quaternion.Angle(car.transform.rotation, M.spawnRotation);
                    M.resetSpeedKmh = car.SpeedKmh;
                    Require(M.resetPositionError < 1 && M.resetAngleError < 5 && M.resetSpeedKmh < 5, "Queued R did not reset near original saved spawn/orientation at low speed");
                    Next(9); // Release reset, allow camera to settle after teleport.
                    break;
                case 9:
                    if (elapsed < 2) break;
                    CheckCamera();
                    Require(M.cameraSamples > 0 && M.comfortableCameraSamples >= M.cameraSamples * .9f, "Follow camera failed comfortable tracking in more than 10% of samples");
                    Require(M.driveSamples > 0 && M.supportedSamples >= M.driveSamples * .85f, "Four-wheel road support lost in more than 15% of driving samples");
                    Require(M.screenshotWritten, "Settled gameplay PNG was not rendered");
                    Finish(null);
                    break;
            }
        }
        catch (Exception e) { Finish(e.ToString()); }
    }

    static void CheckCamera()
    {
        var offset = camera.transform.position - car.transform.position;
        var forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
        float distance = offset.magnitude;
        float behind = Vector3.Dot(offset, forward);
        float roll = Mathf.Abs(Mathf.DeltaAngle(0, camera.transform.eulerAngles.z));
        float look = Vector3.Dot(camera.transform.forward, (car.transform.position + Vector3.up - camera.transform.position).normalized);
        if (M.cameraSamples > 0 && phase >= 1 && phase <= 7)
            M.maximumCameraJump = Mathf.Max(M.maximumCameraJump, Vector3.Distance(previousCamera, camera.transform.position));
        previousCamera = camera.transform.position;
        M.cameraSamples++;
        M.minimumCameraDistance = Mathf.Min(M.minimumCameraDistance, distance);
        M.maximumCameraDistance = Mathf.Max(M.maximumCameraDistance, distance);
        M.maximumCameraRoll = Mathf.Max(M.maximumCameraRoll, roll);
        var viewport = camera.WorldToViewportPoint(car.transform.position + Vector3.up * .7f);
        if (camera.isActiveAndEnabled && distance > 3 && distance < 13 && offset.y > 1.3f && offset.y < 5 &&
            behind < -2 && behind > -12 && look > .94f && roll < 5 && viewport.z > 0 &&
            viewport.x > .15f && viewport.x < .85f && viewport.y > .1f && viewport.y < .9f)
            M.comfortableCameraSamples++;
    }

    static void CaptureGameplay()
    {
        RenderTexture target = null;
        Texture2D image = null;
        var oldTarget = camera.targetTexture;
        var oldActive = RenderTexture.active;
        try
        {
            target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (GraphicsSettings.currentRenderPipeline && RenderPipeline.SupportsRenderRequest(camera, request))
                RenderPipeline.SubmitRenderRequest(camera, request);
            else { camera.targetTexture = target; camera.Render(); }
            RenderTexture.active = target;
            image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            var pixels = image.GetPixels32();
            var first = pixels[0];
            Require(pixels.Where((p, i) => i % 173 == 0).Any(p => Math.Abs(p.r - first.r) + Math.Abs(p.g - first.g) + Math.Abs(p.b - first.b) > 12),
                "Gameplay camera render is blank/uniform");
            File.WriteAllBytes(Screenshot, image.EncodeToPNG());
            var bytes = File.ReadAllBytes(Screenshot);
            M.screenshotWritten = bytes.Length > 1024 && bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71;
        }
        finally
        {
            camera.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            if (image) Object.DestroyImmediate(image);
            if (target) RenderTexture.ReleaseTemporary(target);
        }
    }

    static void Require(bool condition, string failure) { if (!condition) AddFailure(failure); }
    static void AddFailure(string failure) { if (!report.failures.Contains(failure)) report.failures.Add(failure); }

    static void Log(string message, string stack, LogType type)
    {
        if (!Pending || report == null || writing) return;
        stack ??= "";
        bool androidUsb = message == "Android SDK Build-tools component is not found. Make sure all tools are installed in the SDK manager." &&
            stack.Contains("UnityEditor.Hardware.Usb:OnDevicesChanged");
        bool serviceNetwork = (stack.Contains("UnityEditor.Connect.") || stack.Contains("Unity.Services.Core.") ||
            message.Contains("UnityConnectWebRequestException")) &&
            (message.IndexOf("network", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
             message.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 || message.Contains("HTTP") || message.Contains("SSL") ||
             message.IndexOf("resolve host", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("unable to connect", StringComparison.OrdinalIgnoreCase) >= 0);
        if (!androidUsb && type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        var errors = androidUsb || serviceNetwork ? report.unityServiceErrors : report.runtimeErrors;
        string error = type + ": " + message + "\n" + stack;
        if (!errors.Contains(error)) errors.Add(error);
        Persist(); // Include Awake/OnDisable errors across both domain reloads.
    }

    static void Persist()
    {
        writing = true;
        try
        {
            string json = JsonUtility.ToJson(report, true);
            SessionState.SetString(Prefix + "report", json);
            File.WriteAllText(Output, json);
        }
        finally { writing = false; }
    }

    static void Finish(string failure)
    {
        if (report == null || !Pending) return;
        if (failure != null) AddFailure(failure);
        report.status = "cleaning";
        keys = Array.Empty<Key>();
        try { ReleaseInput(); Persist(); }
        finally
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying = false;
            else Cleanup();
        }
    }

    static void ReleaseInput()
    {
        InputSystem.onBeforeUpdate -= QueueInput;
        keys = Array.Empty<Key>();
        if (!SessionState.GetBool(Prefix + "input", false)) return;
        keyboard ??= InputSystem.GetDeviceById(SessionState.GetInt(Prefix + "testDevice", -1)) as Keyboard;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        keyboard = null;
        var previousKeyboard = InputSystem.GetDeviceById(SessionState.GetInt(Prefix + "keyboard", -1)) as Keyboard;
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        originalSettings = originalSettings ? originalSettings : EditorUtility.EntityIdToObject(EntityId.FromULong(ulong.Parse(SessionState.GetString(Prefix + "settings", "0")))) as InputSettings;
        testSettings = testSettings ? testSettings : EditorUtility.EntityIdToObject(EntityId.FromULong(ulong.Parse(SessionState.GetString(Prefix + "clone", "0")))) as InputSettings;
        if (originalSettings) { InputSystem.settings = originalSettings; originalSettings.hideFlags = (HideFlags)SessionState.GetInt(Prefix + "settingsFlags", 0); }
        Application.runInBackground = SessionState.GetBool(Prefix + "background", false);
        if (testSettings) Object.DestroyImmediate(testSettings);
        var expectedDevices = SessionState.GetString(Prefix + "devices", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).OrderBy(id => id);
        M.inputRestored = originalSettings && InputSystem.settings == originalSettings &&
            Application.runInBackground == SessionState.GetBool(Prefix + "background", false) &&
            InputSystem.devices.Select(d => d.deviceId).OrderBy(id => id).SequenceEqual(expectedDevices) &&
            (previousKeyboard == null || Keyboard.current == previousKeyboard);
        if (!M.inputRestored) File.WriteAllText("Logs/DrivingPorsche/input-cleanup.txt", "settings=" + (originalSettings && InputSystem.settings == originalSettings) + " background=" + Application.runInBackground + "/" + SessionState.GetBool(Prefix + "background", false) + " devices=" + string.Join(",", InputSystem.devices.Select(d => d.deviceId).OrderBy(id => id)) + " expected=" + string.Join(",", expectedDevices) + " keyboard=" + (Keyboard.current?.deviceId ?? -1) + "/" + (previousKeyboard?.deviceId ?? -1));
        Require(M.inputRestored, "Original InputSettings/device set/current keyboard/runInBackground were not restored");
        SessionState.SetBool(Prefix + "input", false);
        originalSettings = testSettings = null;
    }

    static void Cleanup()
    {
        if (!Pending || report == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        try
        {
            ReleaseInput();
            // Explicitly reload saved permanent setup; never save runtime positions or settings.
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var cars = Components<BeginnerPorsche>(scene).ToArray();
            M.permanentCarAndCameraRestored = cars.Length == 1 && cars[0].followCamera && cars[0].followCamera.isActiveAndEnabled &&
                cars[0].followCamera.gameObject.scene == scene && Vector3.Distance(cars[0].transform.position, M.spawn) < .001f &&
                Quaternion.Angle(cars[0].transform.rotation, M.spawnRotation) < .01f;
            report.cleanupVerified = scene.path == ScenePath && SceneManager.sceneCount == 1 && !scene.isDirty &&
                M.inputRestored && M.permanentCarAndCameraRestored;
            Require(report.cleanupVerified, "Cleanup did not restore saved permanent Porsche/camera and original input state");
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
}
#endif
