using UnityEngine;
using RoadSense.Integration;
namespace RoadSense.Training
{
    public class TrainingZone : MonoBehaviour
    {
        public string scenarioName;
        public TrainingActor[] actors;
        public TrainingSignal signal;
        public bool checkRedLight;
        public bool completed; // Serialized compatibility; activation is not completion.
        public string ScenarioId => checkRedLight ? "violation" : scenarioName == "Pedestrian Hazard" ? "pedestrian" : "blind-access";
        public event System.Action<RoadCarController> Entered;
        private void OnTriggerEnter(Collider other)
        {
            RoadCarController driver = other.GetComponentInParent<RoadCarController>();
            if (driver != null) Entered?.Invoke(driver);
        }
        public void ActivateActors()
        {
            foreach (TrainingActor actor in actors) if (actor != null) actor.Activate();
        }
        public void ResetScenario()
        {
            completed = false;
            foreach (TrainingActor actor in actors) if (actor != null) actor.ResetActor();
        }
    }
}
