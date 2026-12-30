using System.Collections.Generic;
using IssizOrman.Core;
using UnityEngine;
using UnityEngine.AI;

namespace IssizOrman.AI
{
    /// <summary>
    /// Populates the 260m x 270m Issiz Orman wilderness with randomized hunting wolf packs on each run.
    /// Guarantees NavMesh reachability, safe exclusion zones (hero spawn, shrines, boss arena),
    /// organic scale/pack-size variety, and EnemySimulationLod attachment for steady framerate.
    /// </summary>
    public class ForestWolfSpawner : MonoBehaviour
    {
        [Header("Spawn Template")]
        [SerializeField] private GameObject wolfPrefab;
        [SerializeField] private Transform spawnedContainer;

        [Header("Randomized Pack Density")]
        [SerializeField] private int minDynamicWolves = 14;
        [SerializeField] private int maxDynamicWolves = 18;
        [SerializeField] private int minPackSize = 2;
        [SerializeField] private int maxPackSize = 3;

        [Header("Forest Wilderness Bounds (260m x 270m Terrain)")]
        [SerializeField] private Vector2 spawnXRange = new Vector2(-56f, 56f);
        [SerializeField] private Vector2 spawnZRange = new Vector2(18f, 110f);
        [SerializeField] private float minSpacingBetweenPacks = 15f;
        [SerializeField] private float packMemberSpread = 4.2f;

        [Header("Safe Exclusion Zones")]
        [SerializeField] private Vector3 playerSpawnExclusionCenter = new Vector3(0f, 0f, 2f);
        [SerializeField] private float playerSpawnExclusionRadius = 19f;
        [SerializeField] private Vector3 kutShrineExclusionCenter = new Vector3(18.8f, 0f, 83.4f);
        [SerializeField] private float kutShrineExclusionRadius = 11f;
        [SerializeField] private float bossArenaMinZ = 111f;
        [SerializeField] private float bossArenaHalfWidthX = 18f;

        private readonly List<GameObject> _spawnedWolves = new List<GameObject>(24);
        private readonly List<Vector3> _chosenPackCenters = new List<Vector3>(12);
        private bool _subscribed;

        public int SpawnedWolfCount => _spawnedWolves.Count;

        public void ConfigureTemplate(GameObject prefab, Transform container = null)
        {
            wolfPrefab = prefab;
            if (container != null)
                spawnedContainer = container;
        }

        private void Start()
        {
            TrySubscribeGameManager();
            SpawnRandomizedForestPacks();
        }

        private void OnDisable()
        {
            if (_subscribed)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null)
                {
                    gm.OnRunStarted -= HandleRunStarted;
                }
            }
            _subscribed = false;
        }

        public void SpawnRandomizedForestPacks()
        {
            ClearSpawnedWolves();

            if (wolfPrefab == null)
                return;

            Transform parent = spawnedContainer != null ? spawnedContainer : transform;
            int targetCount = Random.Range(
                Mathf.Max(4, minDynamicWolves),
                Mathf.Max(minDynamicWolves, maxDynamicWolves) + 1);

            _chosenPackCenters.Clear();
            int spawned = 0;
            int attempts = 0;
            const int maxAttempts = 140;

            while (spawned < targetCount && attempts < maxAttempts)
            {
                attempts++;
                float rx = Random.Range(spawnXRange.x, spawnXRange.y);
                float rz = Random.Range(spawnZRange.x, spawnZRange.y);
                Vector3 candidate = new Vector3(rx, 0.5f, rz);

                if (IsInsideExclusionZone(candidate))
                    continue;

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit centerHit, 4.0f, NavMesh.AllAreas))
                    continue;

                if (IsInsideExclusionZone(centerHit.position) || IsTooCloseToExistingPack(centerHit.position))
                    continue;

                _chosenPackCenters.Add(centerHit.position);

                int remaining = targetCount - spawned;
                int packSize = Mathf.Min(remaining, Random.Range(Mathf.Max(1, minPackSize), Mathf.Max(minPackSize, maxPackSize) + 1));

                for (int m = 0; m < packSize; m++)
                {
                    Vector3 memberPos = centerHit.position;
                    if (m > 0)
                    {
                        float angle = (m * 125f + Random.Range(-30f, 30f)) * Mathf.Deg2Rad;
                        float dist = Random.Range(2.1f, packMemberSpread);
                        Vector3 offsetCand = centerHit.position + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                        if (NavMesh.SamplePosition(offsetCand, out NavMeshHit memberHit, 3.0f, NavMesh.AllAreas) &&
                            !IsInsideExclusionZone(memberHit.position))
                        {
                            memberPos = memberHit.position;
                        }
                    }

                    Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                    GameObject wolfGo = Instantiate(wolfPrefab, memberPos, rot, parent);
                    wolfGo.name = $"Wolf_Roamer_{spawned + 1:D2}";

                    // Subtle organic variation across wild wolves (0.93..1.09)
                    float scaleVar = Random.Range(0.93f, 1.09f);
                    wolfGo.transform.localScale = wolfPrefab.transform.localScale * scaleVar;

                    if (wolfGo.GetComponent<EnemySimulationLod>() == null)
                    {
                        wolfGo.AddComponent<EnemySimulationLod>();
                    }

                    _spawnedWolves.Add(wolfGo);
                    spawned++;
                }
            }
        }

        private void ClearSpawnedWolves()
        {
            for (int i = _spawnedWolves.Count - 1; i >= 0; i--)
            {
                if (_spawnedWolves[i] != null)
                {
                    Destroy(_spawnedWolves[i]);
                }
            }
            _spawnedWolves.Clear();
        }

        private bool IsInsideExclusionZone(Vector3 pos)
        {
            if (HorizDistSq(pos, playerSpawnExclusionCenter) < playerSpawnExclusionRadius * playerSpawnExclusionRadius)
                return true;

            if (HorizDistSq(pos, kutShrineExclusionCenter) < kutShrineExclusionRadius * kutShrineExclusionRadius)
                return true;

            if (pos.z >= bossArenaMinZ && Mathf.Abs(pos.x) <= bossArenaHalfWidthX)
                return true;

            return false;
        }

        private bool IsTooCloseToExistingPack(Vector3 pos)
        {
            float minSq = minSpacingBetweenPacks * minSpacingBetweenPacks;
            for (int i = 0; i < _chosenPackCenters.Count; i++)
            {
                if (HorizDistSq(pos, _chosenPackCenters[i]) < minSq)
                    return true;
            }
            return false;
        }

        private void TrySubscribeGameManager()
        {
            GameManager gm = GameManager.Instance;
            if (_subscribed || gm == null)
                return;

            gm.OnRunStarted += HandleRunStarted;
            _subscribed = true;
        }

        private void HandleRunStarted()
        {
            SpawnRandomizedForestPacks();
        }

        private static float HorizDistSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}
