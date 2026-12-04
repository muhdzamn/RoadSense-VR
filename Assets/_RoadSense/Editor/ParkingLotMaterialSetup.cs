#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ParkingLotMaterialSetup
{
    const string ScenePath = "Assets/_RoadSense/Scenes/driving.unity";
    const string ModelPath = "Assets/_RoadSense/Models/Roads/parking-lot-uf/source/ParkingLotUF.fbx";
    const string TextureFolder = "Assets/_RoadSense/Models/Roads/parking-lot-uf/textures";
    const string MaterialFolder = "Assets/_RoadSense/Models/Roads/parking-lot-uf/materials";
    const string OutputFolder = "Logs/ParkingLotMaterials";

    [Serializable] sealed class SlotInfo { public string rendererPath, originalMaterial, assignedMaterial, texture; }
    [Serializable] sealed class Report
    {
        public bool passed; public string scene, objectPath; public Vector3 positionBefore, positionAfter, scaleBefore, scaleAfter; public Quaternion rotationBefore, rotationAfter;
        public int rendererCount, slotCount, texturedSlotCount, preservedUnmatchedSlots, missingScripts; public bool positionPreserved, rotationPreserved, scalePreserved, reviewCaptureWritten;
        public List<SlotInfo> slots = new List<SlotInfo>(); public List<string> availableTextures = new List<string>(), failures = new List<string>();
    }

    public static void Apply()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (SceneManager.sceneCount != 1) throw new InvalidOperationException("Open Driving alone.");
        Directory.CreateDirectory(MaterialFolder); Directory.CreateDirectory(OutputFolder); AssetDatabase.Refresh();

        var target = FindPlacedInstance(scene) ?? throw new InvalidOperationException("Placed ParkingLotUF prefab instance was not found in Driving.");
        Vector3 position = target.transform.position, scale = target.transform.localScale; Quaternion rotation = target.transform.rotation;
        var report = new Report { scene=scene.path, objectPath=PathOf(target.transform), positionBefore=position, rotationBefore=rotation, scaleBefore=scale };
        report.availableTextures.AddRange(AssetDatabase.FindAssets("t:Texture2D", new[]{TextureFolder}).Select(AssetDatabase.GUIDToAssetPath).OrderBy(x=>x));

        var textures = report.availableTextures.ToDictionary(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant(), p => AssetDatabase.LoadAssetAtPath<Texture2D>(p));
        var renderers = target.GetComponentsInChildren<Renderer>(true); report.rendererCount = renderers.Length;
        var cache = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        foreach (var renderer in renderers)
        {
            var originals = renderer.sharedMaterials; var assigned = new Material[originals.Length];
            for (int i=0;i<originals.Length;i++)
            {
                var original = originals[i]; string materialName = original ? original.name.Replace(" (Instance)", "") : "";
                var texture = TextureFor(materialName, textures);
                Material material = original;
                if (texture)
                {
                    string key = SafeName(materialName.Length == 0 ? texture.name : materialName);
                    if (!cache.TryGetValue(key, out material)) { material = CreateOrUpdateMaterial(key, original, texture, IsCutout(materialName, texture.name)); cache[key]=material; }
                    report.texturedSlotCount++;
                }
                else report.preservedUnmatchedSlots++;
                assigned[i] = material;
                report.slotCount++;
                report.slots.Add(new SlotInfo { rendererPath=PathOf(renderer.transform), originalMaterial=materialName, assignedMaterial=material?material.name:"", texture=texture?AssetDatabase.GetAssetPath(texture):"" });
            }
            renderer.sharedMaterials = assigned; EditorUtility.SetDirty(renderer);
        }

        target.transform.SetPositionAndRotation(position, rotation); target.transform.localScale = scale;
        report.positionAfter=target.transform.position; report.rotationAfter=target.transform.rotation; report.scaleAfter=target.transform.localScale;
        report.positionPreserved=Vector3.Distance(position,target.transform.position)<.00001f; report.rotationPreserved=Quaternion.Angle(rotation,target.transform.rotation)<.0001f; report.scalePreserved=Vector3.Distance(scale,target.transform.localScale)<.00001f;
        report.missingScripts=scene.GetRootGameObjects().Sum(go=>go.GetComponentsInChildren<Transform>(true).Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets(); if(!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save Driving.");
        EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single); target=FindPlacedInstance(SceneManager.GetActiveScene());
        report.reviewCaptureWritten=Capture(target);
        if(report.rendererCount==0)report.failures.Add("Parking lot has no renderers"); if(report.texturedSlotCount==0)report.failures.Add("No material slots received textures"); if(!report.positionPreserved||!report.rotationPreserved||!report.scalePreserved)report.failures.Add("Parking lot transform changed"); if(report.missingScripts!=0)report.failures.Add("Scene contains missing scripts"); if(!report.reviewCaptureWritten)report.failures.Add("Review capture was not written"); report.passed=report.failures.Count==0;
        File.WriteAllText(OutputFolder+"/validation.json",JsonUtility.ToJson(report,true)); if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
    }

    static GameObject FindPlacedInstance(Scene scene)
    {
        foreach(var go in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Select(t=>t.gameObject))
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSource(go);
            if(source && AssetDatabase.GetAssetPath(source).Equals(ModelPath,StringComparison.OrdinalIgnoreCase)) return go;
        }
        return scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Select(t=>t.gameObject).FirstOrDefault(go=>go.name.StartsWith("ParkingLot",StringComparison.OrdinalIgnoreCase)&&go.GetComponentsInChildren<Renderer>(true).Length>0);
    }

    static Texture2D TextureFor(string material, Dictionary<string,Texture2D> t)
    {
        string n=(material??"").ToLowerInvariant();
        Texture2D Find(params string[] keys){foreach(var key in keys){var hit=t.FirstOrDefault(x=>x.Key.Contains(key));if(hit.Value)return hit.Value;}return null;}
        if(n.Contains("parkinglot")||n.Contains("parking_lot")||n.Contains("innovate_parking")||n=="lambert1")return Find("parkinglot_diffuse");
        if(n.Contains("pave3")||n.Contains("pave01"))return Find("pave01");
        if(n.Contains("pave2")||n.Contains("pave02"))return Find("pave02");
        if(n.Contains("window"))return Find("windows");
        if(n.Contains("logo")||n.Contains("innovate"))return Find("innovatelogo");
        if(n.Contains("brick"))return Find("brick");
        if(n.Contains("wall"))return Find("walltexture");
        if(n.Contains("grass"))return Find("long_grass03");
        if(n.Contains("jeep")||n.Contains("car_"))return Find("car_jeep");
        if(n.Contains("reserved"))return Find("reserved_parking");
        return null;
    }

    static Material CreateOrUpdateMaterial(string name, Material original, Texture2D texture, bool cutout)
    {
        string path=MaterialFolder+"/"+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");m=new Material(shader){name=name};AssetDatabase.CreateAsset(m,path);if(original){if(original.HasProperty("_BaseColor")&&m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",original.GetColor("_BaseColor"));else if(original.HasProperty("_Color")&&m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",original.GetColor("_Color"));}}
        if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",texture); if(m.HasProperty("_MainTex"))m.SetTexture("_MainTex",texture); if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white); if(m.HasProperty("_Color"))m.SetColor("_Color",Color.white);
        if(m.HasProperty("_Smoothness")&&original&&original.HasProperty("_Glossiness"))m.SetFloat("_Smoothness",original.GetFloat("_Glossiness"));
        if(cutout){m.SetFloat("_Surface",0);m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.35f);m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=(int)RenderQueue.AlphaTest;} else {if(m.HasProperty("_AlphaClip"))m.SetFloat("_AlphaClip",0);m.DisableKeyword("_ALPHATEST_ON");m.renderQueue=-1;}
        EditorUtility.SetDirty(m);return m;
    }
    static bool IsCutout(string material,string texture){string s=(material+" "+texture).ToLowerInvariant();return s.Contains("grass")||s.Contains("reserved");}
    static string SafeName(string s){foreach(char c in Path.GetInvalidFileNameChars())s=s.Replace(c,'_');return s;}
    static string PathOf(Transform t){string p=t.name;while(t.parent){t=t.parent;p=t.name+"/"+p;}return p;}

    static bool Capture(GameObject target)
    {
        if(!target)return false;var rs=target.GetComponentsInChildren<Renderer>(true);if(rs.Length==0)return false;Bounds b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);
        var go=new GameObject("Parking Lot Material Review Camera",typeof(Camera));go.hideFlags=HideFlags.HideAndDontSave;RenderTexture rt=null;Texture2D tex=null;
        try{var cam=go.GetComponent<Camera>();float d=Mathf.Max(b.extents.magnitude*1.2f,15f);cam.transform.position=b.center+new Vector3(d*.75f,d*.7f,-d);cam.transform.rotation=Quaternion.LookRotation(b.center-cam.transform.position);cam.fieldOfView=50;cam.nearClipPlane=.1f;cam.farClipPlane=d*5;rt=new RenderTexture(1280,720,24);cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();string path=OutputFolder+"/review.png";File.WriteAllBytes(path,tex.EncodeToPNG());return File.Exists(path)&&new FileInfo(path).Length>1024;}
        finally{RenderTexture.active=null;if(rt){rt.Release();Object.DestroyImmediate(rt);}if(tex)Object.DestroyImmediate(tex);Object.DestroyImmediate(go);}
    }
}
#endif
