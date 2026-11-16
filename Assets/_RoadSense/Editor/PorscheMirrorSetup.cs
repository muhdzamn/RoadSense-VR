#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoadSense.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class PorscheMirrorSetup
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity", ReportPath = "Logs/DrivingPorsche/mirror-setup-validation.json", TextureFolder = "Assets/_RoadSense/Materials/Porsche";
    static readonly Vector3 LeftLocal = new Vector3(-1.02f, .86f, 0f), RightLocal = new Vector3(1.02f, .86f, 0f);
    static readonly string[] GlassPaths = { "Assets/_RoadSense/Porsche/Material_6.mat", "Assets/_RoadSense/Porsche/Material_96.mat", "Assets/_RoadSense/Porsche/Material_97.mat" };
    [Serializable] sealed class Report
    {
        public string scene, status, leftMirrorLocal, rightMirrorLocal;
        public bool passed, singlePorsche, singleAudioListener, referencesAssigned, windshieldClear, mirrorCamerasConfigured, mirrorUiConfigured, mirrorPerformanceConfigured, mirrorTexturesEfficient, mirrorDefaultsDisabled, sceneClean;
        public List<string> errors = new List<string>();
    }
    public static void Build()
    {
        PorscheGlobalSetup.Build();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var car = FindCar();
        var leftPoint = EnsurePoint(car.transform, "LeftMirrorCameraPoint", LeftLocal);
        var rightPoint = EnsurePoint(car.transform, "RightMirrorCameraPoint", RightLocal);
        if (!AssetDatabase.IsValidFolder(TextureFolder)) AssetDatabase.CreateFolder("Assets/_RoadSense/Materials", "Porsche");
        var leftTexture = EnsureTexture("LeftMirror"); var rightTexture = EnsureTexture("RightMirror");
        car.leftMirrorCamera = EnsureMirrorCamera(leftPoint, "Left Side Mirror Camera", leftTexture);
        car.rightMirrorCamera = EnsureMirrorCamera(rightPoint, "Right Side Mirror Camera", rightTexture);
        car.leftMirrorPoint = leftPoint; car.rightMirrorPoint = rightPoint; car.leftMirrorTexture = leftTexture; car.rightMirrorTexture = rightTexture;
        car.mirrorUiRoot = EnsureMirrorUi(car.transform, leftTexture, rightTexture);
        foreach (string path in GlassPaths) ConfigureClearGlass(AssetDatabase.LoadAssetAtPath<Material>(path), path);
        EditorUtility.SetDirty(car); AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save Driving scene");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Validate(false);
    }
    public static void Validate() { EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); Validate(true); }
    static void Validate(bool exit)
    {
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var car = cars.FirstOrDefault();
        var listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(l => l.isActiveAndEnabled).ToArray();
        var rawImages = car && car.mirrorUiRoot ? car.mirrorUiRoot.GetComponentsInChildren<RawImage>(true) : Array.Empty<RawImage>();
        var mirrorData = car ? new[] { car.leftMirrorCamera, car.rightMirrorCamera }.Where(c => c).Select(c => c.GetComponent<UniversalAdditionalCameraData>()).Where(d => d).ToArray() : Array.Empty<UniversalAdditionalCameraData>();
        var report = new Report
        {
            scene = ScenePath, singlePorsche = cars.Length == 1, singleAudioListener = listeners.Length <= 1,
            referencesAssigned = car && car.leftMirrorPoint && car.rightMirrorPoint && car.leftMirrorCamera && car.rightMirrorCamera && car.mirrorUiRoot && car.leftMirrorTexture && car.rightMirrorTexture,
            windshieldClear = GlassPaths.Select(path => AssetDatabase.LoadAssetAtPath<Material>(path)).All(m => m && m.shader && m.shader.name == "Universal Render Pipeline/Unlit" && m.GetTexture("_BaseMap") == null && m.GetColor("_BaseColor").a > .02f && m.GetColor("_BaseColor").a <= .1f && m.GetFloat("_Surface") == 1f && m.GetFloat("_ZWrite") == 0f),
            mirrorCamerasConfigured = car && car.leftMirrorCamera && car.rightMirrorCamera && car.leftMirrorCamera != car.rightMirrorCamera && car.leftMirrorCamera.targetTexture == car.leftMirrorTexture && car.rightMirrorCamera.targetTexture == car.rightMirrorTexture && car.leftMirrorCamera.targetTexture != car.rightMirrorCamera.targetTexture,
            mirrorUiConfigured = car && car.mirrorUiRoot && rawImages.Length == 2 && rawImages.All(i => i.texture && !i.raycastTarget) && car.mirrorUiRoot.GetComponent<Canvas>() && car.mirrorUiRoot.GetComponent<Canvas>().sortingOrder == 120 && car.mirrorUiRoot.transform.parent == null && Vector3.Distance(car.mirrorUiRoot.transform.localScale, Vector3.one) < .001f,
            mirrorPerformanceConfigured = car && car.leftMirrorCamera && car.rightMirrorCamera && mirrorData.Length == 2 && mirrorData.All(d => !d.renderPostProcessing && !d.renderShadows && d.volumeLayerMask.value == 0) && new[] { car.leftMirrorCamera, car.rightMirrorCamera }.All(c => !c.GetComponent<AudioListener>() && c.farClipPlane <= 100f && !c.allowHDR && !c.allowMSAA),
            mirrorTexturesEfficient = car && car.leftMirrorTexture && car.rightMirrorTexture && new[] { car.leftMirrorTexture, car.rightMirrorTexture }.All(t => t.width == 384 && t.height == 192 && t.depth == 16 && t.antiAliasing == 1 && !t.useMipMap),
            mirrorDefaultsDisabled = car && car.leftMirrorCamera && car.rightMirrorCamera && car.mirrorUiRoot && !car.leftMirrorCamera.enabled && !car.rightMirrorCamera.enabled && !car.mirrorUiRoot.activeSelf,
            sceneClean = !SceneManager.GetActiveScene().isDirty,
            leftMirrorLocal = car && car.leftMirrorPoint ? car.leftMirrorPoint.localPosition.ToString() : "missing",
            rightMirrorLocal = car && car.rightMirrorPoint ? car.rightMirrorPoint.localPosition.ToString() : "missing"
        };
        foreach (var name in new[] { "singlePorsche", "singleAudioListener", "referencesAssigned", "windshieldClear", "mirrorCamerasConfigured", "mirrorUiConfigured", "mirrorPerformanceConfigured", "mirrorTexturesEfficient", "mirrorDefaultsDisabled", "sceneClean" })
            if (!(bool)typeof(Report).GetField(name).GetValue(report)) report.errors.Add(name);
        report.passed = report.errors.Count == 0; report.status = report.passed ? "passed" : "failed";
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)); File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
        if (!report.passed && !exit) throw new InvalidOperationException("Mirror setup validation failed: " + string.Join(", ", report.errors));
        if (exit) EditorApplication.Exit(report.passed ? 0 : 1);
    }
    static BeginnerPorsche FindCar()
    {
        var cars = UnityEngine.Object.FindObjectsByType<BeginnerPorsche>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (cars.Length != 1) throw new InvalidOperationException("Expected exactly one Porsche, found " + cars.Length);
        return cars[0];
    }
    static Transform EnsurePoint(Transform parent, string name, Vector3 position)
    {
        var point = parent.Find(name); if (!point) { point = new GameObject(name).transform; point.SetParent(parent, false); }
        point.localPosition = position; point.localRotation = Quaternion.identity; point.localScale = Vector3.one; return point;
    }
    static RenderTexture EnsureTexture(string name)
    {
        string path = TextureFolder + "/" + name + ".renderTexture"; var texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
        if (!texture) { texture = new RenderTexture(384, 192, 16, RenderTextureFormat.ARGB32); AssetDatabase.CreateAsset(texture, path); }
        texture.name = name; texture.width = 384; texture.height = 192; texture.depth = 16; texture.antiAliasing = 1; texture.filterMode = FilterMode.Bilinear; texture.wrapMode = TextureWrapMode.Clamp; texture.useMipMap = false; texture.autoGenerateMips = false;
        EditorUtility.SetDirty(texture); return texture;
    }
    static Camera EnsureMirrorCamera(Transform point, string name, RenderTexture texture)
    {
        var child = point.Find(name); var go = child ? child.gameObject : new GameObject(name); if (!child) go.transform.SetParent(point, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.layer = 0;
        var camera = go.GetComponent<Camera>(); if (!camera) camera = go.AddComponent<Camera>();
        camera.targetTexture = texture; camera.fieldOfView = 48f; camera.nearClipPlane = .025f; camera.farClipPlane = 80f; camera.clearFlags = CameraClearFlags.Skybox; camera.cullingMask = ~(1 << 5);
        camera.allowHDR = false; camera.allowMSAA = false; camera.useOcclusionCulling = false; camera.stereoTargetEye = StereoTargetEyeMask.None; camera.enabled = false;
        var data = go.GetComponent<UniversalAdditionalCameraData>(); if (!data) data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderType = CameraRenderType.Base; data.renderPostProcessing = false; data.renderShadows = false; data.volumeLayerMask = 0; data.antialiasing = AntialiasingMode.None; data.allowXRRendering = false; data.requiresColorOption = CameraOverrideOption.Off; data.requiresDepthOption = CameraOverrideOption.Off; data.SetRenderer(-1);
        if (go.GetComponent<AudioListener>()) UnityEngine.Object.DestroyImmediate(go.GetComponent<AudioListener>());
        return camera;
    }
    static GameObject EnsureMirrorUi(Transform parent, RenderTexture left, RenderTexture right)
    {
        var canvas = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.name == "Porsche Mirror UI");
        var go = canvas ? canvas.gameObject : new GameObject("Porsche Mirror UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(null, false); go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 120;
        var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
        EnsureMirrorPanel(go.transform, "Left Mirror", left, true); EnsureMirrorPanel(go.transform, "Right Mirror", right, false); go.SetActive(false); return go;
    }
    static void EnsureMirrorPanel(Transform parent, string name, Texture texture, bool left)
    {
        var child = parent.Find(name); var go = child ? child.gameObject : new GameObject(name, typeof(RectTransform), typeof(RawImage)); if (!child) go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(left ? 0f : 1f, 0f); rect.pivot = new Vector2(left ? 0f : 1f, 0f); rect.anchoredPosition = new Vector2(left ? 20f : -20f, 20f); rect.sizeDelta = new Vector2(250, 115);
        var image = go.GetComponent<RawImage>(); image.texture = texture; image.color = Color.white; image.raycastTarget = false; image.uvRect = new Rect(0, 0, 1, 1);
    }
    static void ConfigureClearGlass(Material material, string path)
    {
        if (!material) throw new InvalidOperationException("Missing Porsche glass material: " + path);
        material.shader = Shader.Find("Universal Render Pipeline/Unlit"); material.SetTexture("_BaseMap", null); material.SetTexture("_MainTex", null);
        var tint = new Color(.82f, .93f, 1f, .08f); material.SetColor("_BaseColor", tint); material.SetColor("_Color", tint);
        material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 0f); material.SetFloat("_SrcBlend", 1f); material.SetFloat("_DstBlend", 10f); material.SetFloat("_ZWrite", 0f); material.SetFloat("_Cull", 0f);
        material.SetOverrideTag("RenderType", "Transparent"); material.renderQueue = 3000; material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.DisableKeyword("_ALPHATEST_ON"); material.DisableKeyword("_ALPHAPREMULTIPLY_ON"); material.SetShaderPassEnabled("MOTIONVECTORS", false); EditorUtility.SetDirty(material);
    }
}
#endif
