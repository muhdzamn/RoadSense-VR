#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
public static class DrivingPorscheRepairPlayLauncher
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/driving.unity", OpenSceneMode.Single);
        DrivingPorschePlayCheck.Run();
    }
}
#endif
