using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    /// <summary>
    /// Beginner-friendly learner car. WheelCollider based, automatic by default, optional manual.
    /// Keys: W/S accelerate/brake-reverse, A/D steer, Space handbrake, Q/E indicators, H horn, M manual, Shift+Q/E shift, R reset.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerCar : MonoBehaviour
    {
        [Header("Wheels FL, FR, RL, RR")]
        public WheelCollider[] wheels = new WheelCollider[4];
        public Transform[] wheelVisuals = new Transform[4];

        [Header("Learner tuning")]
        public float maxTorque = 110f;          // engine Nm, small 1.6 L
        public float brakeTorque = 2000f;
        public float handbrakeTorque = 4000f;
        public float maxSteer = 32f, highSpeedSteer = 10f;
        public float steerSpeed = 2.4f;
        public float topSpeedKmh = 110f;
        public float[] gearRatios = { 3.6f, 2.1f, 1.4f, 1.0f, 0.8f };
        public float finalDrive = 3.9f;
        public float idleRpm = 800f, maxRpm = 6000f;
        public float fuelLitres = 38f, tankLitres = 45f;
        public bool manualTransmission;
        public bool engineOn = true;
        public Light[] leftIndicators, rightIndicators, brakeLights, reverseLights;
        public AudioSource horn;

        public float SpeedKmh { get; private set; }
        public float ForwardSpeed { get; private set; }
        public float Rpm { get; private set; }
        public int Gear { get; private set; } = 1;          // -1 R, 0 N, 1.. D gears
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public float Steer { get; private set; }
        public bool Handbrake { get; private set; }
        public int Indicator { get; private set; }         // -1 left, 0 off, 1 right
        public bool IndicatorLit { get; private set; }
        public bool HornPressed { get; private set; }
        public float LongitudinalG { get; private set; }
        public Rigidbody Body { get; private set; }
        public string GearLabel => Gear < 0 ? "R" : Gear == 0 ? "N" : manualTransmission ? Gear.ToString() : "D" + Gear;
        public System.Action<Collision> OnCrash;

        Rigidbody rb;
        float steerSmooth, driveIn, holdTimer, shiftTimer, autoCancelHeading;
        Vector3 spawnPos, lastVel;
        Quaternion spawnRot;

        void Awake()
        {
            rb = Body = GetComponent<Rigidbody>();
            rb.mass = 1350f;
            rb.centerOfMass = new Vector3(0f, -0.3f, 0.1f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 1f;
            spawnPos = transform.position; spawnRot = transform.rotation;
            foreach (WheelCollider w in wheels) if (w != null) w.ConfigureVehicleSubsteps(5f, 12, 15);
            if (horn != null && horn.clip == null) horn.clip = HornClip();
        }

        static AudioClip HornClip()
        {
            const int rate = 44100; int n = rate / 2;
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, env = Mathf.Min(1f, t * 40f) * Mathf.Min(1f, (0.5f - t) * 20f);
                d[i] = (Mathf.Sin(t * 2f * Mathf.PI * 400f) + Mathf.Sin(t * 2f * Mathf.PI * 500f)) * 0.3f * env;
            }
            var clip = AudioClip.Create("Horn", n, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            float drive = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            float steer = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            SetInput(drive, steer, kb.spaceKey.isPressed);

            if (kb.qKey.wasPressedThisFrame && !shift) SetIndicator(Indicator == -1 ? 0 : -1);
            if (kb.eKey.wasPressedThisFrame && !shift) SetIndicator(Indicator == 1 ? 0 : 1);
            HornPressed = kb.hKey.isPressed;
            if (kb.hKey.wasPressedThisFrame && horn != null) horn.Play();
            if (kb.mKey.wasPressedThisFrame) manualTransmission = !manualTransmission;
            if (kb.rKey.wasPressedThisFrame) ResetVehicle();
            if (kb.iKey.wasPressedThisFrame) engineOn = !engineOn;
            if (manualTransmission && shift)
            {
                if (kb.eKey.wasPressedThisFrame && Gear < gearRatios.Length) Gear++;
                if (kb.qKey.wasPressedThisFrame && Gear > -1) Gear--;
            }

            IndicatorLit = Indicator != 0 && Mathf.Repeat(Time.time, 0.8f) < 0.4f;
            Set(leftIndicators, Indicator == -1 && IndicatorLit);
            Set(rightIndicators, Indicator == 1 && IndicatorLit);
            Set(brakeLights, Brake > 0.05f || Handbrake);
            Set(reverseLights, Gear < 0);
            AutoCancelIndicator();
        }

        public void SetInput(float drive, float steer, bool handbrake)
        {
            driveIn = Mathf.Clamp(drive, -1f, 1f);
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Handbrake = handbrake;
        }

        public void SetIndicator(int dir)
        {
            Indicator = dir;
            autoCancelHeading = transform.eulerAngles.y;
        }

        void AutoCancelIndicator()
        {
            if (Indicator == 0) return;
            float turned = Mathf.DeltaAngle(autoCancelHeading, transform.eulerAngles.y);
            if (Indicator * turned > 50f && Mathf.Abs(Steer) < 0.1f) Indicator = 0;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 v = rb.linearVelocity;
            ForwardSpeed = Vector3.Dot(v, transform.forward);
            SpeedKmh = v.magnitude * 3.6f;
            LongitudinalG = Vector3.Dot(v - lastVel, transform.forward) / dt / 9.81f;
            lastVel = v;

            // Direction logic: S while moving forward brakes, W while reversing brakes, otherwise select D/R when nearly stopped.
            Throttle = 0f; Brake = 0f;
            if (driveIn < 0f && ForwardSpeed > 0.5f) Brake = -driveIn;
            else if (driveIn > 0f && ForwardSpeed < -0.5f) Brake = driveIn;
            else
            {
                if (!manualTransmission)
                {
                    if (driveIn < -0.1f && Gear > 0 && Mathf.Abs(ForwardSpeed) < 0.6f) { holdTimer += dt; if (holdTimer > 0.25f) { Gear = -1; holdTimer = 0f; } }
                    else if (driveIn > 0.1f && Gear < 0 && Mathf.Abs(ForwardSpeed) < 0.6f) { holdTimer += dt; if (holdTimer > 0.25f) { Gear = 1; holdTimer = 0f; } }
                    else holdTimer = 0f;
                }
                if (Gear != 0) Throttle = Mathf.Abs(driveIn) * (Gear < 0 ? (driveIn < 0f ? 1f : 0f) : (driveIn > 0f ? 1f : 0f));
            }
            if (!engineOn) Throttle = 0f;

            // Engine model: rpm from wheel speed, torque curve peaks mid-range. Automatic shifts by rpm.
            float ratio = Gear < 0 ? gearRatios[0] * 0.95f : Gear == 0 ? 0f : gearRatios[Gear - 1];
            float wheelRpm = 0f; int grounded = 0;
            foreach (WheelCollider w in wheels) { wheelRpm += Mathf.Abs(w.rpm) * 0.25f; if (w.isGrounded) grounded++; }
            float target = Gear == 0 ? Mathf.Lerp(idleRpm, maxRpm * 0.6f, Throttle) : Mathf.Clamp(wheelRpm * ratio * finalDrive, idleRpm, maxRpm);
            Rpm = Mathf.Lerp(Rpm, engineOn ? target : 0f, dt * 6f);
            shiftTimer = Mathf.Max(0f, shiftTimer - dt);
            if (!manualTransmission && Gear > 0 && shiftTimer <= 0f)
            {
                if (Rpm > 3400f && Gear < gearRatios.Length) { Gear++; shiftTimer = 0.4f; }
                else if (Rpm < 1500f && Gear > 1) { Gear--; shiftTimer = 0.4f; }
            }
            float curve = Mathf.Sin(Mathf.InverseLerp(idleRpm * 0.5f, maxRpm, Rpm) * Mathf.PI * 0.9f + 0.2f);
            float limiter = Mathf.Clamp01((topSpeedKmh - SpeedKmh) / 10f);
            float torque = shiftTimer > 0f ? 0f : Throttle * maxTorque * curve * ratio * finalDrive * limiter * (Gear < 0 ? -1f : 1f);

            steerSmooth = Mathf.MoveTowards(steerSmooth, Steer, dt * steerSpeed);
            float angle = steerSmooth * Mathf.Lerp(maxSteer, highSpeedSteer, Mathf.InverseLerp(15f, 100f, SpeedKmh));
            wheels[0].steerAngle = wheels[1].steerAngle = angle;

            for (int i = 0; i < 4; i++)
            {
                WheelCollider w = wheels[i];
                bool front = i < 2;
                w.motorTorque = front ? torque * 0.5f : 0f;                      // front wheel drive
                float b = Brake * brakeTorque * (front ? 0.65f : 0.35f);
                if (Throttle < 0.05f && Brake < 0.05f) b += Mathf.Abs(ForwardSpeed) > 0.3f ? 25f + ratio * 12f : 150f;   // engine braking / creep stop
                if (!front && Handbrake) b = Mathf.Max(b, handbrakeTorque);
                w.brakeTorque = b;
            }

            if (Throttle > 0f && engineOn && Gear != 0 && Mathf.Abs(ForwardSpeed) > 1f) fuelLitres = Mathf.Max(0f, fuelLitres - Throttle * dt * 0.012f);
            if (fuelLitres <= 0f) engineOn = false;
        }

        void LateUpdate()
        {
            for (int i = 0; i < 4; i++)
            {
                if (wheels[i] == null || wheelVisuals[i] == null) continue;
                wheels[i].GetWorldPose(out Vector3 p, out Quaternion q);
                wheelVisuals[i].SetPositionAndRotation(p, q);
            }
        }

        void OnCollisionEnter(Collision c) => OnCrash?.Invoke(c);

        static void Set(Light[] lights, bool on)
        {
            if (lights == null) return;
            foreach (Light l in lights) if (l != null) l.enabled = on;
        }

        public void ResetVehicle()
        {
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.position = spawnPos + Vector3.up * 0.2f; rb.rotation = spawnRot;
            transform.SetPositionAndRotation(rb.position, rb.rotation);
            Gear = 1; Rpm = idleRpm; Indicator = 0; engineOn = true;
        }

        public void Teleport(Vector3 pos, Quaternion rot)
        {
            spawnPos = pos; spawnRot = rot;
            ResetVehicle();
        }
    }
}
