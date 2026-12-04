using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadSense.Scenarios
{
    /// Spawns pedestrians that cross from pedestrianStart to pedestrianEnd.
    /// - totalPedestrians = 0  -> endless crowd (original behaviour)
    /// - totalPedestrians > 0  -> fixed crowd; OnAllPedestriansFinished fires when all have arrived
    public class ContinuousPedestrianSpawner : MonoBehaviour
    {
        [Header("Scene References")]
        public ReferencePedestrianCrossingScenario scenario;
        public Transform player;
        public Collider playerCollider;
        public Collider pedestrianDetectionZone;
        public Transform participantRoot;

        [Header("Pedestrian Prefabs")]
        public GameObject[] pedestrianVisualPrefabs;
        public RuntimeAnimatorController sharedWalkController;

        [Header("Crossing Points")]
        public Transform pedestrianStart;
        public Transform pedestrianEnd;

        [Header("Crowd Settings")]
        [Tooltip("0 = endless. Set to 6 for the 7-step assessment.")]
        public int totalPedestrians = 0;
        public int maxActivePedestrians = 3;
        public float spawnInterval = 2.5f;
        public int laneCount = 3;
        public float laneSpacing = 0.6f;

        [Header("Movement Settings")]
        public float pedestrianSpeed = 1.35f;
        public bool randomizeSpeed = false;
        public Vector2 speedRange = new Vector2(1.2f, 1.6f);
        public float arrivalDistance = 0.12f;
        public float destinationPause = 0.35f;

        [Header("Size Settings")]
        [Tooltip("Scales every spawned pedestrian to the same height, whatever the model's import scale.")]
        public bool normalizeHeight = true;
        public float targetHeight = 1.7f;
        [Tooltip("Random +/- variation in metres, so the crowd is not identical.")]
        public float heightVariation = 0.08f;
        [Tooltip("Switches renderers/animators on for each spawned pedestrian, in case the source object was hidden (e.g. a scene object).")]
        public bool forceVisible = true;

        [Header("Start Behaviour")]
        public bool startWhenPlayerEntersDetectionZone = true;

        [Header("Animation")]
        public string walkingBoolParameter = "IsWalking";

        public event Action OnAllPedestriansFinished;

        public bool IsRunning { get; private set; }
        public int ActivePedestrians => active.Count;
        public int FinishedPedestrians => finished;
        public IReadOnlyList<GameObject> ActiveList => active;

        readonly List<GameObject> active = new List<GameObject>();
        int spawned;
        int finished;
        bool completed;

        void Update()
        {
            if (IsRunning || completed || !startWhenPlayerEntersDetectionZone) return;
            if (!pedestrianDetectionZone) return;

            bool inside;
            if (playerCollider)
                inside = pedestrianDetectionZone.bounds.Intersects(playerCollider.bounds);
            else
                inside = player && pedestrianDetectionZone.bounds.Contains(player.position);

            if (inside) BeginCrossing();
        }

        void OnDisable()
        {
            ResetCrowd();
        }

        // ---------- Public API ----------
        public void BeginCrossing()
        {
            if (IsRunning) return;
            if (!pedestrianStart || !pedestrianEnd)
            {
                Debug.LogWarning("ContinuousPedestrianSpawner: pedestrianStart / pedestrianEnd not assigned.", this);
                return;
            }
            if (pedestrianVisualPrefabs == null || pedestrianVisualPrefabs.Length == 0)
            {
                Debug.LogWarning("ContinuousPedestrianSpawner: add at least one prefab to Pedestrian Visual Prefabs.", this);
                return;
            }

            ClearCrowd();
            completed = false;
            IsRunning = true;
            StartCoroutine(SpawnRoutine());
        }

        public void ResetCrowd()
        {
            StopAllCoroutines();
            ClearCrowd();
            IsRunning = false;
            completed = false;
        }

        // ---------- Internals ----------
        void ClearCrowd()
        {
            foreach (var p in active) if (p) Destroy(p);
            active.Clear();
            spawned = 0;
            finished = 0;
        }

        IEnumerator SpawnRoutine()
        {
            while (totalPedestrians <= 0 || spawned < totalPedestrians)
            {
                while (active.Count >= Mathf.Max(1, maxActivePedestrians))
                    yield return null;

                SpawnOne(spawned);
                spawned++;
                yield return new WaitForSeconds(spawnInterval);
            }
        }

        void SpawnOne(int index)
        {
            Vector3 a = pedestrianStart.position;
            Vector3 b = pedestrianEnd.position;

            Vector3 dir = b - a;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = pedestrianStart.forward;
            dir.Normalize();

            // spread pedestrians into lanes along the road
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            int lanes = Mathf.Max(1, laneCount);
            float offset = ((index % lanes) - (lanes - 1) * 0.5f) * laneSpacing;
            a += side * offset;
            b += side * offset;

            var prefab = pedestrianVisualPrefabs[UnityEngine.Random.Range(0, pedestrianVisualPrefabs.Length)];
            Transform parent = participantRoot ? participantRoot : transform;
            var go = Instantiate(prefab, a, Quaternion.LookRotation(dir), parent);
            go.SetActive(true);
            if (forceVisible) ForceVisible(go);
            if (normalizeHeight) NormalizeHeight(go);
            active.Add(go);

            float speed = randomizeSpeed
                ? UnityEngine.Random.Range(speedRange.x, speedRange.y)
                : pedestrianSpeed;

            StartCoroutine(Walk(go, b, speed));
        }

        IEnumerator Walk(GameObject go, Vector3 target, float speed)
        {
            Animator anim = go.GetComponentInChildren<Animator>();
            if (anim)
            {
                if (sharedWalkController) anim.runtimeAnimatorController = sharedWalkController;
                anim.applyRootMotion = false;
                SetWalking(anim, true);
            }

            while (go && Vector3.Distance(go.transform.position, target) > arrivalDistance)
            {
                go.transform.position = Vector3.MoveTowards(go.transform.position, target, speed * Time.deltaTime);
                yield return null;
            }

            if (anim) SetWalking(anim, false);

            // arrived on the opposite pavement
            finished++;
            if (totalPedestrians > 0 && finished >= totalPedestrians)
            {
                IsRunning = false;
                completed = true;
                OnAllPedestriansFinished?.Invoke();
            }

            if (destinationPause > 0f) yield return new WaitForSeconds(destinationPause);

            active.Remove(go);
            if (go) Destroy(go);
        }

        void ForceVisible(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                r.enabled = true;
                for (Transform t = r.transform; t && t != root.transform.parent; t = t.parent)
                    t.gameObject.SetActive(true);
            }
            foreach (var a in root.GetComponentsInChildren<Animator>(true))
                if (a) a.enabled = true;
        }

        void NormalizeHeight(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            if (b.size.y < 0.01f) return;

            float wanted = targetHeight + UnityEngine.Random.Range(-heightVariation, heightVariation);
            float factor = wanted / b.size.y;
            go.transform.localScale *= factor;

            // keep the feet on the ground point
            Vector3 pos = go.transform.position;
            pos.y += (go.transform.position.y - b.min.y) * (factor - 1f);
            go.transform.position = pos;
        }

        void SetWalking(Animator anim, bool value)
        {
            if (string.IsNullOrEmpty(walkingBoolParameter) || !anim.runtimeAnimatorController) return;
            foreach (var p in anim.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Bool && p.name == walkingBoolParameter)
                {
                    anim.SetBool(walkingBoolParameter, value);
                    return;
                }
            }
        }
    }
}