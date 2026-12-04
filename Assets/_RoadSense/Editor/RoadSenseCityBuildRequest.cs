using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RoadSense.CityDesign.Editor
{
    // Local, explicit one-shot build queue. No network listener or arbitrary code execution.
    // Only acts on Temp/RoadSenseCity.command written for this project.
    [InitializeOnLoad]
    internal static class RoadSenseCityBuildRequest
    {
        const string Request = "Temp/RoadSenseCity.command";
        static double nextCheck;
        static RoadSenseCityBuildRequest() { EditorApplication.update += Poll; }
        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 2;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Request)) return;
            string command = "unread request";
            try
            {
                command = File.ReadAllText(Request).Trim();
                File.Delete(Request); // Consume before dispatch: never automatically replay on failure/reload.
                Directory.CreateDirectory("Logs/CityRedesign");
                switch (command)
                {
                    case "build": RoadSenseCityBuilder.Build(); break;
                    case "validate": RoadSenseCityReview.Validate(); break;
                    case "capture": RoadSenseCityReview.Capture(); break;
                    case "inspect-roads": RoadSurfaceSmoothing.Inspect("before"); break;
                    case "smooth-roads": RoadSurfaceSmoothing.Apply(); break;
                    case "inspect-environment": RoadEnvironmentInspection.Inspect(); break;
                    case "populate-environment": EnvironmentPopulate.Populate(); break;
                    case "repair-environment": UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity"); RoadEnvironmentRepair.Apply(); break;
                    case "validate-environment": RoadEnvironmentRepair.Validate(); break;
                    case "review-environment": RoadEnvironmentReview.Reopen(); break;
                    case "refine-environment": RoadEnvironmentRepair.Refine(); break;
                    case "finish-environment": RoadEnvironmentRepair.FinishJoins(); break;
                    case "detail-environment": RoadEnvironmentRepair.Detail(); break;
                    case "play-environment": RoadEnvironmentPlayCheck.Run(); break;
                    case "setup-porsche": PorscheSetup.Build(); break;
                    case "resize-porsche": PorscheSetup.ResizeAndSave(); break;
                    case "appearance-porsche": PorscheSetup.Appearance(); break;
                    case "reopen-latest": UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/latestscene.unity"); break;
                    case "play-porsche": PorschePlayCheck.Run(); break;
                    case "play-scenario": ScenarioSelectionPlayCheck.Run(); break;
                    case "build-pedestrian-crossing": PedestrianCrossingScenarioBuilder.Build(); break;
                    case "validate-pedestrian-crossing": PedestrianCrossingScenarioBuilder.Validate(); break;
                    case "capture-pedestrian-crossing": PedestrianCrossingScenarioBuilder.Capture(); break;
                    case "apply-parking-lot-materials": ParkingLotMaterialSetup.Apply(); break;

                    case "clear-scenario-pending": UnityEditor.SessionState.SetBool("ScenarioSelectionPlayCheck.pending", false); break;
                    case "review-porsche": PorscheSetup.Review(); break;
                    case "fix-porsche-winding": PorscheSetup.FixWinding(); break;
                    case "scan-environment": RoadEnvironmentReview.Scan(); break;
                    case "clear-parking": RoadEnvironmentRepair.ClearParking(); break;
                    case "clear-trees": RoadEnvironmentRepair.RemoveBlockedTrees(); break;
                    case "save-environment": RoadEnvironmentRepair.Validate(); UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); RoadEnvironmentReview.Probe(); RoadEnvironmentReview.Capture(); break;
                    default: throw new InvalidOperationException("Unknown city command: " + command);
                }
                File.WriteAllText("Logs/CityRedesign/request-result.txt", command + " completed " + DateTime.Now.ToString("s"));
            }
            catch (Exception e)
            {
                // Avoid repeatedly attempting an unreadable or undeletable request.
                nextCheck = EditorApplication.timeSinceStartup + 2;
                try
                {
                    Directory.CreateDirectory("Logs/CityRedesign");
                    File.WriteAllText("Logs/CityRedesign/request-result.txt", command + " FAILED\n" + e);
                }
                catch (Exception outputError) { Debug.LogException(outputError); }
                Debug.LogException(e);
            }
        }
    }
}
