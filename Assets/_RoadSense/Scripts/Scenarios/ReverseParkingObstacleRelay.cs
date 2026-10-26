using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class ReverseParkingObstacleRelay : MonoBehaviour
    {
        public ReverseParkingScenario scenario;
        void OnCollisionEnter(Collision collision) { if (scenario) scenario.RegisterObstacle(collision); }
        void OnCollisionStay(Collision collision) { if (scenario) scenario.RegisterObstacle(collision); }
    }
}
