using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Training
{
    [RequireComponent(typeof(Rigidbody))]
    public class TrainingDriver : MonoBehaviour
    {
        public Transform spawnPoint;
        public float maximumSpeed = 11.1f;
        public float Speed { get; private set; }
        public float throttleInput;
        public float steeringInput;
        public bool brakeInput;
        private Rigidbody body;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            throttleInput = keyboard.wKey.isPressed ? 1f : keyboard.sKey.isPressed ? -1f : 0f;
            steeringInput = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            brakeInput = keyboard.spaceKey.isPressed;
            if (keyboard.rKey.wasPressedThisFrame) ResetVehicle();
        }

        private void FixedUpdate()
        {
            float targetSpeed = brakeInput ? 0f : throttleInput * maximumSpeed;
            Speed = Mathf.MoveTowards(Speed, targetSpeed, (brakeInput ? 9f : throttleInput == 0f ? 1.5f : 2.5f) * Time.fixedDeltaTime);
            body.MoveRotation(body.rotation * Quaternion.Euler(0f, steeringInput * Speed * 2.8f * Time.fixedDeltaTime, 0f));
            body.linearVelocity = transform.forward * Speed;
        }

        private void OnCollisionEnter(Collision collision)
        {
            Speed = 0f;
            Debug.Log("RoadSense contact: " + collision.gameObject.name);
        }

        public void ResetVehicle()
        {
            if (spawnPoint == null) return;
            Speed = 0f;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = spawnPoint.position;
            body.rotation = spawnPoint.rotation;
            foreach (TrainingZone zone in FindObjectsByType<TrainingZone>(FindObjectsSortMode.None)) zone.ResetScenario();
        }
    }
}
