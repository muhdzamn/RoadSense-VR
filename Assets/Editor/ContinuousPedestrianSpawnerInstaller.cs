#if UNITY_EDITOR
using System.Linq;
using RoadSense.Scenarios;
using RoadSenseSpawner = RoadSense.Scenarios.ContinuousPedestrianSpawner;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ContinuousPedestrianSpawnerInstaller
{
    private const string NathanPath =
        "Assets/_RoadSense/Models/Characters/nathan-animated-003-walking-3d-man/source/rp_nathan_animated_003_walking.fbx";

    [MenuItem("RoadSense/Install Continuous Pedestrian Spawner")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog(
                "Exit Play Mode",
                "Stop Play Mode before installing the pedestrian spawner.",
                "OK"
            );
            return;
        }

        ReferencePedestrianCrossingScenario scenario =
            Object.FindAnyObjectByType<ReferencePedestrianCrossingScenario>(
                FindObjectsInactive.Include
            );

        if (!scenario)
        {
            EditorUtility.DisplayDialog(
                "Pedestrian Scenario Not Found",
                "Open the driving scene and make sure PedestrianCrossingScenario exists in the Hierarchy.",
                "OK"
            );
            return;
        }

        if (!scenario.player || !scenario.pedestrianStart ||
            !scenario.pedestrianEnd || !scenario.pedestrianDetectionZone ||
            !scenario.participantRoot)
        {
            EditorUtility.DisplayDialog(
                "Missing Existing References",
                "The existing pedestrian scenario is missing one or more references. Do not run the scene builder yet. First repair the existing scenario references in the Inspector.",
                "OK"
            );
            return;
        }

        Transform existing = scenario.transform.Find("ContinuousPedestrianSpawner");

        GameObject host;

        if (existing)
        {
            host = existing.gameObject;
        }
        else
        {
            host = new GameObject("ContinuousPedestrianSpawner");
            Undo.RegisterCreatedObjectUndo(host, "Create Continuous Pedestrian Spawner");
            host.transform.SetParent(scenario.transform, false);
        }

        RoadSenseSpawner spawner =
            host.GetComponent<RoadSenseSpawner>();

        if (!spawner)
            spawner = Undo.AddComponent<RoadSenseSpawner>(host);

        spawner.scenario = scenario;
        spawner.player = scenario.player.transform;
        spawner.playerCollider = scenario.player.GetComponentsInChildren<Collider>(true)
            .FirstOrDefault(c => c && !c.isTrigger);
        spawner.pedestrianDetectionZone = scenario.pedestrianDetectionZone;
        spawner.pedestrianStart = scenario.pedestrianStart;
        spawner.pedestrianEnd = scenario.pedestrianEnd;
        spawner.participantRoot = scenario.participantRoot.transform;

        GameObject nathan = AssetDatabase.LoadAssetAtPath<GameObject>(NathanPath);

        if (nathan)
            spawner.pedestrianVisualPrefabs = new[] { nathan };
        else
            spawner.pedestrianVisualPrefabs = new GameObject[0];

        if (scenario.pedestrianAnimator)
            spawner.sharedWalkController =
                scenario.pedestrianAnimator.runtimeAnimatorController;

        spawner.pedestrianSpeed = 1.35f;
        spawner.spawnInterval = 2.5f;
        spawner.arrivalDistance = 0.12f;
        spawner.maxActivePedestrians = 3;
        spawner.destinationPause = 0.35f;
        spawner.startWhenPlayerEntersDetectionZone = true;

        EditorUtility.SetDirty(spawner);
        EditorSceneManager.MarkSceneDirty(scenario.gameObject.scene);

        Selection.activeGameObject = host;

        EditorUtility.DisplayDialog(
            "Spawner Installed",
            "Continuous pedestrian spawner added without rebuilding or moving the existing crossing.\n\nThe first character is Nathan. Add more Humanoid character prefabs to Pedestrian Visual Prefabs to create a mixed group.\n\nSave the scene, then test in Play Mode.",
            "OK"
        );
    }
}
#endif
