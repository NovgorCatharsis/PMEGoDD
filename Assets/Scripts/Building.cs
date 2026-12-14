using System;
using DefaultNamespace;
using UnityEngine;
using Random = UnityEngine.Random;

// Sends soldiers toward the god. The Colony swaps it for the next tier's prefab on schedule.
public class Building : MonoBehaviour
{
    [Serializable]
    public class SpawnEntry
    {
        public Human prefab;
        public float weight = 1f;
    }

    [SerializeField] private float radius = 0.06f;
    [SerializeField] private float spawnGap = 0.01f;
    [Tooltip("Yaw (degrees) of the model's door/front relative to its local +Z; the colony turns the front toward the god")]
    [SerializeField] private float frontYaw;

    [Header("Health")]
    [Tooltip("Height above the building where damage numbers appear")]
    [SerializeField] private float damageNumberHeight = 0.12f;
    [SerializeField] private float maxHealth = 100f;

    [Header("Spawning")]
    [SerializeField] private float spawnInterval = 6f;
    [Tooltip("Each wait is the interval times a random factor in 1 +/- this value")]
    [SerializeField, Range(0f, 1f)] private float intervalJitter = 0.35f;
    [Tooltip("Random spread of the spawn spot around the god-facing side, in degrees (+/-)")]
    [SerializeField, Range(0f, 90f)] private float spawnAngleJitter = 40f;
    [SerializeField] private float spawnDistanceJitter = 0.015f;
    [Tooltip("Chance for a horde instead of a group of 1-3")]
    [SerializeField, Range(0f, 1f)] private float hordeChance = 0.05f;
    [SerializeField] private int hordeSize = 10;
    [SerializeField] private int maxGroupSize = 3;
    [Tooltip("Space between neighbors in a group, in soldier radii (2 = touching)")]
    [SerializeField] private float groupSpacing = 3f;
    [SerializeField] private SpawnEntry[] spawnEntries;

    public float Radius => radius;
    public float FrontYaw => frontYaw;
    public float Health { get; private set; }
    public float MaxHealth => maxHealth;

    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;
    private float timer;
    private float nextImpactTime;
    private bool demolished;

    private void Awake()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        colony.RegisterBuilding(this);
        Health = maxHealth;
        visualEffects = overseer.VisualEffects;
        timer = NextInterval();
    }

    private void Start()
    {
        visualEffects.PlayEffect("smokePuff", transform, 0.05f, 3f);

        // Enough pooled soldiers for a horde, so the first big group does not hitch
        if (spawnEntries == null) return;
        foreach (SpawnEntry e in spawnEntries)
        {
            if (e.prefab != null) HumanPool.Prewarm(e.prefab, hordeSize + maxGroupSize);
        }
    }

    private void OnDestroy()
    {
        if (colony != null) colony.UnregisterBuilding(this);
    }

    private void Update()
    {
        if (!colony.IsPlaying) return;

        timer -= Time.deltaTime * colony.SpawnRateMultiplier;
        if (timer > 0f) return;
        timer = NextInterval();

        SpawnGroup(RollGroupSize());
    }

    private float NextInterval()
    {
        return spawnInterval * Random.Range(1f - intervalJitter, 1f + intervalJitter);
    }

    // 1..maxGroupSize with equal odds, or a rare horde
    private int RollGroupSize()
    {
        if (Random.value < hordeChance) return hordeSize;
        return Random.Range(1, maxGroupSize + 1);
    }

    public void TakeDamage(float amount)
    {
        if (demolished || amount <= 0f) return;

        DamageNumbers.Show(transform.position + Vector3.up * damageNumberHeight, amount, true);
        Health -= amount;
        if (Health <= 0f) Demolish();
    }

    // Collision damage with a cooldown, so a soldier rolling against a wall cannot chain hits
    public void TakeImpact(float amount)
    {
        if (demolished || Time.time < nextImpactTime) return;

        nextImpactTime = Time.time + CombatSettings.Current.ImpactCooldown;
        TakeDamage(amount);
    }

    public void Demolish()
    {
        if (demolished) return;
        demolished = true;

        visualEffects.PlayEffect("explosion", transform.position, 0.1f, 3f);
        SoundManager.Play(Sfx.Explosion, transform.position);
        Destroy(gameObject);
    }

    private Vector3 DirToGod()
    {
        if (overseer.God == null) return transform.forward;

        Vector3 toGod = overseer.God.transform.position - transform.position;
        toGod.y = 0f;
        return toGod.sqrMagnitude > 1e-6f ? toGod.normalized : transform.forward;
    }

    // Soldiers step out in a loose grid on the god-facing side; the grid spacing keeps them from overlapping
    public void SpawnGroup(int count)
    {
        count = Mathf.Min(count, colony.SpawnCapacity);
        if (count <= 0) return;

        var picks = new Human[count];
        float maxRadius = 0f;
        for (int i = 0; i < count; i++)
        {
            picks[i] = PickPrefab();
            if (picks[i] == null) return;
            maxRadius = Mathf.Max(maxRadius, picks[i].Radius);
        }

        Vector3 toGod = DirToGod();
        float yaw = Random.Range(-spawnAngleJitter, spawnAngleJitter);
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * toGod;
        Vector3 right = Vector3.Cross(Vector3.up, dir);

        float step = maxRadius * groupSpacing;
        int cols = Mathf.CeilToInt(Mathf.Sqrt(count));
        int rows = Mathf.CeilToInt(count / (float)cols);

        float dist = radius + spawnGap + maxRadius + rows * step * 0.5f + Random.Range(0f, spawnDistanceJitter);
        Vector3 center = transform.position + dir * dist;

        for (int i = 0; i < count; i++)
        {
            int row = i / cols;
            int col = i % cols;
            int inRow = Mathf.Min(cols, count - row * cols);

            Vector3 offset = right * ((col - (inRow - 1) * 0.5f) * step) + dir * ((row - (rows - 1) * 0.5f) * step);
            Vector2 wobble = Random.insideUnitCircle * (step * 0.12f);
            offset += new Vector3(wobble.x, 0f, wobble.y);

            Vector3 pos = center + offset;
            pos.y = overseer.GroundAt(pos, out Vector3 ground) ? ground.y : colony.GroundY;

            HumanPool.Get(picks[i], pos, Quaternion.LookRotation(toGod));
        }
    }

    public Human SpawnHuman(Human prefab)
    {
        Vector3 toGod = DirToGod();
        Vector3 pos = transform.position + toGod * (radius + prefab.Radius + spawnGap);
        pos.y = overseer.GroundAt(pos, out Vector3 ground) ? ground.y : colony.GroundY;
        return HumanPool.Get(prefab, pos, Quaternion.LookRotation(toGod));
    }

    // Seconds until the next group, e.g. 0 to start spawning right away
    public void SetSpawnTimer(float seconds)
    {
        timer = seconds;
    }

    private Human PickPrefab()
    {
        if (spawnEntries == null || spawnEntries.Length == 0) return null;

        float total = 0f;
        foreach (var e in spawnEntries) total += e.weight;
        if (total <= 0f) return null;

        float roll = Random.value * total;
        foreach (var e in spawnEntries)
        {
            roll -= e.weight;
            if (roll <= 0f) return e.prefab;
        }

        return spawnEntries[spawnEntries.Length - 1].prefab;
    }
}
