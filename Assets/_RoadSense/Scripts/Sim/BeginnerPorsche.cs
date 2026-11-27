using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace RoadSense.Sim
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BeginnerPorsche : MonoBehaviour
    {
        public WheelCollider[] wheels = new WheelCollider[4]; // FL, FR, RL, RR
        public Transform[] wheelVisuals = new Transform[4];
        public Camera followCamera;
        public Transform firstPersonCameraPoint, thirdPersonCameraPoint;
        public Camera leftMirrorCamera, rightMirrorCamera;
        public Transform leftMirrorPoint, rightMirrorPoint;
        public GameObject mirrorUiRoot;
        public RenderTexture leftMirrorTexture, rightMirrorTexture;
#if UNITY_WEBGL
        public bool MirrorsVisible => mirrorUiRoot && mirrorUiRoot.activeSelf && leftMirrorCamera && rightMirrorCamera;
#else
        public bool MirrorsVisible => mirrorUiRoot && mirrorUiRoot.activeSelf && leftMirrorCamera && leftMirrorCamera.enabled && rightMirrorCamera && rightMirrorCamera.enabled;
#endif
        public float CockpitHeightAboveWheels { get; private set; }
        public float CockpitVerticalError { get; private set; }
        [Range(.1f, 1f)] public float motorTorqueScale = 1f;
        public float antiRollStiffness;
        void StabilizeAxle(int left, int right)
        {
            var a=wheels[left]; var b=wheels[right];
            bool ga=a.GetGroundHit(out var ha), gb=b.GetGroundHit(out var hb);
            float ta=ga?(-a.transform.InverseTransformPoint(ha.point).y-a.radius)/a.suspensionDistance:1f;
            float tb=gb?(-b.transform.InverseTransformPoint(hb.point).y-b.radius)/b.suspensionDistance:1f;
            float force=(ta-tb)*antiRollStiffness;
            if(ga) Body.AddForceAtPosition(a.transform.up*-force,a.transform.position);
            if(gb) Body.AddForceAtPosition(b.transform.up*force,b.transform.position);
        }
        public GameObject[] brakeLights = Array.Empty<GameObject>();

        // ---- Anti-pitch: keep the car level when braking / accelerating ----
        // Like antiRollStiffness (left/right), but front/back: when the front suspension is more
        // compressed than the rear (nose dives, rear lifts), push the front up and the rear down.
        // The two forces are equal and opposite, so the car's speed and stopping distance do not
        // change. It compares suspension travel, not the world angle, so the car still follows
        // ramps and slopes.
        [Header("Keep body level (anti-pitch)")]
        [Tooltip("Force per unit of front/rear suspension difference. 0 = off.")]
        public float antiPitchStiffness = 30000f;
        [Tooltip("Damps any remaining nose up/down rocking (1/s).")]
        public float pitchDamping = 12f;

        static float SuspensionTravel(WheelCollider w, out bool grounded)
        {
            grounded = w.GetGroundHit(out var hit);
            // 0 = fully compressed, 1 = fully extended (same formula as StabilizeAxle)
            return grounded ? (-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance : 1f;
        }

        void StabilizePitch()
        {
            float fl = SuspensionTravel(wheels[0], out _), fr = SuspensionTravel(wheels[1], out _);
            float rl = SuspensionTravel(wheels[2], out _), rr = SuspensionTravel(wheels[3], out _);
            // No "grounded" check: if the rear wheels lift off (travel = 1) the rear is pushed back down.
            if (antiPitchStiffness > 0f)
            {
                // > 0 when the nose is up, < 0 when the nose dives (braking).
                float force = ((fl + fr) - (rl + rr)) * .5f * antiPitchStiffness;
                Vector3 up = transform.up;
                Body.AddForceAtPosition(up * (-force * .5f), wheels[0].transform.position);
                Body.AddForceAtPosition(up * (-force * .5f), wheels[1].transform.position);
                Body.AddForceAtPosition(up * (force * .5f), wheels[2].transform.position);
                Body.AddForceAtPosition(up * (force * .5f), wheels[3].transform.position);
            }
            // Remove nose up/down spin speed (not yaw or roll).
            Vector3 right = transform.right;
            float pitchRate = Vector3.Dot(Body.angularVelocity, right);
            Body.AddTorque(right * (-pitchRate * pitchDamping), ForceMode.Acceleration);
        }
        public Rigidbody Body => cachedBody ? cachedBody : cachedBody = GetComponent<Rigidbody>();
        Rigidbody cachedBody;
        public bool IsConfigured => Body && wheels != null && wheels.Length == 4 && wheelVisuals != null && wheelVisuals.Length == 4 && followCamera;
        public float SpeedKmh => Body ? Body.linearVelocity.magnitude * 3.6f : 0;
        public float ForwardSpeed => Body ? Vector3.Dot(Body.linearVelocity, transform.forward) : 0;
        public bool BrakeInputActive => braking || wheelBrake > InputDeadzone || accelerationInput * ForwardSpeed < -.3f;
        public float Drive { get; private set; }
        public float Steering { get; private set; }
        public bool ReverseGearSelected { get; private set; }
        public bool NeutralSelected { get; private set; } // only reachable with the wheel's gear buttons
        public string GearLabel => ReverseGearSelected ? "R" : NeutralSelected ? "N" : "D";
        public bool IsFirstPerson => cockpit;
        public bool CameraTransitioning => cameraTransition < 1f;
        bool HeadsetControlsCamera
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                // Browser: the WebXR display subsystem may be loaded even on a flat screen, so only an
                // immersive session counts. WebXRCarRig then moves the camera instead of this script.
                return RoadSense.XRBridge.WebXRBridge.InImmersiveVR;
#else
                if (XRSettings.enabled) return true;
                if (!followCamera) return false;
                foreach (var component in followCamera.GetComponents<MonoBehaviour>())
                {
                    if (!component) continue;
                    string type = component.GetType().FullName;
                    if (type.Contains("TrackedPoseDriver") || type.Contains("XROrigin") || type.Contains("OVR")) return true;
                }
                return false;
#endif
            }
        }
        /// <summary>Set by WebXRCarRig: keep rendering the mirror cameras while a headset drives the camera.</summary>
        [System.NonSerialized] public bool mirrorsInHeadset;
        /// <summary>Seconds between mirror renders in WebGL (WebXRCarRig makes this slower in VR).</summary>
        [System.NonSerialized] public float mirrorRefreshSeconds = .15f;
        const float ForwardSpeedLimitKmh = 45f;
        const float ReverseSpeedLimitKmh = 12f;
        const float DriveMotorTorque = 320f;
        const float CameraTransitionSeconds = .35f;

        const float InputDeadzone = .05f;
        const float IdleBrakeTorque = 2200f;
        const float ManualBrakeTorque = 3000f;
        float driveInput, steerInput, accelerationInput;
        float wheelBrake;   // analog brake pedal 0..1 from the steering wheel (keyboard brake stays on/off)
        bool usingWheel;    // true while steering comes from a physical wheel (no steering smoothing)
        RoadSense.Hardware.WheelInput wheelInput;
        bool braking, cockpit = true;
        Vector3 spawn, cameraVelocity, transitionStartPosition;
        Quaternion heading, transitionStartRotation;
        float cameraTransition = 1f, stableCockpitY, cockpitYVelocity, cockpitOffsetAboveWheels;
        bool cockpitHeightInitialized;
#if UNITY_WEBGL
        float nextMirrorRefresh;
#endif

        void Awake()
        {
            cachedBody = GetComponent<Rigidbody>();
            if (wheels == null || wheels.Length != 4 || wheelVisuals == null || wheelVisuals.Length != 4 || !followCamera)
            { Debug.LogError("Porsche requires four wheels, four visuals and a camera.", this); enabled = false; return; }
            for (int i = 0; i < 4; i++)
            {
                if (!wheels[i] || !wheelVisuals[i]) { Debug.LogError("Porsche wheel reference missing.", this); enabled = false; return; }
                var sideways = wheels[i].sidewaysFriction; sideways.stiffness = Mathf.Max(sideways.stiffness, 1.5f); wheels[i].sidewaysFriction = sideways;
                wheels[i].ConfigureVehicleSubsteps(5, 12, 15);
            }
            if (antiRollStiffness <= 0f) antiRollStiffness = 4500f;
            Body.mass = 1450;
            Body.centerOfMass = new Vector3(0, .22f, -.05f);
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.linearDamping = .05f;
            Body.angularDamping = 1.7f;
            Body.maxAngularVelocity = 3;
            spawn = Body.position; heading = Body.rotation;
            HoldStationary();
            // Steering wheel support (MOZA R3 etc). Creates the WheelInput + calibration screen if missing.
            wheelInput = RoadSense.Hardware.WheelInput.GetOrCreate();
        }

        void Start()
        {
            Drive = Steering = driveInput = steerInput = accelerationInput = 0;
            HoldStationary();
        }

        void OnEnable()
        {
            if (wheels != null && wheels.Length == 4) HoldStationary();
        }

        void OnDisable()
        {
            SetMirrorsActive(false);
            Drive = Steering = driveInput = steerInput = accelerationInput = 0;
            if (wheels != null) foreach (var w in wheels) if (w) { w.motorTorque = 0; w.brakeTorque = IdleBrakeTorque; }
        }

        void HoldStationary()
        {
            foreach (var w in wheels) if (w) { w.motorTorque = 0f; w.brakeTorque = IdleBrakeTorque; w.steerAngle = 0; }
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null && k.rKey.wasPressedThisFrame && SpeedKmh < 3f) { ReverseGearSelected = !ReverseGearSelected; NeutralSelected = false; }
            float forward = k != null && (k.wKey.isPressed || k.upArrowKey.isPressed) ? 1f : 0f;
            float backward = k != null && (k.sKey.isPressed || k.downArrowKey.isPressed) ? 1f : 0f;
            if (forward + backward > 0f) NeutralSelected = false; // keyboard has no N: driving keys leave N
            accelerationInput = forward - backward;
            if (Mathf.Abs(accelerationInput) < InputDeadzone) accelerationInput = 0f;
            driveInput = accelerationInput;
            steerInput = k == null ? 0 : (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
            braking = k != null && k.spaceKey.isPressed;
            ApplyWheelInput(k);
            if (Mathf.Abs(driveInput) < InputDeadzone) Drive = 0;
            if (k != null && k.cKey.wasPressedThisFrame) ToggleCameraView();
            foreach (var light in brakeLights) if (light) light.SetActive(BrakeInputActive);
        }

        // Mixes the steering wheel with the keyboard. Keyboard keys always win when pressed,
        // so the keyboard is the fallback when no wheel is connected / calibrated.
        void ApplyWheelInput(Keyboard k)
        {
            wheelBrake = 0f; usingWheel = false;
            var w = wheelInput;
            if (!w) return;
            if (w.IsCalibrating)
            {   // Calibration screen open: pressing pedals must not move the car.
                driveInput = accelerationInput = steerInput = 0f; braking = true; return;
            }
            if (!w.IsUsable) return; // no wheel or not calibrated -> keyboard only

            bool keyDrive = Mathf.Abs(accelerationInput) > 0f, keySteer = Mathf.Abs(steerInput) > 0f;
            // Gear lever as two buttons:  R  <->  N  <->  D
            if (w.GearUpPressed)
            {
                if (ReverseGearSelected) { ReverseGearSelected = false; NeutralSelected = true; } // R -> N
                else NeutralSelected = false;                                                     // N -> D
            }
            if (w.GearDownPressed)
            {
                if (!ReverseGearSelected && !NeutralSelected) NeutralSelected = true;             // D -> N
                else if (NeutralSelected && SpeedKmh < 3f) { NeutralSelected = false; ReverseGearSelected = true; } // N -> R (nearly stopped only)
            }
            // Reset is normally handled by ScenarioSelectionSystem (it knows the current scenario's spawn).
            if (w.ResetPressed && !RoadSense.Hardware.WheelInput.ResetHandledExternally) ResetVehicle();
            if (w.CameraPressed) ToggleCameraView();
            if (!keySteer && w.Config.steering.Bound) { steerInput = w.Steering; usingWheel = true; }
            if (!keyDrive)
            {
                // Throttle pedal drives in the selected direction (none in N). Pressing throttle in R
                // while still rolling forward counts as "oppose" in FixedUpdate and brakes first.
                float direction = NeutralSelected ? 0f : ReverseGearSelected ? -1f : 1f;
                accelerationInput = driveInput = w.Throttle * direction;
                if (Mathf.Abs(driveInput) < InputDeadzone) accelerationInput = driveInput = 0f;
            }
            if (!braking) wheelBrake = w.Brake;
            // Clutch (w.Clutch) is read and calibrated, but this car is automatic so it is unused.
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime, speed = ForwardSpeed;
            if(antiRollStiffness>0){StabilizeAxle(0,1);StabilizeAxle(2,3);}
            StabilizePitch(); // keep the nose level when braking / accelerating
            bool idle = Mathf.Abs(driveInput) < InputDeadzone;
            bool oppose = !idle && driveInput * speed < -.3f;
            bool pedalBrake = wheelBrake > InputDeadzone; // analog brake from the wheel pedal
            float desired = braking || pedalBrake || idle || oppose ? 0 : driveInput;
            Drive = Mathf.MoveTowards(Drive, desired, dt * 1.2f);
            if (idle) Drive = 0;
            // A real wheel is already smooth, so follow it directly; keyboard keeps its smoothing.
            Steering = usingWheel ? steerInput : Mathf.MoveTowards(Steering, steerInput, dt * 1.4f);
            float angle = Steering * Mathf.Lerp(30, 9, Mathf.InverseLerp(10, 45, SpeedKmh));
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                w.steerAngle = i < 2 ? angle : 0;
                // ponytail: modest all-wheel torque; no transmission, fuel or racing assists.
                float limit = Drive < 0 ? ReverseSpeedLimitKmh : ForwardSpeedLimitKmh;
                w.motorTorque = braking || pedalBrake || idle || oppose ? 0f : Drive * DriveMotorTorque * motorTorqueScale * Mathf.Clamp01((limit - SpeedKmh) / 5);
                w.brakeTorque = idle ? IdleBrakeTorque : braking || oppose ? ManualBrakeTorque : 0f;
                if (pedalBrake) w.brakeTorque = Mathf.Max(w.brakeTorque, wheelBrake * ManualBrakeTorque); // pedal = analog brake
            }
        }

        void LateUpdate()
        {
            float averageWheelY = 0f;
            for (int i = 0; i < 4; i++)
            {
                wheels[i].GetWorldPose(out var p, out var q);
                averageWheelY += p.y;
                wheelVisuals[i].SetPositionAndRotation(p, q);
            }
            averageWheelY *= .25f;
            if (HeadsetControlsCamera)
            {   // The headset (WebXRCarRig / VRRig) moves the camera. The WebXR rig still wants mirrors.
                if (mirrorsInHeadset) UpdateMirrors(Quaternion.Euler(0, transform.eulerAngles.y, 0)); else SetMirrorsActive(false);
                return;
            }
            var yaw = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            var focus = transform.position + Vector3.up * (cockpit ? 1f : .75f);
            Vector3 want;
            if (cockpit)
            {
                var mount = firstPersonCameraPoint ? firstPersonCameraPoint.position : transform.TransformPoint(new Vector3(-.36f, 1.06f, -.35f));
                if (!cockpitHeightInitialized) { cockpitOffsetAboveWheels = mount.y - averageWheelY; stableCockpitY = mount.y; cockpitYVelocity = 0f; cockpitHeightInitialized = true; }
                float targetCockpitY = averageWheelY + cockpitOffsetAboveWheels;
                stableCockpitY = Mathf.SmoothDamp(stableCockpitY, targetCockpitY, ref cockpitYVelocity, .03f);
                CockpitHeightAboveWheels = stableCockpitY - averageWheelY; CockpitVerticalError = Mathf.Abs(targetCockpitY - stableCockpitY);
                want = new Vector3(mount.x, stableCockpitY, mount.z);
            }
            else want = thirdPersonCameraPoint ? thirdPersonCameraPoint.position : transform.position + yaw * new Vector3(0, 3.2f, -7.6f);
            if (!cockpit)
            {
                var delta = want - focus; float distance = delta.magnitude;
                if (distance > .001f)
                    foreach (var h in Physics.SphereCastAll(focus, .25f, delta.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
                        if (h.rigidbody != Body) distance = Mathf.Min(distance, Mathf.Max(1.5f, h.distance - .2f));
                want = focus + delta.normalized * distance;
            }
            var rotation = cockpit ? yaw : Quaternion.LookRotation(focus - want, transform.up);
            if (cameraTransition < 1f)
            {
                cameraTransition = Mathf.MoveTowards(cameraTransition, 1f, Time.deltaTime / CameraTransitionSeconds);
                float blend = Mathf.SmoothStep(0f, 1f, cameraTransition);
                followCamera.transform.position = Vector3.Lerp(transitionStartPosition, want, blend);
                followCamera.transform.rotation = Quaternion.Slerp(transitionStartRotation, rotation, blend);
            }
            else
            {
                followCamera.transform.position = cockpit ? want : Vector3.SmoothDamp(followCamera.transform.position, want, ref cameraVelocity, .12f);
                followCamera.transform.rotation = Quaternion.Slerp(followCamera.transform.rotation, rotation, 1f - Mathf.Exp(-12f * Time.deltaTime));
            }
#if UNITY_WEBGL
            followCamera.nearClipPlane = cockpit ? .06f : .1f;
#else
            followCamera.nearClipPlane = cockpit ? .03f : .08f;
#endif
            UpdateMirrors(yaw);
        }

        void UpdateMirrors(Quaternion yaw)
        {
            SetMirrorsActive(cockpit && cameraTransition >= 1f);
            if (!MirrorsVisible) return;
            PositionMirror(leftMirrorCamera, leftMirrorPoint, yaw, -165f);
            PositionMirror(rightMirrorCamera, rightMirrorPoint, yaw, 165f);
#if UNITY_WEBGL
            if (Time.unscaledTime < nextMirrorRefresh) return;
            nextMirrorRefresh = Time.unscaledTime + mirrorRefreshSeconds;
            if (leftMirrorCamera) leftMirrorCamera.Render();
            if (rightMirrorCamera) rightMirrorCamera.Render();
#endif
        }
        static void PositionMirror(Camera camera, Transform point, Quaternion yaw, float angle)
        {
            if (!camera || !point) return;
            camera.transform.position = point.position;
            camera.transform.rotation = yaw * Quaternion.Euler(6f, angle, 0f);
        }
        void SetMirrorsActive(bool active)
        {
            if (mirrorUiRoot && mirrorUiRoot.activeSelf != active) mirrorUiRoot.SetActive(active);
#if UNITY_WEBGL
            if (active) nextMirrorRefresh = 0f;
            if (leftMirrorCamera) leftMirrorCamera.enabled = false;
            if (rightMirrorCamera) rightMirrorCamera.enabled = false;
#else
            if (leftMirrorCamera && leftMirrorCamera.enabled != active) leftMirrorCamera.enabled = active;
            if (rightMirrorCamera && rightMirrorCamera.enabled != active) rightMirrorCamera.enabled = active;
#endif
        }

        // In VR the switch is instant: WebXRCarRig sees IsFirstPerson change and does a short black fade.
        public void ToggleCameraView() { if (HeadsetControlsCamera) cockpit = !cockpit; else SetCameraView(!cockpit, false); }
        public void ResetCameraToFirstPerson() { if (HeadsetControlsCamera) cockpit = true; else SetCameraView(true, true); }
        void SetCameraView(bool firstPerson, bool immediate)
        {
            cockpit = firstPerson;
            if (immediate) { cameraTransition = 1f; cameraVelocity = Vector3.zero; cockpitHeightInitialized = false; return; }
            transitionStartPosition = followCamera.transform.position; transitionStartRotation = followCamera.transform.rotation; cameraTransition = 0f;
        }

        public void ResetVehicle()
        {
            Drive = Steering = driveInput = steerInput = accelerationInput = 0;
            ReverseGearSelected = false;
            NeutralSelected = false;
            braking = false;
            HoldStationary();
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Body.position = spawn; Body.rotation = heading;
            transform.SetPositionAndRotation(spawn, heading);
            ResetCameraToFirstPerson();
        }

        void OnApplicationFocus(bool focus) { if (!focus) { driveInput = steerInput = accelerationInput = 0; braking = true; Drive = 0; HoldStationary(); } }
        void OnGUI()
        {
            GUI.Box(new Rect(16, 16, 560, 90), $"Porsche  |  {SpeedKmh:0} km/h\nW / Up: drive   A / D: steer   R: gear ({GearLabel})\nSpace: brake   S / Down: brake\n{WheelStatusLine()}");
        }

        // Live wheel diagnostics, so you can see WHY the pedals do (not) move the car.
        string WheelStatusLine()
        {
            var w = wheelInput;
            if (!w || !w.DeviceDetected) return "Wheel: tiada (tekan butang pada wheel)\n";
            if (w.IsCalibrating) return "Wheel: skrin kalibrasi terbuka - kereta berhenti\n";
            if (!w.IsUsable) return "Wheel dikesan, BELUM kalibrasi: tekan F3\n";
            var c = w.Config;
            string Axis(RoadSense.Hardware.AxisBinding b, float v) => b.Bound ? v.ToString("0.00") : "belum";
            string warn = NeutralSelected ? "  << gear N: minyak tidak memandu" : wheelBrake > InputDeadzone ? "  << brek ditekan" : "";
            return $"Wheel  minyak {Axis(c.throttle, w.Throttle)}  brek {Axis(c.brake, w.Brake)}  stereng {Axis(c.steering, w.Steering)}  gear {GearLabel}\n" +
                   $"Drive {Drive:0.00}{warn}";
        }
    }
}
