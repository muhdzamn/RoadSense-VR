using UnityEngine;

public class CityGenerator : MonoBehaviour
{
    public MireldAI ai;
    public CitySpawner spawner;

    void Start()
    {
        GenerateCity();
    }


    public void GenerateCity()
    {
        string prompt = @"
Create a connected Malaysian urban driving city layout within x/z -500 to 500 metres.
Use metres, flat roads at y=0, and shared endpoints for connected segments.
Roads are straight segments with start and end coordinate objects, never isolated points.
Keep buildings clear of the road corridors. Return at most 200 roads and 200 buildings.

Return ONLY JSON.
No explanation.
Format:

{
""buildings"": [
{""x"":0,""y"":0,""z"":20},
{""x"":20,""y"":0,""z"":20}
],

""roads"": [
{""start"":{""x"":0,""y"":0,""z"":0},""end"":{""x"":0,""y"":0,""z"":100}},
{""start"":{""x"":0,""y"":0,""z"":100},""end"":{""x"":100,""y"":0,""z"":100}}
]
}

";


        if (ai == null || spawner == null)
        {
            Debug.LogError("Assign the AI client and city spawner before generating.");
            return;
        }
        ai.AskAI(prompt, HandleAIResponse);
    }


    void HandleAIResponse(string response)
    {
        if (string.IsNullOrWhiteSpace(response)) return;


        int start = response.IndexOf("{");
        int end = response.LastIndexOf("}");


        if(start < 0 || end <= start)
        {
            Debug.LogError("JSON tidak jumpa");
            return;
        }


        string json = response.Substring(
            start,
            end - start + 1
        );


        CityData city;
        try
        {
            ChatResponse envelope = JsonUtility.FromJson<ChatResponse>(json);
            if (envelope != null && envelope.choices != null && envelope.choices.Length > 0)
            {
                string content = envelope.choices[0]?.message?.content;
                if (string.IsNullOrWhiteSpace(content)) throw new System.ArgumentException("Missing message content.");
                start = content.IndexOf('{');
                end = content.LastIndexOf('}');
                if (start < 0 || end <= start) throw new System.ArgumentException("Missing layout JSON.");
                json = content.Substring(start, end - start + 1);
            }
            city = JsonUtility.FromJson<CityData>(json);
            if (city == null || city.roads == null || city.buildings == null || city.roads.Length > 200 || city.buildings.Length > 200)
                throw new System.ArgumentException("Invalid or oversized city arrays.");
            foreach (BuildingData building in city.buildings)
                if (building == null || !ValidPosition(building.x, building.y, building.z)) throw new System.ArgumentException("Invalid building position.");
            foreach (RoadData road in city.roads)
                if (road == null || road.start == null || road.end == null ||
                    !ValidPosition(road.start.x, road.start.y, road.start.z) ||
                    !ValidPosition(road.end.x, road.end.y, road.end.z) ||
                    road.start.y != 0f || road.end.y != 0f ||
                    Vector3.Distance(road.start.ToVector3(), road.end.ToVector3()) < 0.1f)
                    throw new System.ArgumentException("Invalid road segment.");
        }
        catch (System.ArgumentException exception)
        {
            Debug.LogError("City layout rejected: " + exception.Message);
            return;
        }
        if (spawner == null || spawner.roadPrefab == null || (city.buildings.Length > 0 && spawner.buildingPrefab == null))
        {
            Debug.LogError("Missing city spawner or required prefab.");
            return;
        }


        foreach(BuildingData building in city.buildings)
        {
            spawner.SpawnBuilding(
                new Vector3(
                    building.x,
                    building.y,
                    building.z
                )
            );
        }


        foreach(RoadData road in city.roads)
        {
            spawner.SpawnRoad(
                road.start.ToVector3(), road.end.ToVector3()
            );
        }


        Debug.Log("CITY GENERATED!");
    }



    [System.Serializable]
    public class CityData
    {
        public BuildingData[] buildings;
        public RoadData[] roads;
    }


    [System.Serializable]
    public class BuildingData
    {
        public float x;
        public float y;
        public float z;
    }


    [System.Serializable]
    public class RoadData
    {
        public PositionData start;
        public PositionData end;
    }

    [System.Serializable]
    public class PositionData
    {
        public float x;
        public float y;
        public float z;
        public Vector3 ToVector3() { return new Vector3(x, y, z); }
    }

    private static bool ValidPosition(float horizontal, float height, float depth)
    {
        return !float.IsNaN(horizontal) && !float.IsNaN(height) && !float.IsNaN(depth) &&
            Mathf.Abs(horizontal) <= 500f && Mathf.Abs(depth) <= 500f && Mathf.Abs(height) <= 100f;
    }

    [System.Serializable]
    private class ChatResponse { public Choice[] choices; }
    [System.Serializable]
    private class Choice { public Message message; }
    [System.Serializable]
    private class Message { public string content; }
}
