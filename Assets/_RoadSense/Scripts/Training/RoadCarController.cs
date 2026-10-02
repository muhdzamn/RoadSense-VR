using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Training
{
    [RequireComponent(typeof(Rigidbody))]
    public class RoadCarController : MonoBehaviour
    {
        [Header("Wheel Colliders (FL, FR, RL, RR)")]
        [Tooltip("Order: 0=Front Left, 1=Front Right, 2=Rear Left, 3=Rear Right")]
        public WheelCollider[] wheels = new WheelCollider[4];

        [Header("Wheel Visuals (FL, FR, RL, RR)")]
        public Transform[] wheelVisuals = new Transform[4];

        [Header("Brake Caliper Visuals (FL, FR, RL, RR)")]
        public Transform[] brakeVisuals = new Transform[4];

        [Header("Input Controls")]
        public bool keyboardControl = true;
        public bool manualTransmission = false;

        [Header("Engine & Powertrain (Bugatti W16 Quad-Turbo)")]
        public float peakEngineTorque = 1600f; // Nm
        public float idleRpm = 900f;
        public float maxRpm = 6800f;
        public float redlineRpm = 6500f;
        public float engineInertia = 0.12f;
        public float turboMaxBoost = 1.85f; // Bar
        public float turboSpoolRate = 1.6f;
        public float[] gearRatios = { 3.55f, 2.29f, 1.62f, 1.25f, 0.98f, 0.81f, 0.67f };
        public float reverseRatio = 3.10f;
        public float finalDrive = 3.42f;
        [Range(0f, 1f)]
        public float frontTorqueBias = 0.30f; // AWD 30:70 normal, dynamic up to 50:50

        [Header("Braking & Handbrake")]
        public float maximumBrakeTorque = 4500f;
        public float handbrakeTorque = 6500f;
        [Range(0f, 1f)]
        public float brakeBiasFront = 0.65f; // 65% front, 35% rear

        [Header("Steering Dynamics")]
        public float maximumSteeringAngle = 34f;
        public float highSpeedSteeringAngle = 8f;
        public float steeringSpeed = 3.5f;

        [Header("Aerodynamics & Stability")]
        public float aerodynamicDrag = 0.38f;
        public float downforceCoefficient = 0.85f;
        public float antiRollStiffnessFront = 8000f;
        public float antiRollStiffnessRear = 7000f;
        public Vector3 centerOfMassOffset = new Vector3(0f, -0.15f, 0.05f);

        [Header("Active Driver Assists")]
        public bool antiLockBrakes = true;
        public bool tractionControl = true;
        public bool stabilityControl = true;

        [Header("Visual & Sensory FX")]
        public Light[] headlights;
        public Light[] brakeLights;
        public Light[] reverseLights;
        public ParticleSystem[] exhaustFlames;
        public ParticleSystem[] tireSmokeParticles;
        public TrailRenderer[] skidmarkTrails;

        // Public Telemetry Properties
        public event Action VehicleReset;
        public event Action VehicleCollision;
        private void OnCollisionEnter(Collision collision)
        {
            foreach (var contact in collision.contacts)
                if (contact.normal.y < 0.5f) { VehicleCollision?.Invoke(); break; }
        }
        public float SpeedKmh { get; private set; }
        public float SpeedMph => SpeedKmh * 0.621371f;
        public float EngineRpm { get; private set; } = 900f;
        public int Gear { get; private set; } = 1; // -1 = Rev, 0 = N, 1-7 = Gears
        public float TurboBoost { get; private set; } // Current boost in Bar
        public float ThrottleInput { get; private set; }
        public float SteeringInput { get; private set; }
        public float BrakeInput { get; private set; }
        public bool HandbrakeActive { get; private set; }
        public bool IsBraking { get; private set; }
        public bool IsReversing => Gear < 0;
        public int GroundedWheels { get; private set; }
        public bool AbsTriggered { get; private set; }
        public bool TcsTriggered { get; private set; }
        public bool EscTriggered { get; private set; }
        public bool HeadlightsOn { get; private set; } = true;
        public float LateralG { get; private set; }
        public float LongitudinalG { get; private set; }
        public bool RevLimiterBouncing { get; private set; }

        // Internals
        private Rigidbody body;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private float driveInput;
        private float steerInput;
        private float brakePedal;
        private bool handbrakePressed;
        private float smoothedSteering;
        private float smoothedThrottle;
        private float shiftTimer;
        private float directionHoldTimer;
        private float wheelbase = 2.71f;
        private float trackWidth = 1.81f;
        private bool isReady;
        private Vector3 lastVelocity;
        private float absPulsePhase;
        private float blowOffTimer;
        private float lastThrottle;
        private float outputSampleRate; // Cached for audio thread safety

        // Procedural Audio Synthesizer Engine
private AudioSource engineAudioSource;
        private float audioPhase1;
        private float audioPhase2;
        private float audioPhase3;
        private float audioNoisePhase;
        private float blowOffVolume;
        private float tireScreechIntensity;
        private float backfireIntensity;
        private float shiftClickVolume;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            outputSampleRate = (float)AudioSettings.outputSampleRate;

            ValidateConfiguration();
SetupRigidbodyProperties();
            SetupProceduralAudio();
            UpdateLights(false, false);
        }

        private void ValidateConfiguration()
        {
            isReady = wheels != null && wheels.Length == 4 && gearRatios != null && gearRatios.Length > 0;
            if (isReady)
            {
                foreach (WheelCollider wheel in wheels) isReady &= wheel != null;
                foreach (float ratio in gearRatios) isReady &= ratio > 0f;
            }

            if (!isReady)
            {
                Debug.LogWarning("[RoadCarController] WheelColliders or Gear ratios not fully assigned.", this);
                return;
            }

            wheelbase = Mathf.Abs(wheels[0].transform.localPosition.z - wheels[2].transform.localPosition.z);
            if (wheelbase < 0.5f) wheelbase = 2.71f;
            trackWidth = Mathf.Abs(wheels[0].transform.localPosition.x - wheels[1].transform.localPosition.x);
            if (trackWidth < 0.5f) trackWidth = 1.81f;

            foreach (WheelCollider wheel in wheels)
            {
                wheel.ConfigureVehicleSubsteps(5f, 15, 20);
            }
        }

        private void SetupRigidbodyProperties()
        {
            if (body == null) return;
            body.mass = 1995f; // Bugatti Chiron curb weight
            body.linearDamping = 0.05f;
            body.angularDamping = 0.6f;
            body.centerOfMass = centerOfMassOffset;
            body.maxAngularVelocity = 10f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void SetupProceduralAudio()
        {
            engineAudioSource = GetComponent<AudioSource>();
            if (engineAudioSource == null)
            {
                engineAudioSource = gameObject.AddComponent<AudioSource>();
            }
            engineAudioSource.playOnAwake = true;
            engineAudioSource.loop = true;
            engineAudioSource.spatialBlend = 0.7f;
            engineAudioSource.minDistance = 2f;
            engineAudioSource.maxDistance = 120f;
            engineAudioSource.volume = 0.85f;
            engineAudioSource.priority = 0;
            engineAudioSource.Play();
        }

        private void Update()
        {
            HandleKeyboardInput();
            UpdateSensoryFX();
            UpdateLights(IsBraking, IsReversing);
        }

        private void HandleKeyboardInput()
        {
            if (!keyboardControl) return;

            Keyboard kb = Keyboard.current;
            if (kb == null || !Application.isFocused)
            {
                SetDriveInput(0f, 0f, 0.5f, false);
                return;
            }

            float drive = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            float steer = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float brake = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed ? 1f : 0f;
            bool handbrake = kb.spaceKey.isPressed;

            SetDriveInput(drive, steer, brake, handbrake);

            // Assist & Transmission Toggles
            if (kb.tKey.wasPressedThisFrame) tractionControl = !tractionControl;
            if (kb.bKey.wasPressedThisFrame)
            {
                antiLockBrakes = !antiLockBrakes;
                stabilityControl = antiLockBrakes;
            }
            if (kb.mKey.wasPressedThisFrame) manualTransmission = !manualTransmission;
            if (kb.lKey.wasPressedThisFrame) HeadlightsOn = !HeadlightsOn;
            if (kb.rKey.wasPressedThisFrame) ResetVehicle();

            // Manual Shifting
            if (manualTransmission)
            {
                if (kb.eKey.wasPressedThisFrame && Gear < gearRatios.Length) ShiftGear(Gear + 1);
                if (kb.qKey.wasPressedThisFrame && Gear > -1) ShiftGear(Gear - 1);
            }
        }

        public void SetDriveInput(float drive, float steer, float brake, bool handbrake)
        {
            driveInput = Mathf.Clamp(drive, -1f, 1f);
            steerInput = Mathf.Clamp(steer, -1f, 1f);
            brakePedal = Mathf.Clamp01(brake);
            handbrakePressed = handbrake;

            ThrottleInput = Mathf.Clamp01(driveInput > 0f ? driveInput : (Gear < 0 ? -driveInput : 0f));
            SteeringInput = steerInput;
            BrakeInput = brakePedal;
            HandbrakeActive = handbrakePressed;
        }

        private void FixedUpdate()
        {
            if (!isReady || body == null) return;

            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            float forwardSpeed = Vector3.Dot(velocity, transform.forward);
            SpeedKmh = velocity.magnitude * 3.6f;

            CalculateGForces(dt, velocity);
            ProcessTransmissionAndDirection(dt, forwardSpeed);
            ProcessEngineAndTurbo(dt);
            ApplySteeringDynamics(dt);
            ApplyDrivetrainAndBraking(dt, forwardSpeed);
            ApplyAntiRollBars();
            ApplyAerodynamics(velocity);
            ApplyElectronicStability(dt, forwardSpeed);
        }

        private void CalculateGForces(float dt, Vector3 velocity)
        {
            Vector3 acceleration = (velocity - lastVelocity) / Mathf.Max(0.0001f, dt);
            lastVelocity = velocity;

            Vector3 localAccel = transform.InverseTransformDirection(acceleration);
            LongitudinalG = localAccel.z / 9.81f;
            LateralG = localAccel.x / 9.81f;
        }

        private void ProcessTransmissionAndDirection(float dt, float forwardSpeed)
        {
            float requestedDirection = driveInput;
            int currentDir = Gear < 0 ? -1 : 1;
            bool opposing = Mathf.Abs(forwardSpeed) > 0.8f && requestedDirection * forwardSpeed < -0.1f;

            if (driveInput < 0f && forwardSpeed > 1f)
            {
                // S key while moving forward = Braking
                brakePedal = Mathf.Max(brakePedal, Mathf.Abs(driveInput));
                ThrottleInput = 0f;
                directionHoldTimer = 0f;
            }
            else if (driveInput > 0f && forwardSpeed < -1f)
            {
                // W key while moving backwards = Braking
                brakePedal = Mathf.Max(brakePedal, Mathf.Abs(driveInput));
                ThrottleInput = 0f;
                directionHoldTimer = 0f;
            }
            else if (!manualTransmission)
            {
                // Automatic Direction Selector (Drive <-> Reverse)
                if (driveInput < -0.1f && Mathf.Abs(forwardSpeed) < 0.8f && Gear > 0)
                {
                    directionHoldTimer += dt;
                    if (directionHoldTimer >= 0.2f)
                    {
                        ShiftGear(-1);
                        directionHoldTimer = 0f;
                    }
                }
                else if (driveInput > 0.1f && Mathf.Abs(forwardSpeed) < 0.8f && Gear < 0)
                {
                    directionHoldTimer += dt;
                    if (directionHoldTimer >= 0.2f)
                    {
                        ShiftGear(1);
                        directionHoldTimer = 0f;
                    }
                }
                else
                {
                    directionHoldTimer = 0f;
                }
            }

            shiftTimer = Mathf.Max(0f, shiftTimer - dt);
        }

        private void ProcessEngineAndTurbo(float dt)
        {
            float targetThrottle = (IsBraking || HandbrakeActive && ThrottleInput < 0.1f) ? 0f : ThrottleInput;
            smoothedThrottle = Mathf.MoveTowards(smoothedThrottle, targetThrottle, dt * (targetThrottle > smoothedThrottle ? 4f : 12f));

            // Turbo Boost Dynamics
            float targetBoost = smoothedThrottle * Mathf.Clamp01((EngineRpm - 1800f) / 4000f) * turboMaxBoost;
            TurboBoost = Mathf.MoveTowards(TurboBoost, targetBoost, dt * turboSpoolRate);

            // Blow-off valve detection on throttle lift
            if (lastThrottle > 0.6f && smoothedThrottle < 0.2f && TurboBoost > 0.4f)
            {
                blowOffVolume = Mathf.Clamp01(TurboBoost / turboMaxBoost);
                blowOffTimer = 0.35f;
            }
            lastThrottle = smoothedThrottle;
            blowOffTimer = Mathf.Max(0f, blowOffTimer - dt);

            // Wheel RPM and Engine Coupled Speed
            float avgDriveWheelRpm = 0f;
            GroundedWheels = 0;
            for (int i = 0; i < 4; i++)
            {
                avgDriveWheelRpm += Mathf.Abs(wheels[i].rpm) * 0.25f;
                if (wheels[i].isGrounded) GroundedWheels++;
            }

            float currentRatio = Gear < 0 ? reverseRatio : (Gear > 0 ? gearRatios[Gear - 1] : 0f);
            float coupledRpm = avgDriveWheelRpm * currentRatio * finalDrive;

            // Engine RPM Simulation
            float targetRpm = Mathf.Clamp(coupledRpm + smoothedThrottle * 600f, idleRpm, maxRpm);
            if (Gear == 0 || shiftTimer > 0f)
            {
                targetRpm = Mathf.Lerp(idleRpm, maxRpm, smoothedThrottle);
            }

            EngineRpm = Mathf.Lerp(EngineRpm, targetRpm, dt * (1f / Mathf.Max(0.01f, engineInertia)));

            // Rev Limiter
            RevLimiterBouncing = false;
            if (EngineRpm >= redlineRpm && smoothedThrottle > 0.8f)
            {
                RevLimiterBouncing = true;
                if (EngineRpm >= maxRpm)
                {
                    EngineRpm = redlineRpm - 250f;
                    backfireIntensity = 1f;
                }
            }

            // Automatic Gear Shift Logic
            if (!manualTransmission && Gear > 0 && shiftTimer <= 0f)
            {
                if (EngineRpm > 6200f && Gear < gearRatios.Length)
                {
                    ShiftGear(Gear + 1);
                }
                else if (EngineRpm < 2200f && Gear > 1 && smoothedThrottle > 0.2f)
                {
                    ShiftGear(Gear - 1);
                }
                else if (EngineRpm < 1400f && Gear > 1)
                {
                    ShiftGear(Gear - 1);
                }
            }
        }

        private void ShiftGear(int targetGear)
        {
            if (targetGear == Gear) return;
            Gear = targetGear;
            shiftTimer = 0.14f; // Quick dual-clutch shift time
            shiftClickVolume = 0.8f;
            if (Gear > 1) backfireIntensity = 0.7f;
        }

        private void ApplySteeringDynamics(float dt)
        {
            smoothedSteering = Mathf.MoveTowards(smoothedSteering, steerInput, dt * steeringSpeed);

            // Speed-sensitive steering angle
            float speedFactor = Mathf.InverseLerp(10f, 220f, SpeedKmh);
            float dynamicMaxSteer = Mathf.Lerp(maximumSteeringAngle, highSpeedSteeringAngle, speedFactor);
            float steerAngle = smoothedSteering * dynamicMaxSteer;

            // True Ackermann Steering Geometry
            float turningRadius = Mathf.Abs(steerAngle) > 0.1f ? wheelbase / Mathf.Tan(Mathf.Abs(steerAngle) * Mathf.Deg2Rad) : 0f;

            if (turningRadius > 0f)
            {
                float sign = Mathf.Sign(steerAngle);
                float steerLeft = sign * Mathf.Atan(wheelbase / (turningRadius + (steerAngle < 0f ? -0.5f : 0.5f) * trackWidth)) * Mathf.Rad2Deg;
                float steerRight = sign * Mathf.Atan(wheelbase / (turningRadius + (steerAngle > 0f ? -0.5f : 0.5f) * trackWidth)) * Mathf.Rad2Deg;

                wheels[0].steerAngle = steerLeft;
                wheels[1].steerAngle = steerRight;
            }
            else
            {
                wheels[0].steerAngle = 0f;
                wheels[1].steerAngle = 0f;
            }

            wheels[2].steerAngle = 0f;
            wheels[3].steerAngle = 0f;
        }

        private void ApplyDrivetrainAndBraking(float dt, float forwardSpeed)
        {
            float currentRatio = Gear < 0 ? reverseRatio : (Gear > 0 ? gearRatios[Gear - 1] : 0f);
            
            // Torque Delivery Curve with Turbo Boost
            float normalizedRpm = Mathf.InverseLerp(idleRpm, redlineRpm, EngineRpm);
            float torqueCurve = Mathf.Sin(normalizedRpm * Mathf.PI * 0.85f + 0.15f);
            float totalEngineTorque = smoothedThrottle * peakEngineTorque * (1f + TurboBoost * 0.45f) * torqueCurve;

            if (shiftTimer > 0f || RevLimiterBouncing && EngineRpm >= maxRpm - 50f)
            {
                totalEngineTorque = 0f;
            }

            float totalWheelTorque = totalEngineTorque * currentRatio * finalDrive * (Gear < 0 ? -1f : 1f);

            // AWD Dynamic Torque Split (30:70 normal, up to 50:50 under full throttle)
            float dynamicFrontBias = Mathf.Lerp(frontTorqueBias, 0.50f, smoothedThrottle);
            float frontTorque = totalWheelTorque * dynamicFrontBias * 0.5f;
            float rearTorque = totalWheelTorque * (1f - dynamicFrontBias) * 0.5f;

            IsBraking = brakePedal > 0.05f || handbrakePressed;
            float serviceBrake = brakePedal * maximumBrakeTorque;

            AbsTriggered = false;
            TcsTriggered = false;
            tireScreechIntensity = 0f;

            absPulsePhase += dt * 90f; // 15Hz ABS pulse
            float absModulation = Mathf.Sin(absPulsePhase) > 0f ? 1f : 0.3f;

            for (int i = 0; i < 4; i++)
            {
                WheelCollider wc = wheels[i];
                bool isFront = i < 2;

                float motor = isFront ? frontTorque : rearTorque;
                float brake = serviceBrake * (isFront ? brakeBiasFront : (1f - brakeBiasFront));

                if (wc.GetGroundHit(out WheelHit hit))
                {
                    float totalSlip = Mathf.Sqrt(hit.forwardSlip * hit.forwardSlip + hit.sidewaysSlip * hit.sidewaysSlip);
                    tireScreechIntensity = Mathf.Max(tireScreechIntensity, Mathf.InverseLerp(0.25f, 0.8f, totalSlip));

                    // TCS: Mitigate forward drive wheel slip
                    if (tractionControl && smoothedThrottle > 0.1f && Mathf.Abs(hit.forwardSlip) > 0.28f)
                    {
                        motor *= Mathf.Clamp01(0.25f / Mathf.Abs(hit.forwardSlip));
                        TcsTriggered = true;
                    }

                    // ABS: Mitigate brake lockup while moving
                    if (antiLockBrakes && SpeedKmh > 5f && brakePedal > 0.2f && Mathf.Abs(hit.forwardSlip) > 0.25f)
                    {
                        brake *= absModulation;
                        AbsTriggered = true;
                    }
                }

                // Off-throttle Engine Braking
                if (smoothedThrottle < 0.05f && brakePedal < 0.05f)
                {
                    brake += Mathf.Abs(forwardSpeed) > 0.2f ? 40f + currentRatio * 18f : 100f;
                }

                // Handbrake on Rear Wheels
                if (!isFront && handbrakePressed)
                {
                    brake = Mathf.Max(brake, handbrakeTorque);
                }

                wc.motorTorque = motor;
                wc.brakeTorque = brake;
            }
        }

        private void ApplyAntiRollBars()
        {
            ApplyAntiRollPair(wheels[0], wheels[1], antiRollStiffnessFront);
            ApplyAntiRollPair(wheels[2], wheels[3], antiRollStiffnessRear);
        }

        private void ApplyAntiRollPair(WheelCollider left, WheelCollider right, float stiffness)
        {
            bool leftGrounded = left.GetGroundHit(out WheelHit leftHit);
            bool rightGrounded = right.GetGroundHit(out WheelHit rightHit);

            float leftTravel = leftGrounded ? Mathf.Clamp01((-left.transform.InverseTransformPoint(leftHit.point).y - left.radius) / left.suspensionDistance) : 1f;
            float rightTravel = rightGrounded ? Mathf.Clamp01((-right.transform.InverseTransformPoint(rightHit.point).y - right.radius) / right.suspensionDistance) : 1f;

            float antiRollForce = (leftTravel - rightTravel) * stiffness;

            if (leftGrounded) body.AddForceAtPosition(left.transform.up * -antiRollForce, left.transform.position);
            if (rightGrounded) body.AddForceAtPosition(right.transform.up * antiRollForce, right.transform.position);
        }

        private void ApplyAerodynamics(Vector3 velocity)
        {
            float sqrSpeed = velocity.sqrMagnitude;

            // Aerodynamic Air Drag: F = 0.5 * Cd * rho * A * v^2
            Vector3 dragForce = -velocity.normalized * sqrSpeed * aerodynamicDrag;
            body.AddForce(dragForce);

            // Aerodynamic Downforce: Increases grip at high speed
            if (GroundedWheels > 0)
            {
                Vector3 downforce = -transform.up * sqrSpeed * downforceCoefficient;
                body.AddForce(downforce);
            }
        }

        private void ApplyElectronicStability(float dt, float forwardSpeed)
        {
            EscTriggered = false;
            if (!stabilityControl || Mathf.Abs(forwardSpeed) < 15f || GroundedWheels < 3) return;

            // Desired Yaw Rate = v / R = v * tan(steer) / wheelbase
            float steerRad = wheels[0].steerAngle * Mathf.Deg2Rad;
            float desiredYawRate = (forwardSpeed / wheelbase) * Mathf.Tan(steerRad);
            float actualYawRate = body.angularVelocity.y;
            float yawError = desiredYawRate - actualYawRate;

            if (Mathf.Abs(yawError) > 0.25f)
            {
                EscTriggered = true;
                // Apply counter-yaw torque via differential stabilization
                float correctiveTorque = Mathf.Clamp(yawError * 4500f, -8000f, 8000f);
                body.AddTorque(transform.up * correctiveTorque);
            }
        }

        private void LateUpdate()
        {
            if (!isReady) return;

            // Sync 3D Wheel Visuals & Calipers
            for (int i = 0; i < 4; i++)
            {
                wheels[i].GetWorldPose(out Vector3 pos, out Quaternion rot);

                if (wheelVisuals != null && i < wheelVisuals.Length && wheelVisuals[i] != null)
                {
                    wheelVisuals[i].SetPositionAndRotation(pos, rot);
                }

                if (brakeVisuals != null && i < brakeVisuals.Length && brakeVisuals[i] != null)
                {
                    // Caliper steers with wheel and follows suspension height, but doesn't spin around axle
                    Quaternion caliperRot = transform.rotation * Quaternion.Euler(0f, wheels[i].steerAngle, 0f);
                    brakeVisuals[i].SetPositionAndRotation(pos, caliperRot);
                }
            }
        }

        private void UpdateSensoryFX()
        {
            // Skidmark Trails
            if (skidmarkTrails != null)
            {
                for (int i = 0; i < skidmarkTrails.Length; i++)
                {
                    if (skidmarkTrails[i] == null) continue;
                    bool shouldEmit = wheels[i].isGrounded && (tireScreechIntensity > 0.2f || HandbrakeActive && SpeedKmh > 5f);
                    skidmarkTrails[i].emitting = shouldEmit;
                }
            }

            // Tire Smoke Particles
            if (tireSmokeParticles != null)
            {
                for (int i = 0; i < tireSmokeParticles.Length; i++)
                {
                    if (tireSmokeParticles[i] == null) continue;
                    var emission = tireSmokeParticles[i].emission;
                    emission.enabled = wheels[i].isGrounded && tireScreechIntensity > 0.35f;
                }
            }

            // Exhaust Backfire Flames
            if (exhaustFlames != null)
            {
                bool backfire = backfireIntensity > 0.1f || RevLimiterBouncing;
                for (int i = 0; i < exhaustFlames.Length; i++)
                {
                    if (exhaustFlames[i] == null) continue;
                    var emission = exhaustFlames[i].emission;
                    emission.enabled = backfire;
                }
            }
            backfireIntensity = Mathf.MoveTowards(backfireIntensity, 0f, Time.deltaTime * 5f);
        }

        private void UpdateLights(bool braking, bool reversing)
        {
            if (headlights != null)
            {
                foreach (Light hl in headlights)
                {
                    if (hl != null) hl.enabled = HeadlightsOn;
                }
            }

            if (brakeLights != null)
            {
                foreach (Light bl in brakeLights)
                {
                    if (bl != null)
                    {
                        bl.enabled = true;
                        bl.intensity = braking ? 2.5f : (HeadlightsOn ? 0.4f : 0f);
                    }
                }
            }

            if (reverseLights != null)
            {
                foreach (Light rl in reverseLights)
                {
                    if (rl != null) rl.enabled = reversing;
                }
            }
        }

        public void ResetVehicle()
        {
            VehicleReset?.Invoke();
            if (body == null) return;

            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = spawnPosition + Vector3.up * 0.2f;
            body.rotation = spawnRotation;

            Gear = 1;
            SpeedKmh = 0f;
            EngineRpm = idleRpm;
            TurboBoost = 0f;
            smoothedThrottle = smoothedSteering = shiftTimer = directionHoldTimer = 0f;
            SetDriveInput(0f, 0f, 0f, false);

            for (int i = 0; i < 4; i++)
            {
                if (wheels[i] != null)
                {
                    wheels[i].motorTorque = 0f;
                    wheels[i].brakeTorque = maximumBrakeTorque;
                    wheels[i].steerAngle = 0f;
                }
            }

            body.WakeUp();
        }

        // Procedural Audio Synthesizer (Zero-Asset Real-Time Engine Audio)
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float sampleRate = outputSampleRate > 0 ? outputSampleRate : 48000f;
            float rpm = EngineRpm;
float throttle = smoothedThrottle;
            float speed = SpeedKmh;

            // Base engine combustion pulse frequency for 16 cylinders (W16 4-stroke: 8 pulses per revolution)
            float baseFreq = (rpm / 60f) * 8f;
            float subFreq = baseFreq * 0.5f;
            float harmFreq = baseFreq * 2.0f;
            float turboFreq = 800f + TurboBoost * 1800f;

            for (int i = 0; i < data.Length; i += channels)
            {
                // Engine combustion pulses (Sawtooth + Sine harmonics)
                audioPhase1 = (audioPhase1 + baseFreq / sampleRate) % 1f;
                audioPhase2 = (audioPhase2 + subFreq / sampleRate) % 1f;
                audioPhase3 = (audioPhase3 + harmFreq / sampleRate) % 1f;
                audioNoisePhase = (audioNoisePhase + 0.15f) % 1f;

                float saw = (audioPhase1 * 2f - 1f);
                float sub = Mathf.Sin(audioPhase2 * 2f * Mathf.PI);
                float harm = Mathf.Sin(audioPhase3 * 2f * Mathf.PI);

                // Cylinder intake rumble & exhaust rasp
                float engineSample = saw * 0.45f + sub * 0.35f + harm * 0.20f;
                engineSample *= (0.25f + throttle * 0.75f);

                // Turbocharger Whistle
                float turboWhistle = Mathf.Sin(audioPhase1 * turboFreq * 0.05f * 2f * Mathf.PI) * (TurboBoost / turboMaxBoost) * 0.12f;

                // Tire Screech Synthesizer (White noise with high-pass modulation)
                float noise = (float)(new System.Random().NextDouble() * 2.0 - 1.0);
                float screechSample = noise * tireScreechIntensity * 0.45f;

                // Blow-off valve flutter
                float blowOff = (blowOffTimer > 0f) ? (noise * Mathf.Sin(blowOffTimer * 40f) * blowOffVolume * 0.35f) : 0f;

                // Aerodynamic wind rushing at high speeds
                float windSample = noise * Mathf.Clamp01(speed / 280f) * 0.15f;

                float finalSample = (engineSample + turboWhistle + screechSample + blowOff + windSample) * 0.45f;

                for (int c = 0; c < channels; c++)
                {
                    data[i + c] = finalSample;
                }
            }
        }

        private void OnDisable()
        {
            SetDriveInput(0f, 0f, 1f, false);
            if (wheels != null)
            {
                foreach (WheelCollider w in wheels)
                {
                    if (w != null)
                    {
                        w.motorTorque = 0f;
                        w.brakeTorque = maximumBrakeTorque;
                    }
                }
            }
        }
    }
}

