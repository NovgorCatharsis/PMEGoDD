using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;
using Random = UnityEngine.Random;

public class Building : MonoBehaviour
{
    [Serializable]
    public class SpawnEntry
    {
        public Human prefab;
        public float weight = 1f;
    }

    [SerializeField] private int researchPoints = 1;
    [SerializeField] private int maxHumans = 3;
    [SerializeField] private int era = 1;
    [SerializeField] private float radius = 0.06f;
    [SerializeField] private float spawnGap = 0.01f;
    [SerializeField] private float spawnInterval = 8f;
    [SerializeField, Range(0f, 1f)] private float spawnChance = 0.5f;
    [SerializeField] private SpawnEntry[] spawnEntries;

    // [SerializeField] private GameObject spawnEffect;
    // [SerializeField] private GameObject demolishEffect;
    // [SerializeField] private float effectScale = 0.1f;
    // [SerializeField] private float effectLifetime = 3f;

    public int ResearchPoints => researchPoints;
    public int MaxHumans => maxHumans;
    public float Radius => radius;

    private readonly List<Human> humans = new List<Human>();
    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;
    private float timer;

    private void Awake()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        colony.RegisterBuilding(this);
        visualEffects = overseer.VisualEffects;
        timer = Random.Range(0f, spawnInterval);
    }

    private void Start()
    {
        visualEffects.PlayEffect("smokePuff", transform, 0.1f, 3f);
    }

    private void OnDestroy()
    {
        if (colony != null) colony.UnregisterBuilding(this);
    }

    private void Update()
    {
        if (colony.GameOver) return;

        timer += Time.deltaTime;
        if (timer < spawnInterval) return;
        timer = 0f;

        humans.RemoveAll(h => h == null);
        if (humans.Count >= maxHumans) return;
        if (Random.value > spawnChance) return;

        Human prefab = PickPrefab();
        if (prefab != null) SpawnHuman(prefab);
    }

    public Human SpawnHuman(Human prefab)
    {
        float dist = radius + prefab.Radius + spawnGap;
        Vector3 pos = transform.position;

        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            pos = transform.position + new Vector3(dir.x, 0f, dir.y) * dist;

            if (overseer.GroundAt(pos, out Vector3 ground))
            {
                pos = ground;
                break;
            }
        }

        Human human = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        human.Era = era;
        humans.Add(human);
        return human;
    }

    public void Demolish()
    {
        visualEffects.PlayEffect("explosion", transform, 0.1f, 3f);
        Destroy(gameObject);
    }

    // Effects live on their own object so they outlive the building
    // private void PlayEffect(GameObject prefab)
    // {
    //     if (prefab == null) return;
    //
    //     GameObject fx = Instantiate(prefab, transform.position, transform.rotation);
    //     fx.transform.localScale = prefab.transform.localScale * effectScale;
    //     Destroy(fx, effectLifetime);
    // }

    private Human PickPrefab()
    {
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