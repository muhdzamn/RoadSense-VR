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
        public Rigidbody Body => cachedBody ? cachedBody : cachedBody = GetComponent<Rigidbody>();
        Rigidbody cachedBody;
        public bool IsConfigured => Body && wheels != null && wheels.Length == 4 && wheelVisuals != null && wheelVisuals.Length == 4 && followCamera;
        public float SpeedKmh => Body ? Body.linearVelocity.magnitude * 3.6f : 0;
        public float ForwardSpeed => Body ? Vector3.Dot(Body.linearVelocity, transform.forward) : 0;
        public bool BrakeInputActive => braking || accelerationInput * ForwardSpeed < -.3f;
        public float Drive { get; private set; }
        public float Steering { get; private set; }
        public bool ReverseGearSelected { get; private set; }
        public string GearLabel => ReverseGearSelected ? "R" : "D";
        public bool IsFirstPerson => cockpit;
        public bool CameraTransitioning => cameraTransition < 1f;
        bool HeadsetControlsCamera
        {
            get
            {
                if (XRSettings.enabled) return true;
                if (!followCamera) return false;
                foreach (var component in followCamera.GetComponents<MonoBehaviour>())
                {
                    if (!component) continue;
                    string type = component.GetType().FullName;
                    if (type.Contains("TrackedPoseDriver") || type.Contains("XROrigin") || type.Contains("OVR")) return true;
                }
                return false;
            }
        }
        const float ForwardSpeedLimitKmh = 45f;
        const float ReverseSpeedLimitKmh = 12f;
        const float DriveMotorTorque = 320f;
        const float CameraTransitionSeconds = .35f;

        const float InputDeadzone = .05f;
        const float IdleBrakeTorque = 2200f;
        const float ManualBrakeTorque = 3000f;
        float driveInput, steerInput, accelerationInput;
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
            if (k != null && k.rKey.wasPressedThisFrame && SpeedKmh < 3f) ReverseGearSelected = !ReverseGearSelected;
            float forward = k != null && (k.wKey.isPressed || k.upArrowKey.isPressed) ? 1f : 0f;
            float backward = k != null && (k.sKey.isPressed || k.downArrowKey.isPressed) ? 1f : 0f;
            accelerationInput = forward - backward;
            if (Mathf.Abs(accelerationInput) < InputDeadzone) accelerationInput = 0f;
            driveInput = accelerationInput;
            steerInput = k == null ? 0 : (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
            braking = k != null && k.spaceKey.isPressed;
            if (Mathf.Abs(driveInput) < InputDeadzone) Drive = 0;
            if (k != null && k.cKey.wasPressedThisFrame) ToggleCameraView();
            foreach (var light in brakeLights) if (light) light.SetActive(BrakeInputActive);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime, speed = ForwardSpeed;
            if(antiRollStiffness>0){StabilizeAxle(0,1);StabilizeAxle(2,3);}
            bool idle = Mathf.Abs(driveInput) < InputDeadzone;
            bool oppose = !idle && driveInput * speed < -.3f;
            float desired = braking || idle || oppose ? 0 : driveInput;
            Drive = Mathf.MoveTowards(Drive, desired, dt * 1.2f);
            if (idle) Drive = 0;
            Steering = Mathf.MoveTowards(Steering, steerInput, dt * 1.4f);
            float angle = Steering * Mathf.Lerp(30, 9, Mathf.InverseLerp(10, 45, SpeedKmh));
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                w.steerAngle = i < 2 ? angle : 0;
                // ponytail: modest all-wheel torque; no transmission, fuel or racing assists.
                float limit = Drive < 0 ? ReverseSpeedLimitKmh : ForwardSpeedLimitKmh;
                w.motorTorque = braking || idle || oppose ? 0f : Drive * DriveMotorTorque * motorTorqueScale * Mathf.Clamp01((limit - SpeedKmh) / 5);
                w.brakeTorque = idle ? IdleBrakeTorque : braking || oppose ? ManualBrakeTorque : 0f;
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
            if (HeadsetControlsCamera) { SetMirrorsActive(false); return; }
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
            nextMirrorRefresh = Time.unscaledTime + .15f;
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

        public void ToggleCameraView() { if (!HeadsetControlsCamera) SetCameraView(!cockpit, false); }
        public void ResetCameraToFirstPerson() { if (!HeadsetControlsCamera) SetCameraView(true, true); }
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
            GUI.Box(new Rect(16, 16, 430, 58), $"Porsche  |  {SpeedKmh:0} km/h\nW / Up: drive   A / D: steer   R: gear ({GearLabel})\nSpace: brake   S / Down: brake");
        }
    }
}
