using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class EmergencyBrakingCollisionDetector : MonoBehaviour
    {
        public EmergencyBrakingScenario scenario;
        public void Register(Collision collision)
        {
            if (scenario && collision != null) scenario.RegisterPlayerCollision(collision.rigidbody);
        }
    }
}
