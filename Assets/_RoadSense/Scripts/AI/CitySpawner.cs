using UnityEngine;

public class CitySpawner : MonoBehaviour
{
    public GameObject buildingPrefab;
    public GameObject roadPrefab;

    public Transform generatedCityParent;

    public enum RoadLengthAxis { X, Z }
    public RoadLengthAxis roadLengthAxis = RoadLengthAxis.X;

    public void SpawnRoad(Vector3 start, Vector3 end)
    {
        Vector3 direction = end - start;
        if (roadPrefab == null || direction.sqrMagnitude < 0.01f)
        {
            Debug.LogError("Road prefab missing or segment too short.");
            return;
        }
        GameObject road = Instantiate(roadPrefab, Vector3.zero, Quaternion.identity);
        Bounds bounds = new Bounds();
        bool foundMesh = false;
        foreach (MeshFilter filter in road.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null) continue;
            Bounds meshBounds = filter.sharedMesh.bounds;
            Matrix4x4 matrix = road.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = Vector3.Scale(meshBounds.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                Vector3 point = matrix.MultiplyPoint3x4(meshBounds.center + offset);
                if (!foundMesh) { bounds = new Bounds(point, Vector3.zero); foundMesh = true; }
                else bounds.Encapsulate(point);
            }
        }
        int axis = roadLengthAxis == RoadLengthAxis.X ? 0 : 2;
        if (!foundMesh || bounds.size[axis] < 0.001f)
        {
            Destroy(road);
            Debug.LogError("Road prefab needs a non-empty mesh along its configured length axis.");
            return;
        }
        Vector3 scale = road.transform.localScale;
        scale[axis] = direction.magnitude / bounds.size[axis];
        road.transform.localScale = scale;
        road.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up) *
            (roadLengthAxis == RoadLengthAxis.X ? Quaternion.Euler(0f, -90f, 0f) : Quaternion.identity);
        road.transform.position = (start + end) * 0.5f - road.transform.TransformVector(bounds.center);
        road.name = "Road Segment";
        if (generatedCityParent != null) road.transform.SetParent(generatedCityParent, true);
    }


    public void SpawnBuilding(Vector3 position)
    {
        if(buildingPrefab == null)
        {
            Debug.LogError("Building prefab kosong!");
            return;
        }

        GameObject building =
            Instantiate(
                buildingPrefab,
                position,
                Quaternion.identity
            );

        if(generatedCityParent != null)
            building.transform.SetParent(generatedCityParent);

        Debug.Log("Building spawned at: " + position);
    }


    public void SpawnRoad(Vector3 position)
    {
        if(roadPrefab == null)
        {
            Debug.LogError("Road prefab kosong!");
            return;
        }

        GameObject road =
            Instantiate(
                roadPrefab,
                position,
                Quaternion.identity
            );

        if(generatedCityParent != null)
            road.transform.SetParent(generatedCityParent);

        Debug.Log("Road spawned at: " + position);
    }
}
