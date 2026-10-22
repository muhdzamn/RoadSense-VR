using UnityEngine;

namespace RoadSense.Training
{
    public class TrainingActor : MonoBehaviour
    {
        public Transform[] route;
        public float speed = 2f;
        public bool moving = true;
        public bool loop;
        public TrainingSignal signal;
        public bool mainRoad = true;
        public int signalStopTarget = -1;
        private int target;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private bool signalReleased;
        private Rigidbody body;

        private void Awake()
        {
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            body = GetComponent<Rigidbody>();
        }

        private void FixedUpdate()
        {
            if (!moving || route == null || route.Length == 0) return;
            if (target == signalStopTarget && signal != null && !signalReleased)
            {
                if (!(mainRoad ? signal.MainGreen : signal.SideGreen)) return;
                signalReleased = true;
            }
            Vector3 destination = route[target].position;
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            Quaternion rotation = direction.sqrMagnitude > 0.01f ? Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 120f * Time.fixedDeltaTime) : transform.rotation;
            Vector3 position = Vector3.MoveTowards(transform.position, destination, speed * Time.fixedDeltaTime);
            if (body != null)
            {
                body.MoveRotation(rotation);
                body.MovePosition(position);
            }
            else transform.SetPositionAndRotation(position, rotation);
            if (Vector3.Distance(position, destination) > 0.05f) return;
            target++;
            if (target < route.Length) return;
            target = 0;
            signalReleased = false;
            if (!loop) moving = false;
        }

        public void Activate() { moving = true; }

        public void ResetActor()
        {
            transform.SetPositionAndRotation(initialPosition, initialRotation);
            target = 0;
            signalReleased = false;
            moving = false;
        }
    }
}
