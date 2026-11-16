#if !UNITY_WEBGL
using System.Collections.Generic;
using UnityEngine;
using Firebase;
using Firebase.Firestore;
using Firebase.Extensions;

public class FirebaseTest : MonoBehaviour
{
    private FirebaseFirestore db;

    private void Start()
    {
        Debug.Log("Starting Firebase...");

        FirebaseApp.CheckAndFixDependenciesAsync()
            .ContinueWithOnMainThread(task =>
            {
                DependencyStatus status = task.Result;

                if (status == DependencyStatus.Available)
                {
                    db = FirebaseFirestore.DefaultInstance;

                    Debug.Log("Firebase OK");

                    TestFirestore();
                }
                else
                {
                    Debug.LogError(
                        "Firebase dependency error: " + status
                    );
                }
            });
    }

    private void TestFirestore()
    {
        DocumentReference document =
            db.Collection("system_test")
              .Document("day1_test");

        Dictionary<string, object> data =
            new Dictionary<string, object>
            {
                { "project", "RoadSense VR" },
                { "platform", "Windows" },
                { "day", 1 },
                { "status", "Working" },
                { "timestamp", Timestamp.GetCurrentTimestamp() }
            };

        document.SetAsync(data)
            .ContinueWithOnMainThread(task =>
            {
                if (task.IsCompletedSuccessfully)
                {
                    Debug.Log("Firestore write successful!");
                }
                else
                {
                    Debug.LogError(
                        "Firestore write failed: " +
                        task.Exception
                    );
                }
            });
    }
}
#else
using UnityEngine;

// Native Firebase SDK plugins are not WebGL-compatible. Production history uses
// the authenticated Node backend through TrainingResultReporter instead.
public class FirebaseTest : MonoBehaviour
{
    private void Start()
    {
        Debug.Log("Native Firebase test disabled in WebGL; training history uses the backend WebSocket bridge.");
    }
}
#endif