using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BeginnerPorsche : MonoBehaviour
    {
        public WheelCollider[] wheels = new WheelCollider[4]; // FL, FR, RL, RR
        public Transform[] wheelVisuals = new Transform[4];
        public Camera followCamera;
        public GameObject[] brakeLights = Array.Empty<GameObject>();
        public Rigidbody Body { get; private set; }
        public float SpeedKmh => Body ? Body.linearVelocity.magnitude * 3.6f : 0;
        public float ForwardSpeed => Body ? Vector3.Dot(Body.linearVelocity, transform.forward) : 0;
        public float Drive { get; private set; }
        public float Steering { get; private set; }
        const float ForwardSpeedLimitKmh = 60f;
        const float DriveMotorTorque = 360f; // modest speed increase

        float driveInput, steerInput;
        bool braking, cockpit;
        Vector3 spawn;
        Quaternion heading;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (wheels == null || wheels.Length != 4 || wheelVisuals == null || wheelVisuals.Length != 4 || !followCamera)
            { Debug.LogError("Porsche requires four wheels, four visuals and a camera.", this); enabled = false; return; }
            for (int i = 0; i < 4; i++)
            {
                if (!wheels[i] || !wheelVisuals[i]) { Debug.LogError("Porsche wheel reference missing.", this); enabled = false; return; }
                wheels[i].ConfigureVehicleSubsteps(5, 12, 15);
            }
            Body.mass = 1450;
            Body.centerOfMass = new Vector3(0, .28f, -.05f);
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.linearDamping = .05f;
            Body.angularDamping = 1.5f;
            Body.maxAngularVelocity = 3;
            spawn = Body.position; heading = Body.rotation;
        }

        void Update()
        {
            var k = Keyboard.current;
            driveInput = k == null ? 0 : (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0);
            steerInput = k == null ? 0 : (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
            braking = k != null && k.spaceKey.isPressed;
            if (k != null && k.rKey.wasPressedThisFrame) ResetVehicle();
            if (k != null && k.cKey.wasPressedThisFrame) cockpit = !cockpit;
            foreach (var light in brakeLights) if (light) light.SetActive(braking || driveInput * ForwardSpeed < -.3f);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime, speed = ForwardSpeed;
            bool oppose = driveInput * speed < -.3f;
            float desired = braking || oppose ? 0 : driveInput;
            Drive = Mathf.MoveTowards(Drive, desired, dt * 1.5f);
            Steering = Mathf.MoveTowards(Steering, steerInput, dt * 1.8f);
            float angle = Steering * Mathf.Lerp(30, 12, Mathf.InverseLerp(10, 55, SpeedKmh));
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                w.steerAngle = i < 2 ? angle : 0;
                // ponytail: modest all-wheel torque; no transmission, fuel or racing assists.
                float limit = Drive < 0 ? 15 : ForwardSpeedLimitKmh;
                w.motorTorque = braking || oppose ? 0 : Drive * DriveMotorTorque * Mathf.Clamp01((limit - SpeedKmh) / 5);
                w.brakeTorque = braking || oppose ? 2200 : Mathf.Abs(driveInput) < .01f ? 120 : 0;
            }
        }

        void LateUpdate()
        {
            for (int i = 0; i < 4; i++)
            {
                wheels[i].GetWorldPose(out var p, out var q);
                wheelVisuals[i].SetPositionAndRotation(p, q);
            }
            var yaw = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            var focus = transform.position + Vector3.up * (cockpit ? 1.05f : 1f);
            var want = cockpit ? transform.TransformPoint(new Vector3(-.32f, 1.08f, .38f)) : transform.position + yaw * new Vector3(0, 3, -7);
            var delta = want - focus;
            float distance = delta.magnitude;
            if (!cockpit)
                foreach (var h in Physics.SphereCastAll(focus, .25f, delta.normalized, distance, ~0, QueryTriggerInteraction.Ignore))
                    if (h.rigidbody != Body) distance = Mathf.Min(distance, Mathf.Max(1.5f, h.distance - .2f));
            want = focus + delta.normalized * distance;
            followCamera.transform.position = Vector3.Lerp(followCamera.transform.position, want, 1 - Mathf.Exp(-8 * Time.deltaTime));
            followCamera.transform.rotation = Quaternion.LookRotation(cockpit ? transform.forward * 4f + Vector3.up * .8f : focus - followCamera.transform.position);
        }

        public void ResetVehicle()
        {
            Drive = Steering = driveInput = steerInput = 0;
            braking = false;
            foreach (var w in wheels) { w.motorTorque = 0; w.brakeTorque = 0; w.steerAngle = 0; }
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Body.position = spawn; Body.rotation = heading;
            transform.SetPositionAndRotation(spawn, heading);
        }

        void OnApplicationFocus(bool focus) { if (!focus) { driveInput = steerInput = 0; braking = true; } }
        void OnGUI()
        {
            GUI.Box(new Rect(16, 16, 430, 58), $"Porsche  |  {SpeedKmh:0} km/h\nW / Up: drive   S / Down: brake / reverse   A / D: steer\nSpace: brake   R: reset");
        }
    }
}
