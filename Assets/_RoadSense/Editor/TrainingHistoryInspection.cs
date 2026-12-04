#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Scenarios;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TrainingHistoryInspection
{
    [Serializable] sealed class Report
    {
        public string scene;
        public int lessonManagers, drivingScores, emergencyManagers, reverseParkingManagers, pedestrianManagers, selectionSystems;
        public List<string> lessonStates = new List<string>();
        public List<string> scoreInstances = new List<string>();
    }
    public static void Run()
    {
        const string scenePath = "Assets/_RoadSense/Scenes/driving.unity";
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var lessons = UnityEngine.Object.FindObjectsByType<LessonManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var scores = UnityEngine.Object.FindObjectsByType<DrivingScore>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var report = new Report
        {
            scene = scenePath,
            lessonManagers = lessons.Length,
            drivingScores = scores.Length,
            emergencyManagers = UnityEngine.Object.FindObjectsByType<EmergencyBrakingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            reverseParkingManagers = UnityEngine.Object.FindObjectsByType<ReverseParkingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            pedestrianManagers = UnityEngine.Object.FindObjectsByType<ReferencePedestrianCrossingScenario>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            selectionSystems = UnityEngine.Object.FindObjectsByType<ScenarioSelectionSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length
        };
        report.lessonStates.AddRange(lessons.Select(l => l.name + " active=" + l.gameObject.activeInHierarchy));
        report.scoreInstances.AddRange(scores.Select(s => s.name + " active=" + s.gameObject.activeInHierarchy + " overall=" + s.Overall));
        Directory.CreateDirectory(Path.GetDirectoryName("Logs/TrainingHistory"));
        File.WriteAllText("Logs/TrainingHistory/unity-inspection.json", JsonUtility.ToJson(report, true));
    }
}
#endif
