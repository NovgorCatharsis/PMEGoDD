using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;

public enum SpellKind
{
    VisualTestA,
    VisualTestB,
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
    public SpellKind kind;
}

// Owns the mana pool and the spell list; the HUD selects spells and SlingshotInput casts them on a tap.
public class SpellCaster : MonoBehaviour
{
    [SerializeField] private Spell[] spells;
    [SerializeField] private float maxMana = 100f;
    [SerializeField] private float manaPerSecond = 4f;
    [SerializeField] private Human cultistPrefab;

    public IReadOnlyList<Spell> Spells => spells;
    public float Mana { get; private set; }
    public float MaxMana => maxMana;
    public int SelectedIndex { get; private set; } = -1;
    public bool HasSelection => SelectedIndex >= 0;
    public Spell Selected => HasSelection ? spells[SelectedIndex] : null;

    public event Action SelectionChanged;
    public event Action<Spell> Cast;
    public event Action NotEnoughMana;

    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;

    private void Start()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;
        Mana = maxMana;
    }

    private void Update()
    {
        if (colony == null || !colony.IsPlaying) return;
        Mana = Mathf.Min(maxMana, Mana + manaPerSecond * Time.deltaTime);
    }

    // Selecting the already selected spell deselects it
    public void Toggle(int index)
    {
        if (index < 0 || index >= spells.Length) return;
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

        if (Mana < spell.manaCost)
        {
            NotEnoughMana?.Invoke();
            return false;
        }

        Mana -= spell.manaCost;

        point.y = overseer.GroundAt(point, out Vector3 ground) ? ground.y : colony.GroundY;

        switch (spell.kind)
        {
            case SpellKind.VisualTestA:
                visualEffects.PlayEffect("explosion", point, 0.12f, 3f);
                break;
            case SpellKind.VisualTestB:
                visualEffects.PlayEffect("skull", point, 0.2f, 3f);
                visualEffects.PlayEffect("smokePuff", point, 0.1f, 3f);
                break;
            case SpellKind.Cultist:
                SpawnCultist(point);
                break;
        }

        Cast?.Invoke(spell);
        return true;
    }

    private void SpawnCultist(Vector3 point)
    {
        if (cultistPrefab == null) return;

        Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        HumanPool.Get(cultistPrefab, point, rot);
        visualEffects.PlayEffect("smokePuff", point, 0.05f, 2f);
    }
}
