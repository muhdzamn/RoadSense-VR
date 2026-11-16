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
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class PorscheGlobalPlayCheck
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", Output = "Logs/DrivingPorsche/global-play-validation.json", Prefix = "PorscheGlobalPlayCheck.";
    [Serializable] sealed class Report
    {
        public string status = "pending", startedUtc, finishedUtc;
        public bool passed, cleanupVerified, entryFirstPerson, spawnSettled, cockpitCaptureWritten, chaseCaptureWritten, stationaryCaptureWritten, movingCaptureWritten, brakingCaptureWritten;
        public bool straightDrivingVerified, smoothAccelerationVerified, maximumSpeedVerified, normalSteeringVerified, sharpSteeringVerified, hardBrakingVerified, steeringBrakingVerified, reverseVerified;
        public bool firstPersonAligned, thirdPersonAligned, cameraToggleVerified, repeatedToggleVerified, cameraPhysicsUnaffected, cameraScenarioUnaffected, cameraCountsVerified, freePlayVerified, newScenarioFirstPerson, reverseCameraDefault, reverseCameraSwitchVerified, pedestrianCameraDefault, pedestrianCameraSwitchVerified;
        public bool mirrorsFirstPerson, mirrorsHiddenThirdPerson, mirrorsReturnFirstPerson, mirrorViewsOriented, mirrorCapturesWritten, freePlayMirrorsVerified, reverseMirrorsVerified, pedestrianMirrorsVerified, mirrorPerformanceVerified, raisedCockpitVerified, verticalStabilityVerified;
        public float maximumSpeedKmh, timeTo40Kmh, normalSteerYaw, sharpSteerYaw, maximumTiltDegrees, brakingStartSpeed, brakingStopSpeed, brakingDistance, brakingSeconds, reverseMaximumSpeedKmh, reverseSignedSpeed;
        public float centerOfMassY, angularDamping, sidewaysStiffness, antiRollStiffness, suspensionSpring, suspensionDamper, currentTime, timeScale, phaseElapsed, currentSpeed;
        public int cameraCount, audioListenerCount, phase;
        public float eyeBodyHeightMin = float.MaxValue, eyeBodyHeightMax = float.MinValue, eyeWorldYMin = float.MaxValue, eyeWorldYMax = float.MinValue, eyeBodyHeightRange, eyeWheelHeightMin = float.MaxValue, eyeWheelHeightMax = float.MinValue, eyeWheelHeightRange, maxCockpitVerticalError;
        public List<string> failures = new List<string>(), runtimeErrors = new List<string>(), states = new List<string>();
    }
    static Report report;
    static EmergencyBrakingScenario scenario;
    static ScenarioSelectionSystem menu;
    static BeginnerPorsche player;
    static int phase, stage;
    static float phaseStart, stageStart, initialYaw, initialSpeed, maximumTilt, maximumReverseSpeed, minimumForwardSpeed, stableSpeedTime, peakSharpYaw;
    static double deadline;
    static bool initialized, startupFallback, writing, inputConfigured, cameraScenarioPrepared;
    static Vector3 initialPosition;
    static EmergencyBrakingScenario.Phase scenarioPhaseBeforeToggle;
    static Keyboard keyboard, previousKeyboard;
    static InputSettings originalSettings, testSettings;
    static Key[] keys = Array.Empty<Key>();
    static HideFlags originalFlags;
    static bool originalBackground;
    static bool Pending => SessionState.GetBool(Prefix + "pending", false);

    static PorscheGlobalPlayCheck()
    {
        EditorApplication.playModeStateChanged += Mode; EditorApplication.update += Tick; Application.logMessageReceived += Log;
        if (Pending) { try { report = JsonUtility.FromJson<Report>(SessionState.GetString(Prefix + "report", "")); } catch { } report ??= new Report(); deadline = EditorApplication.timeSinceStartup + 180; }
    }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Pending) throw new InvalidOperationException("Idle Edit mode required");
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (SceneManager.sceneCount != 1 || scene.isDirty) throw new InvalidOperationException("Saved Driving scene required");
        report = new Report { startedUtc = DateTime.UtcNow.ToString("o") }; initialized = startupFallback = false;
        Directory.CreateDirectory(Path.GetDirectoryName(Output)); SessionState.SetBool(Prefix + "pending", true); deadline = EditorApplication.timeSinceStartup + 180; Persist(); Debug.Log("PorscheGlobal Run requesting Play"); EditorApplication.isPlaying = true;
    }
    static void Mode(PlayModeStateChange state)
    {
        if (!Pending) return;
        report.states.Add(state + " status=" + report.status + " playing=" + EditorApplication.isPlayingOrWillChangePlaymode); Debug.Log("PorscheGlobal mode " + report.states[report.states.Count - 1]); Persist();
        if (state == PlayModeStateChange.EnteredPlayMode) ConfigureInput();
        if (state == PlayModeStateChange.ExitingPlayMode && report.status == "running") { report.status = "cleaning"; Persist(); }
        else if (state == PlayModeStateChange.EnteredEditMode && report.status == "cleaning") Cleanup(); else Persist();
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
            report.phase = phase; report.currentTime = Time.time; report.timeScale = Time.timeScale; report.phaseElapsed = Elapsed; report.currentSpeed = player ? player.SpeedKmh : -1f; UpdateStability();
            switch (phase)
            {
                case 0: SettleThen(1); break;
                case 1: Straight(); break;
                case 2: NormalSteering(); break;
                case 3: AccelerateForSharpSteering(); break;
                case 4: SharpSteering(); break;
                case 5: BrakeWhileSteering(); break;
                case 6: AccelerateForBraking(); break;
                case 7: HardBrake(); break;
                case 8: Reverse(); break;
                case 9: PrepareCameraToggle(); break;
                case 10: VerifyFirstToggleImmediate(); break;
                case 11: VerifyChase(); break;
                case 12: VerifyReturnToggleImmediate(); break;
                case 13: VerifyCockpitAndFreePlay(); break;
                case 14: VerifyFreePlayDefault(); break;
                case 15: VerifyReverseCamera(); break;
                case 16: VerifyPedestrianCamera(); break;
                case 17: VerifyPedestrianCameraSwitch(); break;
                case 18: VerifyReverseMirrors(); break;
                case 19: VerifyPedestrianMirrors(); break;
                case 20: VerifyFreePlayMirrors(); break;
            }
            Persist();
        }
        catch (Exception error) { Fail(error.ToString()); Finish(); }
    }

    static void InitializeRuntime()
    {
        if (Time.unscaledTime < 1f) return;
        scenario = UnityEngine.Object.FindAnyObjectByType<EmergencyBrakingScenario>(FindObjectsInactive.Include); player = scenario ? scenario.player : null; menu = UnityEngine.Object.FindAnyObjectByType<ScenarioSelectionSystem>(FindObjectsInactive.Include);
        if (!scenario || !player || !menu) return;
        var button = FindButton("Emergency Braking Button", false);
        if (!button && !startupFallback)
        {
            startupFallback = true; const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(ScenarioSelectionSystem).GetField("initialized", flags).SetValue(menu, true); typeof(ScenarioSelectionSystem).GetField("vehicle", flags).SetValue(menu, player); typeof(ScenarioSelectionSystem).GetField("timeScaleBeforeMenu", flags).SetValue(menu, Time.timeScale);
            menu.SendMessage("BuildInterface", SendMessageOptions.RequireReceiver); menu.SendMessage("EnterScenarioSelection", SendMessageOptions.RequireReceiver); button = FindButton("Emergency Braking Button", false);
        }
        if ((!button || !button.interactable) && Time.unscaledTime < 5f) return;
        Require(button && button.interactable, "Emergency menu unavailable"); if (!button) { Finish(); return; }
        button.onClick.Invoke(); report.entryFirstPerson = player.IsFirstPerson; Require(report.entryFirstPerson, "New scenario did not default to cockpit");
        scenario.DisarmScenario(); player.enabled = true; PlaceCar(scenario.playerStart.position, scenario.playerStart.rotation); report.status = "running"; initialized = true; phase = stage = 0; phaseStart = stageStart = Time.time; SetKeys(); Persist();
    }

    static void Straight()
    {
        if (!Ready()) return;
        SetKeys(Key.W); report.maximumSpeedKmh = Mathf.Max(report.maximumSpeedKmh, player.SpeedKmh);
        if (player.SpeedKmh >= 40f && !report.movingCaptureWritten) report.movingCaptureWritten = Capture("visibility-maxspeed.png");
        if (player.SpeedKmh >= 40f && report.timeTo40Kmh <= 0f) report.timeTo40Kmh = StageElapsed;
        stableSpeedTime = player.SpeedKmh >= 40f ? stableSpeedTime + Time.deltaTime : 0f;
        if (StageElapsed < 10f && stableSpeedTime < 2f) return;
        SetKeys(); report.smoothAccelerationVerified = report.timeTo40Kmh > 1.5f && report.timeTo40Kmh < 8.5f;
        report.maximumSpeedVerified = report.maximumSpeedKmh >= 40f && report.maximumSpeedKmh <= 50f;
        report.straightDrivingVerified = report.maximumSpeedVerified && maximumTilt < 12f && Mathf.Abs(Mathf.DeltaAngle(initialYaw, player.transform.eulerAngles.y)) < 8f;
        Require(report.smoothAccelerationVerified, "Acceleration to 40 km/h invalid: " + report.timeTo40Kmh); Require(report.straightDrivingVerified, "Straight driving speed/stability invalid: " + Diagnostics()); ResetForNext(2);
    }
    static void NormalSteering()
    {
        if (!Ready()) return;
        SetKeys(Key.W, Key.D); if (StageElapsed < .65f) return;
        report.normalSteerYaw = Mathf.Abs(Mathf.DeltaAngle(initialYaw, player.transform.eulerAngles.y)); SetKeys();
        report.normalSteeringVerified = player.SpeedKmh > 3f && report.normalSteerYaw > 4f && report.normalSteerYaw < 100f && maximumTilt < 20f;
        Require(report.normalSteeringVerified, "Normal steering invalid: " + Diagnostics()); ResetForNext(3);
    }
    static void AccelerateForSharpSteering()
    {
        if (!Ready()) return;
        SetKeys(Key.W); if (player.SpeedKmh < 14f && StageElapsed < 9f) return;
        Require(player.SpeedKmh >= 12f, "Could not reach sharp-steering test speed"); BeginMeasurement(); Next(4, false);
    }
    static void SharpSteering()
    {
        SetKeys(Key.W, Key.D);
        peakSharpYaw = Mathf.Max(peakSharpYaw, Mathf.Abs(Mathf.DeltaAngle(initialYaw, player.transform.eulerAngles.y)));
        if (StageElapsed < 1.2f) return;
        report.sharpSteerYaw = peakSharpYaw;
        report.sharpSteeringVerified = report.sharpSteerYaw > 5f && report.sharpSteerYaw < 150f && maximumTilt < 30f && player.transform.up.y > .7f;
        Require(report.sharpSteeringVerified, "Sharp steering invalid: " + Diagnostics()); initialSpeed = player.SpeedKmh; BeginMeasurement(false); Next(5, false);
    }
    static void BrakeWhileSteering()
    {
        SetKeys(Key.Space, Key.D); if (StageElapsed < 1.5f) return;
        SetKeys(); report.steeringBrakingVerified = player.SpeedKmh < initialSpeed * .8f && player.transform.up.y > .7f && maximumTilt < 30f;
        Require(report.steeringBrakingVerified, "Braking while steering invalid: " + Diagnostics()); ResetForNext(6);
    }
    static void AccelerateForBraking()
    {
        if (!Ready()) return;
        SetKeys(Key.W); if (player.SpeedKmh < 38f && StageElapsed < 10f) return;
        Require(player.SpeedKmh >= 35f, "Could not reach braking test speed"); report.brakingStartSpeed = player.SpeedKmh; initialPosition = player.Body.position; BeginMeasurement(false); SetKeys(Key.Space); Next(7, false);
    }
    static void HardBrake()
    {
        SetKeys(Key.Space); if (StageElapsed > .25f && !report.brakingCaptureWritten) report.brakingCaptureWritten = Capture("visibility-braking.png"); if (player.SpeedKmh > 1.5f && StageElapsed < 7f) return;
        report.brakingStopSpeed = player.SpeedKmh; report.brakingSeconds = StageElapsed; report.brakingDistance = Horizontal(initialPosition, player.Body.position); SetKeys();
        report.hardBrakingVerified = report.brakingStopSpeed < 2f && report.brakingDistance > 1f && report.brakingDistance < 35f && report.brakingSeconds < 7f && maximumTilt < 20f && player.transform.up.y > .8f;
        Require(report.hardBrakingVerified, "Hard braking invalid: " + Diagnostics()); ResetForNext(8);
    }
    static void Reverse()
    {
        if (!Ready()) return;
        SetKeys(Key.S); maximumReverseSpeed = Mathf.Max(maximumReverseSpeed, player.SpeedKmh); minimumForwardSpeed = Mathf.Min(minimumForwardSpeed, player.ForwardSpeed);
        if (StageElapsed < 4f) return;
        SetKeys(); report.reverseMaximumSpeedKmh = maximumReverseSpeed; report.reverseSignedSpeed = minimumForwardSpeed;
        report.reverseVerified = minimumForwardSpeed < -.5f && maximumReverseSpeed > 2f && maximumReverseSpeed <= 15.5f && !player.ReverseGearSelected && maximumTilt < 15f;
        Require(report.reverseVerified, "Reverse control invalid: " + Diagnostics()); ResetForNext(9);
    }
    static void PrepareCameraToggle()
    {
        if (!Ready()) return;
        if (!cameraScenarioPrepared) { scenario.StartScenario(); player.ResetCameraToFirstPerson(); cameraScenarioPrepared = true; stageStart = Time.time; SetKeys(Key.W); return; }
        SetKeys(Key.W); if (player.SpeedKmh < 12f && StageElapsed < 6f) return;
        Require(player.SpeedKmh > 8f && player.IsFirstPerson, "Camera test did not reach moving cockpit state");
        scenarioPhaseBeforeToggle = scenario.CurrentPhase; initialPosition = player.Body.position; initialSpeed = player.SpeedKmh; SetKeys(Key.W, Key.C); Next(10, false);
    }
    static void VerifyFirstToggleImmediate()
    {
        SetKeys(Key.W); report.cameraToggleVerified = !player.IsFirstPerson;
        report.cameraPhysicsUnaffected = Mathf.Abs(player.SpeedKmh - initialSpeed) < 4f && Vector3.Distance(initialPosition, player.Body.position) < 3f && player.Body.linearVelocity.magnitude > .1f;
        report.cameraScenarioUnaffected = scenario.CurrentPhase == scenarioPhaseBeforeToggle && scenario.CurrentPhase != EmergencyBrakingScenario.Phase.Result;
        Require(report.cameraToggleVerified && report.cameraPhysicsUnaffected && report.cameraScenarioUnaffected, "C affected gameplay or failed first toggle"); Next(11, false);
    }
    static void VerifyChase()
    {
        SetKeys(Key.W); if (StageElapsed < .48f) return;
        float distance = Vector3.Distance(player.followCamera.transform.position, player.thirdPersonCameraPoint.position);
        report.thirdPersonAligned = !player.CameraTransitioning && distance < 1.5f; report.chaseCaptureWritten = Capture("global-chase.png");
        report.mirrorsHiddenThirdPerson = !player.MirrorsVisible && !player.mirrorUiRoot.activeSelf && !player.leftMirrorCamera.enabled && !player.rightMirrorCamera.enabled;
        report.cameraCountsVerified = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 3 && UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled) == 1;
        Require(report.thirdPersonAligned, "Chase camera did not settle; distance=" + distance); Require(report.chaseCaptureWritten && report.cameraCountsVerified && report.mirrorsHiddenThirdPerson, "Chase capture/camera count/mirror hiding failed"); SetKeys(Key.W, Key.C); Next(12, false);
    }
    static void VerifyReturnToggleImmediate()
    {
        SetKeys(Key.W); report.repeatedToggleVerified = player.IsFirstPerson; Require(report.repeatedToggleVerified, "Second C toggle failed"); Next(13, false);
    }
    static void VerifyCockpitAndFreePlay()
    {
        SetKeys(Key.W); if (StageElapsed < .48f) return;
        report.firstPersonAligned = !player.CameraTransitioning && Vector3.Distance(player.followCamera.transform.position, player.firstPersonCameraPoint.position) < .12f;
        report.cockpitCaptureWritten = Capture("global-cockpit.png");
        report.mirrorsReturnFirstPerson = player.MirrorsVisible;
        report.mirrorCapturesWritten = CaptureMirror(player.leftMirrorCamera.targetTexture, "left-mirror.png") && CaptureMirror(player.rightMirrorCamera.targetTexture, "right-mirror.png");
        CaptureWithMirrorUi("cockpit-with-mirrors.png");
        Require(report.firstPersonAligned && report.cockpitCaptureWritten && report.mirrorsReturnFirstPerson && report.mirrorCapturesWritten, "Cockpit/mirror alignment or captures failed");
        SetKeys(); player.ToggleCameraView(); Next(14, false);
    }
    static void VerifyFreePlayDefault()
    {
        if (StageElapsed < .45f) return;
        Require(!player.IsFirstPerson, "Could not prepare third-person default-reset test"); scenario.DisarmScenario(); scenario.ChangeScenario();
        var free = FindButton("Free Play Button", true); free.onClick.Invoke();
        report.freePlayVerified = menu.State == ScenarioSelectionSystem.ScenarioState.FreePlay && player.enabled && !player.Body.isKinematic && Time.timeScale > .9f;
        report.newScenarioFirstPerson = player.IsFirstPerson; Require(report.freePlayVerified && report.newScenarioFirstPerson, "Free Play/default camera failed"); Next(20, false);
    }
    static void VerifyReverseCamera()
    {
        var reverse = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include); reverse.ChangeScenario();
        FindButton("Reverse Parking Button", true).onClick.Invoke(); report.reverseCameraDefault = menu.State == ScenarioSelectionSystem.ScenarioState.ReverseParking && player.IsFirstPerson;
        Require(report.reverseCameraDefault, "Reverse Parking did not start in cockpit view"); Next(18, false);
    }
    static void VerifyPedestrianCamera()
    {
        if (StageElapsed < .45f) return;
        report.reverseCameraSwitchVerified = menu.State == ScenarioSelectionSystem.ScenarioState.ReverseParking && !player.IsFirstPerson && !player.CameraTransitioning;
        Require(report.reverseCameraSwitchVerified, "Reverse Parking camera switch failed");
        var reverse = UnityEngine.Object.FindAnyObjectByType<ReverseParkingScenario>(FindObjectsInactive.Include); reverse.ChangeScenario();
        FindButton("Pedestrian Crossing Button", true).onClick.Invoke(); report.pedestrianCameraDefault = menu.State == ScenarioSelectionSystem.ScenarioState.PedestrianCrossing && player.IsFirstPerson;
        Require(report.pedestrianCameraDefault, "Pedestrian Crossing did not start in cockpit view"); Next(19, false);
    }
    static void VerifyPedestrianCameraSwitch()
    {
        if (StageElapsed < .45f) return;
        report.pedestrianCameraSwitchVerified = menu.State == ScenarioSelectionSystem.ScenarioState.PedestrianCrossing && !player.IsFirstPerson && !player.CameraTransitioning;
        Require(report.pedestrianCameraSwitchVerified, "Pedestrian Crossing camera switch failed"); Finish();
    }
    static void VerifyFreePlayMirrors()
    {
        if (StageElapsed < .25f) return; report.freePlayMirrorsVerified = player.MirrorsVisible; Require(report.freePlayMirrorsVerified, "Free Play mirrors not visible in cockpit view"); Next(15);
    }
    static void VerifyReverseMirrors()
    {
        if (StageElapsed < .25f) return; report.reverseMirrorsVerified = player.MirrorsVisible; Require(report.reverseMirrorsVerified, "Reverse Parking mirrors not visible in cockpit view"); player.ToggleCameraView(); Next(16, false);
    }
    static void VerifyPedestrianMirrors()
    {
        if (StageElapsed < .25f) return; report.pedestrianMirrorsVerified = player.MirrorsVisible; Require(report.pedestrianMirrorsVerified, "Pedestrian Crossing mirrors not visible in cockpit view"); player.ToggleCameraView(); Next(17, false);
    }

    static bool Ready()
    {
        if (stage == 0) { if (Elapsed < .85f) return false; BeginMeasurement(); }
        return true;
    }
    static void SettleThen(int next)
    {
        if (Elapsed < 1.5f) return;
        report.spawnSettled = player.wheels.Count(w => w && w.isGrounded) >= 3 && player.SpeedKmh < 2f; Require(report.spawnSettled, "Spawn did not settle"); CaptureRuntimePhysics();
        report.mirrorViewsOriented = MirrorViewsOriented(); report.mirrorsFirstPerson = player.MirrorsVisible && report.mirrorViewsOriented; report.mirrorPerformanceVerified = MirrorPerformance(); report.raisedCockpitVerified = player.firstPersonCameraPoint && player.firstPersonCameraPoint.localPosition.y >= 1.059f;
        report.stationaryCaptureWritten = Capture("visibility-stationary.png"); ResetForNext(next);
    }
    static void CaptureRuntimePhysics()
    {
        report.centerOfMassY = player.Body.centerOfMass.y; report.angularDamping = player.Body.angularDamping; report.sidewaysStiffness = player.wheels[0].sidewaysFriction.stiffness; report.antiRollStiffness = player.antiRollStiffness; report.suspensionSpring = player.wheels[0].suspensionSpring.spring; report.suspensionDamper = player.wheels[0].suspensionSpring.damper;
    }
    static void UpdateStability()
    {
        if (!player) return; float tilt = Vector3.Angle(player.transform.up, Vector3.up); maximumTilt = Mathf.Max(maximumTilt, tilt); report.maximumTiltDegrees = Mathf.Max(report.maximumTiltDegrees, tilt);
        if (stage == 1 && phase >= 1 && phase <= 8 && player.IsFirstPerson && !player.CameraTransitioning && player.followCamera)
        {
            float eyeY = player.followCamera.transform.position.y, wheelY = 0f; foreach (var wheel in player.wheels) { wheel.GetWorldPose(out var position, out var rotation); wheelY += position.y; } wheelY *= .25f;
            float bodyHeight = eyeY - player.Body.position.y, wheelHeight = eyeY - wheelY;
            report.eyeBodyHeightMin = Mathf.Min(report.eyeBodyHeightMin, bodyHeight); report.eyeBodyHeightMax = Mathf.Max(report.eyeBodyHeightMax, bodyHeight);
            report.eyeWheelHeightMin = Mathf.Min(report.eyeWheelHeightMin, wheelHeight); report.eyeWheelHeightMax = Mathf.Max(report.eyeWheelHeightMax, wheelHeight);
            report.maxCockpitVerticalError = Mathf.Max(report.maxCockpitVerticalError, player.CockpitVerticalError);
            report.eyeWorldYMin = Mathf.Min(report.eyeWorldYMin, eyeY); report.eyeWorldYMax = Mathf.Max(report.eyeWorldYMax, eyeY);
        }
        Require(float.IsFinite(player.Body.position.x) && player.Body.position.y > -10f, "Vehicle fell or produced invalid transform");
    }
    static void BeginMeasurement(bool resetTilt = true)
    {
        stage = 1; stageStart = Time.time; initialYaw = player.transform.eulerAngles.y; initialPosition = player.Body.position; if (resetTilt) maximumTilt = 0f;
    }
    static void ResetForNext(int next)
    {
        SetKeys(); PlaceCar(scenario.playerStart.position, scenario.playerStart.rotation); maximumReverseSpeed = 0f; minimumForwardSpeed = 0f; stableSpeedTime = 0f; peakSharpYaw = 0f; cameraScenarioPrepared = false; phase = next; stage = 0; phaseStart = stageStart = Time.time;
    }
    static void Next(int next, bool resetStage = true) { phase = next; phaseStart = Time.time; if (resetStage) { stage = 0; stageStart = Time.time; } else stageStart = Time.time; }
    static float Elapsed => Time.time - phaseStart;
    static float StageElapsed => Time.time - stageStart;
    static void PlaceCar(Vector3 position, Quaternion rotation)
    {
        player.Body.isKinematic = false; player.Body.linearVelocity = player.Body.angularVelocity = Vector3.zero; player.Body.position = position; player.Body.rotation = rotation; player.transform.SetPositionAndRotation(position, rotation); foreach (var wheel in player.wheels) { wheel.motorTorque = 0f; wheel.brakeTorque = 2200f; wheel.steerAngle = 0f; } Physics.SyncTransforms();
    }
    static Button FindButton(string name, bool required) { var button = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b && b.gameObject.scene.IsValid() && b.name == name); if (required && !button) throw new InvalidOperationException("Missing button " + name); return button; }
    static bool Capture(string filename)
    {
        var camera = player.followCamera; if (!camera) return false; var texture = new RenderTexture(1280, 720, 24); var previous = RenderTexture.active;
        try { camera.targetTexture = texture; camera.Render(); RenderTexture.active = texture; var image = new Texture2D(1280, 720, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes("Logs/DrivingPorsche/" + filename, image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image); return true; }
        catch (Exception error) { Fail("Capture failed: " + error.Message); return false; }
        finally { camera.targetTexture = null; RenderTexture.active = previous; texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
    }
    static bool CaptureWithMirrorUi(string filename)
    {
        var camera = player.followCamera; var canvas = player.mirrorUiRoot ? player.mirrorUiRoot.GetComponent<Canvas>() : null; if (!camera || !canvas) return false;
        var texture = new RenderTexture(1280, 720, 24); var previous = RenderTexture.active; var mode = canvas.renderMode; var worldCamera = canvas.worldCamera; float planeDistance = canvas.planeDistance; Texture2D image = null;
        try
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .15f; Canvas.ForceUpdateCanvases();
            camera.targetTexture = texture; camera.Render(); RenderTexture.active = texture; image = new Texture2D(1280, 720, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes("Logs/DrivingPorsche/" + filename, image.EncodeToPNG()); return true;
        }
        catch (Exception error) { Fail("Mirror UI capture failed: " + error.Message); return false; }
        finally { canvas.renderMode = mode; canvas.worldCamera = worldCamera; canvas.planeDistance = planeDistance; camera.targetTexture = null; RenderTexture.active = previous; texture.Release(); UnityEngine.Object.DestroyImmediate(texture); if (image) UnityEngine.Object.DestroyImmediate(image); }
    }
    static bool MirrorViewsOriented()
    {
        if (!player.leftMirrorCamera || !player.rightMirrorCamera) return false;
        Vector3 left = player.transform.InverseTransformDirection(player.leftMirrorCamera.transform.forward), right = player.transform.InverseTransformDirection(player.rightMirrorCamera.transform.forward);
        return left.z < -.75f && left.x < -.2f && right.z < -.75f && right.x > .2f && Vector3.Distance(player.leftMirrorCamera.transform.position, player.leftMirrorPoint.position) < .01f && Vector3.Distance(player.rightMirrorCamera.transform.position, player.rightMirrorPoint.position) < .01f;
    }
    static bool MirrorPerformance()
    {
        var cameras = new[] { player.leftMirrorCamera, player.rightMirrorCamera };
        return cameras.All(c => c && c.targetTexture && c.targetTexture.width == 384 && c.targetTexture.height == 192 && c.farClipPlane <= 80f && !c.allowHDR && !c.allowMSAA && !c.GetComponent<AudioListener>() && c.GetComponent<UniversalAdditionalCameraData>() && !c.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing && !c.GetComponent<UniversalAdditionalCameraData>().renderShadows);
    }
    static bool CaptureMirror(RenderTexture texture, string filename)
    {
        if (!texture || !texture.IsCreated()) return false; var previous = RenderTexture.active;
        try { RenderTexture.active = texture; var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); image.Apply(); File.WriteAllBytes("Logs/DrivingPorsche/" + filename, image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image); return true; }
        catch (Exception error) { Fail("Mirror capture failed: " + error.Message); return false; }
        finally { RenderTexture.active = previous; }
    }
    static string Diagnostics() => "speed=" + player.SpeedKmh + " yaw=" + Mathf.DeltaAngle(initialYaw, player.transform.eulerAngles.y) + " tilt=" + maximumTilt + " pos=" + player.Body.position;
    static float Horizontal(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static void Fail(string message) { if (report != null && !report.failures.Contains(message)) report.failures.Add(message); }
    static void Finish()
    {
        if (report == null || report.status == "cleaning" || report.status == "complete") return;
        SetKeys(); ReleaseInput(); report.status = "cleaning"; Persist(); EditorApplication.isPlaying = false;
    }
    static void Cleanup()
    {
        if (writing) return;
        ReleaseInput(); report.cleanupVerified = !EditorApplication.isPlaying && SceneManager.GetActiveScene().path == ScenePath && !SceneManager.GetActiveScene().isDirty;
        report.finishedUtc = DateTime.UtcNow.ToString("o");
        report.eyeBodyHeightRange = report.eyeBodyHeightMax - report.eyeBodyHeightMin; report.eyeWheelHeightRange = report.eyeWheelHeightMax - report.eyeWheelHeightMin; report.verticalStabilityVerified = report.maxCockpitVerticalError < .025f;
        bool all = report.entryFirstPerson && report.spawnSettled && report.straightDrivingVerified && report.smoothAccelerationVerified && report.maximumSpeedVerified && report.normalSteeringVerified && report.sharpSteeringVerified && report.steeringBrakingVerified && report.hardBrakingVerified && report.reverseVerified && report.cameraToggleVerified && report.repeatedToggleVerified && report.cameraPhysicsUnaffected && report.cameraScenarioUnaffected && report.firstPersonAligned && report.thirdPersonAligned && report.cameraCountsVerified && report.cockpitCaptureWritten && report.chaseCaptureWritten && report.stationaryCaptureWritten && report.movingCaptureWritten && report.brakingCaptureWritten && report.freePlayVerified && report.newScenarioFirstPerson && report.reverseCameraDefault && report.reverseCameraSwitchVerified && report.pedestrianCameraDefault && report.pedestrianCameraSwitchVerified && report.mirrorsFirstPerson && report.mirrorsHiddenThirdPerson && report.mirrorsReturnFirstPerson && report.mirrorViewsOriented && report.mirrorCapturesWritten && report.freePlayMirrorsVerified && report.reverseMirrorsVerified && report.pedestrianMirrorsVerified && report.mirrorPerformanceVerified && report.raisedCockpitVerified && report.verticalStabilityVerified && report.cleanupVerified;
        report.passed = all && report.failures.Count == 0 && report.runtimeErrors.Count == 0; report.status = report.passed ? "passed" : "failed";
        SessionState.SetBool(Prefix + "pending", false); Persist();
    }
    static void Persist()
    {
        if (report == null || writing) return; writing = true;
        try { string json = JsonUtility.ToJson(report, true); SessionState.SetString(Prefix + "report", json); File.WriteAllText(Output, json); } finally { writing = false; }
    }
    static void Log(string condition, string stack, LogType type) { if (Pending && report != null && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)) { report.runtimeErrors.Add(condition + "\n" + stack); Persist(); } }
    static void ConfigureInput()
    {
        if (inputConfigured) return;
        originalSettings = InputSystem.settings; originalFlags = originalSettings.hideFlags; originalBackground = Application.runInBackground; previousKeyboard = Keyboard.current;
        testSettings = UnityEngine.Object.Instantiate(originalSettings); originalSettings.hideFlags = HideFlags.DontSave; InputSystem.settings = testSettings;
        testSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate; testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; Application.runInBackground = true;
        keyboard = InputSystem.AddDevice<Keyboard>("PorscheGlobalPlayCheckKeyboard"); keyboard.MakeCurrent(); InputSystem.onBeforeUpdate += QueueInput; inputConfigured = true;
    }
    static void QueueInput()
    {
        if (keyboard == null || !keyboard.added || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
    }
    static void SetKeys(params Key[] requested) { keys = requested ?? Array.Empty<Key>(); }
    static void ReleaseInput()
    {
        if (!inputConfigured) return;
        InputSystem.onBeforeUpdate -= QueueInput; keys = Array.Empty<Key>(); if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard); keyboard = null;
        if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
        if (originalSettings) { InputSystem.settings = originalSettings; originalSettings.hideFlags = originalFlags; }
        Application.runInBackground = originalBackground; if (testSettings) UnityEngine.Object.DestroyImmediate(testSettings); originalSettings = testSettings = null; inputConfigured = false;
    }
}
#endif
