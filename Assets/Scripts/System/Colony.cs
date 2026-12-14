using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Runs one siege session: places the first tent, raises new buildings around the god,
// upgrades every building on a fixed schedule and decides the outcome.
public class Colony : MonoBehaviour
{
    public enum Phase
    {
        Waiting,
        Playing,
        Won,
        Lost
    }

    // Index 0 = tent, 1 = house, 2 = castle
    [SerializeField] private Building[] buildingPrefabs;
    [SerializeField] private float[] tierUpgradeTimes = { 120f, 240f };

    [Header("Placement")]
    [Tooltip("Distance from the god's center to the first tent")]
    [SerializeField] private float firstBuildingDistance = 0.5f;
    [SerializeField] private float firstBuildingSpread = 60f;
    [Tooltip("Seconds before the first tent sends its first group (0 = immediately)")]
    [SerializeField] private float firstSpawnDelay = 0f;
    [Tooltip("Ring around the god's center where later buildings appear (x = min, y = max)")]
    [SerializeField] private Vector2 buildingDistance = new Vector2(0.35f, 0.6f);
    [Tooltip("Minimum gap between any building and the god's body surface (stage-aware, applies to the first tent too)")]
    [SerializeField] private float minDistanceFromGod = 0.3f;
    [SerializeField] private float buildingSpacing = 0.1f;
    [SerializeField] private int placementAttempts = 20;
    [Tooltip("If every building is destroyed, a new one is raised after this many seconds")]
    [SerializeField] private float rebuildDelay = 8f;

    [Header("Growth")]
    [SerializeField] private float firstNewBuildingTime = 40f;
    [SerializeField] private float newBuildingInterval = 35f;
    [SerializeField] private int maxBuildings = 8;
    [SerializeField] private float spawnRampPerMinute = 0.15f;
    [Tooltip("Spawn speed multiplier per god stage (element 0 = stage 1). Higher = faster spawning")]
    [SerializeField] private float[] stageSpawnRate = { 1f, 1f, 1f };
    [Tooltip("Spawn speed multiplier per building tier (element 0 = tents, 1 = barracks, 2 = castles). x = at the start of a god stage, y = at the end of it; it changes smoothly with the stage progress (meals eaten / meals required)")]
    [SerializeField] private Vector2[] tierSpawnRate = { Vector2.one, Vector2.one, Vector2.one };
    [SerializeField] private int maxHumans = 80;

    [Header("Physics")]
    [SerializeField] private float groundSize = 8f;

    public Phase State { get; private set; } = Phase.Waiting;
    public bool IsPlaying => State == Phase.Playing;
    public bool GameOver => State == Phase.Won || State == Phase.Lost;
    public float Elapsed { get; private set; }
    public int Tier { get; private set; }
    public float GroundY { get; private set; }
    public float SpawnRateMultiplier =>
        (1f + spawnRampPerMinute * Elapsed / 60f) * Pick(stageSpawnRate, overseer != null && overseer.God != null ? overseer.God.Stage - 1 : 0) * TierRate();

    // Share of the current god stage that is done: 0 right after an evolution, approaching 1 before the next one
    public float StageProgress
    {
        get
        {
            EldritchGod g = overseer != null ? overseer.God : null;
            return g != null && g.Required > 0 ? Mathf.Clamp01((float)g.Eaten / g.Required) : 0f;
        }
    }

    private float TierRate()
    {
        if (tierSpawnRate == null || tierSpawnRate.Length == 0) return 1f;

        Vector2 range = tierSpawnRate[Mathf.Clamp(Tier, 0, tierSpawnRate.Length - 1)];
        return Mathf.Max(0f, Mathf.Lerp(range.x, range.y, StageProgress));
    }

    private static float Pick(float[] values, int index)
    {
        if (values == null || values.Length == 0) return 1f;
        return Mathf.Max(0f, values[Mathf.Clamp(index, 0, values.Length - 1)]);
    }
    public bool CanSpawnHuman => humans.Count < maxHumans;
    public int SpawnCapacity => Mathf.Max(0, maxHumans - humans.Count);
    public IReadOnlyList<Building> Buildings => buildings;
    public IReadOnlyList<Human> Humans => humans;

    public event Action<int> TierChanged;
    public event Action Won;
    public event Action Lost;

    private readonly List<Building> buildings = new List<Building>();
    private readonly List<Human> humans = new List<Human>();
    private Overseer overseer;
    private EldritchGod god;
    private float nextBuildingTime;
    private float emptyTimer;

    private void Start()
    {
        overseer = Overseer.Instance;
        overseer.GodSpawned += OnGodSpawned;
    }

    private void OnDestroy()
    {
        if (overseer != null) overseer.GodSpawned -= OnGodSpawned;
        if (god != null)
        {
            god.Died -= Lose;
            god.Ascended -= Win;
        }
    }

    private void Update()
    {
        if (!IsPlaying) return;

        Elapsed += Time.deltaTime;

        if (Tier < tierUpgradeTimes.Length && Tier + 1 < buildingPrefabs.Length &&
            Elapsed >= tierUpgradeTimes[Tier])
            UpgradeTier();

        if (buildings.Count == 0)
        {
            emptyTimer += Time.deltaTime;
            if (emptyTimer >= rebuildDelay)
            {
                emptyTimer = 0f;
                TryPlaceBuilding();
            }
        }
        else
        {
            emptyTimer = 0f;
        }

        if (Elapsed >= nextBuildingTime)
        {
            nextBuildingTime += newBuildingInterval;
            if (buildings.Count < maxBuildings) TryPlaceBuilding();
        }
    }

    private void OnGodSpawned(EldritchGod spawned)
    {
        god = spawned;
        god.Died += Lose;
        god.Ascended += Win;

        GroundY = god.transform.position.y;
        CreateGround();

        Vector3 away = god.transform.position - overseer.Cam.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 1e-6f) away = Vector3.forward;

        // First tent behind the god as seen from the player, so the march is in view
        float angle = Random.Range(-firstBuildingSpread, firstBuildingSpread) * 0.5f;
        Vector3 dir = Quaternion.Euler(0f, angle, 0f) * away.normalized;

        // Push the tent outward until it clears the god's body
        Physics.SyncTransforms();
        float dist = firstBuildingDistance;
        for (int i = 0; i < 20 && !ClearOfGod(god.transform.position + dir * dist); i++)
            dist += 0.05f;

        Building first = Build(buildingPrefabs[0], Grounded(god.transform.position + dir * dist));
        if (first != null) first.SetSpawnTimer(firstSpawnDelay);

        Elapsed = 0f;
        Tier = 0;
        nextBuildingTime = firstNewBuildingTime;
        State = Phase.Playing;
    }

    // Invisible floor for launched soldiers to land and roll on, at the god's height
    private void CreateGround()
    {
        var ground = new GameObject("PhysicsGround");
        ground.transform.position = new Vector3(god.transform.position.x, GroundY, god.transform.position.z);

        var box = ground.AddComponent<BoxCollider>();
        box.size = new Vector3(groundSize, 0.1f, groundSize);
        box.center = new Vector3(0f, -0.05f, 0f);
    }

    private void TryPlaceBuilding()
    {
        Vector3 center = god.transform.position;

        // First pass wants a detected plane under the spot; the second accepts the god's floor level
        // so buildings still appear when the scanned area around the god is small
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < placementAttempts; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(buildingDistance.x, buildingDistance.y);
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;

                Vector3 ground;
                if (pass == 0)
                {
                    if (!overseer.GroundAt(point, out ground)) continue;
                }
                else
                {
                    ground = new Vector3(point.x, GroundY, point.z);
                }

                if (!IsSpotFree(ground) || !ClearOfGod(ground)) continue;

                Build(buildingPrefabs[Tier], ground);
                return;
            }
        }
    }

    private bool ClearOfGod(Vector3 pos)
    {
        return god.FlatDistance(pos) >= minDistanceFromGod;
    }

    private Vector3 Grounded(Vector3 point)
    {
        point.y = overseer.GroundAt(point, out Vector3 ground) ? ground.y : GroundY;
        return point;
    }

    private bool IsSpotFree(Vector3 pos)
    {
        float sqr = buildingSpacing * buildingSpacing;

        for (int i = 0; i < buildings.Count; i++)
        {
            if ((buildings[i].transform.position - pos).sqrMagnitude < sqr)
                return false;
        }
        return true;
    }

    private Building Build(Building prefab, Vector3 pos)
    {
        // Turn the model so its front (door) points at the god
        Vector3 toGod = god.transform.position - pos;
        toGod.y = 0f;
        Quaternion rot = toGod.sqrMagnitude > 1e-6f
            ? Quaternion.LookRotation(toGod) * Quaternion.Euler(0f, -prefab.FrontYaw, 0f)
            : Quaternion.identity;
        return Instantiate(prefab, pos, rot);
    }

    private void UpgradeTier()
    {
        Tier++;
        Building prefab = buildingPrefabs[Tier];

        var old = new List<Building>(buildings);
        foreach (Building b in old)
        {
            Build(prefab, b.transform.position);
            Destroy(b.gameObject);
            UnregisterBuilding(b);
        }

        TierChanged?.Invoke(Tier);
    }

    private void Win()
    {
        if (GameOver) return;
        State = Phase.Won;
        Won?.Invoke();
    }

    private void Lose()
    {
        if (GameOver) return;
        State = Phase.Lost;
        Lost?.Invoke();
    }

    public void RegisterBuilding(Building b) => buildings.Add(b);
    public void UnregisterBuilding(Building b) => buildings.Remove(b);
    public void RegisterHuman(Human h) => humans.Add(h);
    public void UnregisterHuman(Human h) => humans.Remove(h);
}
