using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class EmergencyBrakingLeadCollision : MonoBehaviour
    {
        public EmergencyBrakingCollisionDetector detector;
        void OnCollisionEnter(Collision collision) { if (detector) detector.Register(collision); }
    }
}
