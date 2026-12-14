using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;

public enum SpellKind
{
    Ice,
    Fire,
    Cultist
}

[Serializable]
public class Spell
{
    public string displayName = "Spell";
    [Tooltip("Optional; without an icon the HUD shows a colored placeholder")]
    public Sprite icon;
    public Color iconColor = Color.white;
    public int manaCost = 20;
    [Tooltip("Spell is available once the god reaches this stage")]
    public int unlockStage = 1;
    public SpellKind kind;
}

// Owns the mana pool and the spell list; the HUD selects spells and SlingshotInput casts them on a tap.
public class SpellCaster : MonoBehaviour
{
    [SerializeField] private Spell[] spells;
    [Tooltip("Mana cap per god stage (index 0 = stage 1); the last value applies to later stages")]
    [SerializeField] private float[] maxManaByStage = { 50f, 75f, 100f };
    [SerializeField] private float manaPerSecond = 4f;
    [SerializeField] private Human cultistPrefab;

    [Header("Ice")]
    [SerializeField] private float iceRadius = 0.12f;
    [SerializeField] private float freezeSeconds = 5f;
    [SerializeField] private float iceEffectScale = 0.12f;

    [Header("Fire breath")]
    [Tooltip("How long the breath burns")]
    [SerializeField] private float fireDuration = 3f;
    [SerializeField] private float fireLength = 0.25f;
    [SerializeField] private float fireStartHalfWidth = 0.02f;
    [SerializeField] private float fireEndHalfWidth = 0.06f;
    [Tooltip("Damage per second to every enemy inside the breath")]
    [SerializeField] private float fireDamagePerSecond = 10f;
    [Tooltip("Damage is dealt in ticks of this many seconds")]
    [SerializeField] private float fireTickSeconds = 0.5f;
    [SerializeField] private float fireEffectScale = 0.09f;

    public IReadOnlyList<Spell> Spells => spells;
    public float Mana { get; private set; }
    public float MaxMana => ManaCapFor(GodStage);
    public int SelectedIndex { get; private set; } = -1;
    public bool HasSelection => SelectedIndex >= 0;
    public Spell Selected => HasSelection ? spells[SelectedIndex] : null;

    public int GodStage => overseer != null && overseer.God != null ? overseer.God.Stage : 1;

    public event Action SelectionChanged;
    public event Action<Spell> Cast;
    public event Action NotEnoughMana;

    private class Breath
    {
        public Vector3 origin;
        public Vector3 dir;
        public float endTime;
        public float nextTick;
    }

    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;
    private readonly List<Breath> breaths = new List<Breath>();

    private void Start()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;
        Mana = MaxMana;
    }

    private void Update()
    {
        if (colony == null) return;

        // Before the game starts the pool simply stays full
        if (colony.State == Colony.Phase.Waiting) Mana = MaxMana;

        if (colony.IsPlaying) Mana = Mathf.Min(MaxMana, Mana + manaPerSecond * Time.deltaTime);

        UpdateBreaths();
    }

    private float ManaCapFor(int stage)
    {
        if (maxManaByStage == null || maxManaByStage.Length == 0) return 100f;
        return maxManaByStage[Mathf.Clamp(stage - 1, 0, maxManaByStage.Length - 1)];
    }

    public bool IsUnlocked(int index)
    {
        return index >= 0 && index < spells.Length && GodStage >= spells[index].unlockStage;
    }

    // Selecting the already selected spell deselects it; locked spells cannot be selected
    public void Toggle(int index)
    {
        if (index < 0 || index >= spells.Length) return;
        if (!IsUnlocked(index)) return;
        SetSelected(SelectedIndex == index ? -1 : index);
    }

    public void Deselect() => SetSelected(-1);

    private void SetSelected(int index)
    {
        if (SelectedIndex == index) return;
        SelectedIndex = index;
        SelectionChanged?.Invoke();
    }

    public bool TryCast(Vector3 point)
    {
        Spell spell = Selected;
        if (spell == null || !colony.IsPlaying) return false;
        if (!IsUnlocked(SelectedIndex)) return false;

        if (Mana < spell.manaCost)
        {
            NotEnoughMana?.Invoke();
            return false;
        }

        Mana -= spell.manaCost;

        point.y = overseer.GroundAt(point, out Vector3 ground) ? ground.y : colony.GroundY;

        switch (spell.kind)
        {
            case SpellKind.Ice:
                CastIce(point);
                break;
            case SpellKind.Fire:
                CastFire(point);
                break;
            case SpellKind.Cultist:
                SpawnCultist(point);
                break;
        }

        Cast?.Invoke(spell);
        return true;
    }

    private void CastIce(Vector3 point)
    {
        visualEffects.PlayEffect("ice", point, iceEffectScale, 2f);
        SoundManager.Play(Sfx.Ice, point);

        float sqr = iceRadius * iceRadius;
        var humans = colony.Humans;
        for (int i = 0; i < humans.Count; i++)
        {
            Human h = humans[i];
            Vector3 d = h.transform.position - point;
            d.y = 0f;
            if (d.sqrMagnitude <= sqr) h.Freeze(freezeSeconds);
        }
    }

    private void CastFire(Vector3 point)
    {
        Vector3 dir = DirectionToNearestBuilding(point);
        SoundManager.Play(Sfx.Fire, point);
        visualEffects.PlayEffect("fireBreath", point, fireEffectScale, fireDuration + 0.3f, Quaternion.LookRotation(dir));

        breaths.Add(new Breath
        {
            origin = point,
            dir = dir,
            endTime = Time.time + fireDuration,
            nextTick = Time.time + fireTickSeconds
        });
    }

    // The breath is aimed at the closest building; without one it points away from the camera
    private Vector3 DirectionToNearestBuilding(Vector3 from)
    {
        Vector3 best = Vector3.zero;
        float bestSqr = float.MaxValue;

        var buildings = colony.Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            Vector3 d = buildings[i].transform.position - from;
            d.y = 0f;
            if (d.sqrMagnitude >= bestSqr || d.sqrMagnitude < 1e-8f) continue;

            bestSqr = d.sqrMagnitude;
            best = d;
        }

        if (bestSqr == float.MaxValue)
        {
            best = from - overseer.Cam.transform.position;
            best.y = 0f;
        }

        return best.sqrMagnitude > 1e-8f ? best.normalized : Vector3.forward;
    }

    private void UpdateBreaths()
    {
        for (int i = breaths.Count - 1; i >= 0; i--)
        {
            Breath b = breaths[i];
            if (Time.time >= b.nextTick)
            {
                b.nextTick += fireTickSeconds;
                BurnInside(b);
            }

            if (Time.time >= b.endTime) breaths.RemoveAt(i);
        }
    }

    // Everyone in the cone-shaped strip in front of the breath's origin takes this tick's damage
    private void BurnInside(Breath b)
    {
        float damage = fireDamagePerSecond * fireTickSeconds;
        Vector3 side = new Vector3(-b.dir.z, 0f, b.dir.x);

        // Copy: a kill returns the soldier to the pool, which edits colony.Humans
        var humans = new List<Human>(colony.Humans);
        for (int i = 0; i < humans.Count; i++)
        {
            Human h = humans[i];
            if (h.IsFriendly || h.Current == Human.State.Captured) continue;

            Vector3 rel = h.transform.position - b.origin;
            rel.y = 0f;
            float along = Vector3.Dot(rel, b.dir);
            if (along < 0f || along > fireLength) continue;

            float halfWidth = Mathf.Lerp(fireStartHalfWidth, fireEndHalfWidth, along / fireLength);
            if (Mathf.Abs(Vector3.Dot(rel, side)) <= halfWidth) h.TakeDamage(damage);
        }
    }

    private void SpawnCultist(Vector3 point)
    {
        if (cultistPrefab == null) return;

        Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        HumanPool.Get(cultistPrefab, point, rot);
        visualEffects.PlayEffect("smokePuff", point, 0.05f, 2f);
    }
}
