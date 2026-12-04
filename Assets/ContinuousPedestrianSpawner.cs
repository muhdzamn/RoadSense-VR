
using UnityEngine;
using System.Collections;

public class ContinuousPedestrianSpawner : MonoBehaviour
{
    [Header("Existing Pedestrian")]
    public Transform pedestrian;

    [Header("Crossing Points")]
    public Transform pedestrianStart;
    public Transform pedestrianEnd;

    [Header("Movement Settings")]
    public float pedestrianSpeed = 1.35f;
    public float arrivalDistance = 0.1f;
    public float pauseAtEachEnd = 1f;

    private IEnumerator Start()
    {
        if (pedestrian == null ||
            pedestrianStart == null ||
            pedestrianEnd == null)
        {
            Debug.LogError(
                "Please assign Pedestrian, Start and End points!"
            );
            yield break;
        }

        // Place existing pedestrian at starting pavement
        pedestrian.position = pedestrianStart.position;

        // Continuously cross in both directions
        while (true)
        {
            yield return WalkTo(pedestrianEnd);

            yield return new WaitForSeconds(pauseAtEachEnd);

            yield return WalkTo(pedestrianStart);

            yield return new WaitForSeconds(pauseAtEachEnd);
        }
    }

    IEnumerator WalkTo(Transform destination)
    {
        while (Vector3.Distance(
            pedestrian.position,
            destination.position
        ) > arrivalDistance)
        {
            Vector3 direction =
                destination.position - pedestrian.position;

            direction.y = 0;

            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation =
                    Quaternion.LookRotation(direction);

                pedestrian.rotation = Quaternion.Slerp(
                    pedestrian.rotation,
                    targetRotation,
                    8f * Time.deltaTime
                );
            }

            pedestrian.position = Vector3.MoveTowards(
                pedestrian.position,
                destination.position,
                pedestrianSpeed * Time.deltaTime
            );

            yield return null;
        }

        pedestrian.position = destination.position;
    }
}
