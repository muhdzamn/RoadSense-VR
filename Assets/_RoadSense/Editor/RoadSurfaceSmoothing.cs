using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class RoadSurfaceSmoothing
{
    const string Output = "Logs/RoadSmoothing";
    [Serializable] class Snapshot { public string layout; public Road[] roads; }
    [Serializable] class Road { public string name; public bool valid; public string[] materials; }
    internal static Renderer[] Roads()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/_RoadSense/Scenes/latestscene.unity" || EditorApplication.isPlaying)
            throw new InvalidOperationException("Open latestscene in Edit mode first.");
        return scene.GetRootGameObjects().Where(g => g.name.StartsWith("Road_", StringComparison.Ordinal))
            .SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
    }
    [MenuItem("Tools/RoadSense/Smooth Road Appearance")]
    internal static void Apply()
    {
        var roads = Roads();
        var scene = SceneManager.GetActiveScene();
        // ponytail: one appearance pass; undo/restore the backup before retuning.
        if (roads.SelectMany(r => r.sharedMaterials).Any(m => m && AssetDatabase.GetAssetPath(m).StartsWith("Assets/_RoadSense/RoadSurfaceMaterials/", StringComparison.Ordinal)))
            throw new InvalidOperationException("Already smoothed; undo or restore the backup before reapplying.");
        Inspect("before");
        Directory.CreateDirectory(Output + "/Backup");
        File.Copy(scene.path, Output + "/Backup/latestscene.unity", true);
        const string folder = "Assets/_RoadSense/RoadSurfaceMaterials";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/_RoadSense", "RoadSurfaceMaterials");
        var sources = roads.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
        var textures = sources.SelectMany(m => new[] { m.GetTexture("_BaseMap"), m.GetTexture("_BumpMap") }).Where(t => t).Distinct().ToArray();
        foreach (var texture in textures)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer || !path.StartsWith("Assets/_RoadSense/Models/Roads/", StringComparison.Ordinal)) continue;
            File.Copy(path + ".meta", Output + "/Backup/" + AssetDatabase.AssetPathToGUID(path) + ".meta", true);
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.SaveAndReimport();
        }
        var replacements = new System.Collections.Generic.Dictionary<Material, Material>();
        foreach (var source in sources)
        {
            if (!source || !source.GetTexture("_BaseMap")) throw new InvalidOperationException("Missing road material/texture.");
            string model = AssetDatabase.GetAssetPath(source);
            string label = Path.GetFileName(Path.GetDirectoryName(model)) + "_" + source.name;
            string path = folder + "/" + label + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(source); AssetDatabase.CreateAsset(material, path); }
            bool asphalt = source.name == "Road1Mtl" || (model.Contains("/Road_01/") && source.name == "Part6Mtl");
            bool yellow = source.name == "Roadmarking1Mtl" || (model.Contains("/Road_01/") && source.name == "Part2Mtl");
            bool paint = source.name.StartsWith("Roadmarking", StringComparison.Ordinal) || (model.Contains("/Road_01/") && (source.name == "Part2Mtl" || source.name == "Part4Mtl"));
            Color tint = asphalt ? new Color(.22f, .235f, .25f, 1) : yellow ? new Color(.95f, .72f, .18f, 1) : paint ? new Color(.88f, .88f, .85f, 1) : new Color(.62f, .63f, .64f, 1);
            if (model.Contains("/Road_Closed_01/")) tint = source.GetColor("_BaseColor");
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", 0);
            material.SetFloat("_Smoothness", asphalt ? .22f : .15f);
            material.SetFloat("_BumpScale", asphalt ? .18f : .3f);
            material.SetTexture("_MetallicGlossMap", null);
            material.DisableKeyword("_METALLICSPECGLOSSMAP");
            material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(material);
            replacements[source] = material;
        }
        Undo.RecordObjects(roads, "Smooth Road Appearance");
        foreach (var renderer in roads)
        {
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => replacements[m]).ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        Inspect("after");
        var before = JsonUtility.FromJson<Snapshot>(File.ReadAllText(Output + "/before.json"));
        var after = JsonUtility.FromJson<Snapshot>(File.ReadAllText(Output + "/after.json"));
        if (before.layout != after.layout || after.roads.Any(r => !r.valid))
        {
            Undo.PerformUndo();
            throw new InvalidOperationException("Road smoothing invariant failed; renderer changes undone.");
        }
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new IOException("Scene save failed.");
        SceneView.RepaintAll();
        Debug.Log("Road appearance smoothed; transforms, meshes, colliders unchanged: " + roads.Length + " renderers.");
    }
    internal static void Inspect(string file)
    {
        var scene = SceneManager.GetActiveScene();
        var roads = Roads();
        var layout = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Select(t => new { id = t.GetEntityId().ToString(), parent = t.parent ? t.parent.GetEntityId().ToString() : "root",
                t.name, pos = t.localPosition, rot = t.localRotation, scale = t.localScale,
                mesh = t.GetComponent<MeshFilter>() ? EditorJsonUtility.ToJson(t.GetComponent<MeshFilter>()) : "",
                colliders = t.GetComponents<Collider>().Select(c => EditorJsonUtility.ToJson(c)).ToArray() }).ToArray();
        var data = new Snapshot { layout = string.Join("\n", layout.Select(x => x.id + "|" + x.parent + "|" + x.name + "|" +
            JsonUtility.ToJson(x.pos) + "|" + JsonUtility.ToJson(x.rot) + "|" + JsonUtility.ToJson(x.scale) + "|" + x.mesh + "|" + string.Join("|", x.colliders))),
            roads = roads.Select(r => new Road { name = r.transform.root.name + "/" + r.name,
                valid = r.sharedMaterials.Length > 0 && r.sharedMaterials.All(m => m && m.shader.name == "Universal Render Pipeline/Lit" &&
                    m.GetTexture("_BaseMap") && m.GetTexture("_BaseMap").anisoLevel >= 8),
                materials = r.sharedMaterials.Select(m => m ? m.name + "|" + m.shader.name + "|" + AssetDatabase.GetAssetPath(m) + "|" +
                    (m.mainTexture ? AssetDatabase.GetAssetPath(m.mainTexture) : "NO TEXTURE") : "NULL").ToArray() }).ToArray() };
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/" + file + ".json", JsonUtility.ToJson(data, true));
    }
}
