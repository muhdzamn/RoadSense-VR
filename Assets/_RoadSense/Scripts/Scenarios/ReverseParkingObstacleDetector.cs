using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class ReverseParkingObstacleDetector : MonoBehaviour
    {
        public ReverseParkingScenario scenario;
        public void Register(Collision collision) { if (scenario) scenario.RegisterObstacle(collision); }
    }
}
