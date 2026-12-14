using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;

// The player's god. Soldiers that reach it on foot hurt it; soldiers thrown into it are eaten.
// Eating enough soldiers evolves it to the next model; evolving past the last one wins the game.
public class EldritchGod : MonoBehaviour
{
    [SerializeField] private int maxHealth = 20;
    [SerializeField] private bool healOnEvolve = true;

    [Header("Stages")]
    [SerializeField] private int[] eatToEvolve = { 6, 10, 14 };
    [SerializeField] private string[] stageRigs = { "AR_monster_1_rig", "AR_monster_2_rig", "AR_monster_3_rig" };
    [SerializeField] private float[] labelHeights = { 0f, 0.08f, 0.24f };
    [SerializeField] private Transform label;

    [Header("Growth within a stage")]
    [SerializeField] private float scalePerMeal = 0.015f;
    [SerializeField] private float scaleSmoothing = 10f;

    [Header("Animation")]
    [SerializeField] private float animFade = 0.15f;
    [SerializeField] private string feedOpenState = "Feed_Open";
    [SerializeField] private string feedCloseState = "Feed_Close";
    [SerializeField] private float mouthCloseDelay = 0.8f;

    [Header("Turning toward the slingshot")]
    [SerializeField] private float turnSpeed = 360f;

    [Header("Burp on evolve")]
    [SerializeField] private float burpScalePunch = 1.25f;
    [SerializeField] private float burpMouthTime = 1.5f;
    [SerializeField] private float burpEffectScale = 0.35f;
    [SerializeField] private float burpDamage = 1000f;
    [Tooltip("Health restored by a soldier eaten, up to the maximum")]
    [SerializeField] private int healthPerMeal = 1;
    [SerializeField, Range(0f, 1f)] private float healChance = 0.5f;
    [Tooltip("Poison cloud at the mouth; grows a quarter with every stage")]
    [SerializeField] private float burpCloudScale = 0.075f;

    // Stage 1..3 have models; reaching the stage after the last one is the win
    public int Stage { get; private set; } = 1;
    public int FinalStage => stageRigs.Length + 1;
    public int Eaten { get; private set; }
    public int Required => Stage - 1 < eatToEvolve.Length ? eatToEvolve[Stage - 1] : 0;
    public int Health { get; private set; }
    public int MaxHealth => maxHealth;
    public bool IsDead { get; private set; }

    public event Action Died;
    public event Action Ascended;
    public event Action<int> Evolved;
    public event Action Burped;

    private Colony colony;
    private VisualEffects visualEffects;
    private Vector3 aimDir;
    private bool hasAim;
    private Vector3 baseScale;
    private Vector3 targetScale;
    private GameObject[] rigs;
    private Collider[] bodyColliders = new Collider[0];
    private Animator animator;
    private bool mouthOpen;
    private float mouthTimer;
    private int feedOpenHash;
    private int feedCloseHash;
    private Transform mouth;

    private void Awake()
    {
        baseScale = transform.localScale;
        targetScale = baseScale;
        Health = maxHealth;

        Overseer overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;

        feedOpenHash = Animator.StringToHash(feedOpenState);
        feedCloseHash = Animator.StringToHash(feedCloseState);

        rigs = new GameObject[stageRigs.Length];
        for (int i = 0; i < stageRigs.Length; i++)
            rigs[i] = FindChild(stageRigs[i]);

        ShowStage(1);
    }

    // Turns the god so its mouth faces the point (the slingshot while it is drawn)
    public void AimAt(Vector3 worldPoint)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-6f) return;

        aimDir = d.normalized;
        hasAim = true;
    }

    private void UpdateFacing()
    {
        // It finishes turning to the last aim and then stays that way
        if (!hasAim) return;

        // The model faces local -X
        Quaternion target = Quaternion.LookRotation(aimDir) * Quaternion.Euler(0f, 90f, 0f);

        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
    }

    private void Update()
    {
        transform.localScale = Vector3.Lerp(
            transform.localScale, targetScale, 1f - Mathf.Exp(-scaleSmoothing * Time.deltaTime));

        UpdateFacing();

        if (mouthTimer > 0f)
        {
            mouthTimer -= Time.deltaTime;
            if (mouthTimer <= 0f) CloseMouth();
        }
    }

    // Horizontal distance from a point to the god's current body
    public float FlatDistance(Vector3 point)
    {
        ClosestBodyPoint(point, out float distance);
        return distance;
    }

    // The nearest point of the god's body to walk to (so soldiers head for the body that is really there,
    // also after the god has turned); distance is the horizontal gap to it
    public Vector3 ClosestBodyPoint(Vector3 point, out float distance)
    {
        // The body may be several colliders; the mouth triggers are not part of it
        float best = float.MaxValue;
        Vector3 bestPoint = transform.position;
        foreach (Collider c in bodyColliders)
        {
            if (c == null || !c.enabled) continue;
            // Compare at the collider's own height so a body that floats above the ground still counts
            Vector3 probe = new Vector3(point.x, c.bounds.center.y, point.z);
            Vector3 closest = c.ClosestPoint(probe);
            Vector3 d = probe - closest;
            d.y = 0f;

            float m = d.magnitude;
            if (m >= best) continue;

            best = m;
            bestPoint = closest;
        }

        if (best < float.MaxValue)
        {
            distance = best;
            return bestPoint;
        }

        Vector3 f = point - transform.position;
        f.y = 0f;
        distance = f.magnitude;
        return transform.position;
    }

    public void TakeDamage(int amount)
    {
        if (IsDead || colony.GameOver) return;

        Health = Mathf.Max(0, Health - amount);
        SoundManager.Play(Sfx.GodHit, SoundSource);
        if (Health > 0) return;

        IsDead = true;
        visualEffects.PlayEffect("skull", transform.position + Vector3.up * 0.1f, 0.3f, 4f);
        Died?.Invoke();
    }

    public void Eat(Human human)
    {
        if (IsDead || colony.GameOver) return;

        visualEffects.PlayEffect("blood", human.transform.position, 0.1f, 3f);
        human.Consume();

        Swallow();

        Eaten++;
        if (UnityEngine.Random.value < healChance) Health = Mathf.Min(MaxHealth, Health + healthPerMeal);
        targetScale = baseScale * (1f + Eaten * scalePerMeal);

        SoundManager.Play(Sfx.SmallBurp, SoundSource);
        if (Eaten >= Required) Evolve();
    }

    // A cultist goes down the throat without exploding and without counting toward the next stage
    public void EatCultist(Human human)
    {
        if (IsDead || colony.GameOver) return;

        human.Consume();
        Swallow();
        SoundManager.Play(Sfx.Nyah, SoundSource);
    }

    // Where the god's own sounds come from
    private Transform SoundSource => mouth != null ? mouth : transform;

    private void Swallow()
    {
        OpenMouth();
        mouthTimer = mouthCloseDelay;
    }

    private void Evolve()
    {
        Stage++;
        Eaten = 0;
        targetScale = baseScale;
        if (healOnEvolve) Health = maxHealth;

        if (Stage >= FinalStage)
        {
            Burp();
            Ascended?.Invoke();
            return;
        }

        ShowStage(Stage);
        Burp();
        Evolved?.Invoke(Stage);
    }

    // Hits every living enemy for burpDamage; buildings and the player's own cultists are spared
    private void Burp()
    {
        visualEffects.PlayEffect("explosion", transform.position + Vector3.up * 0.05f, burpEffectScale, 3f);
        Vector3 cloudAt = mouth != null ? mouth.position : transform.position + Vector3.up * 0.05f;
        visualEffects.PlayEffect("poison", cloudAt, burpCloudScale * (1f + 0.25f * (Mathf.Min(Stage, stageRigs.Length) - 1)), 4.5f);
        SoundManager.Play(Sfx.Explosion, SoundSource);
        SoundManager.Play(Sfx.Burp, SoundSource);

        OpenMouth();
        mouthTimer = burpMouthTime;
        transform.localScale *= burpScalePunch;

        var humans = new List<Human>(colony.Humans);
        foreach (Human h in humans)
        {
            if (h != null && !h.IsFriendly) h.TakeDamage(burpDamage);
        }

        Burped?.Invoke();
    }

    private void ShowStage(int stage)
    {
        int index = stage - 1;
        for (int i = 0; i < rigs.Length; i++)
        {
            if (rigs[i] != null) rigs[i].SetActive(i == index);
        }

        GameObject rig = rigs[index];
        animator = rig != null ? rig.GetComponent<Animator>() : null;
        var found = new System.Collections.Generic.List<Collider>();
        if (rig != null)
        {
            foreach (Collider c in rig.GetComponentsInChildren<Collider>())
                if (!c.isTrigger) found.Add(c);
        }
        bodyColliders = found.ToArray();
        GodMouth trigger = rig != null ? rig.GetComponentInChildren<GodMouth>(true) : null;
        mouth = trigger != null ? trigger.transform : null;
        mouthOpen = false;

        if (label != null && index < labelHeights.Length)
            label.localPosition = new Vector3(0f, labelHeights[index], 0f);
    }

    public void OpenMouth()
    {
        mouthTimer = 0f;
        if (IsDead || mouthOpen) return;

        mouthOpen = true;
        Play(feedOpenHash);
    }

    public void CloseMouthSoon()
    {
        if (mouthOpen) mouthTimer = mouthCloseDelay;
    }

    public void CloseMouth()
    {
        mouthTimer = 0f;
        if (!mouthOpen) return;

        mouthOpen = false;
        Play(feedCloseHash);
    }

    private void Play(int state)
    {
        if (animator != null) animator.CrossFadeInFixedTime(state, animFade);
    }

    private GameObject FindChild(string childName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == childName) return t.gameObject;
        }
        return null;
    }
}
