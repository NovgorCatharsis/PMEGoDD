using TMPro;
using UnityEngine;

// World-space text above the god: meals toward the next stage, or its health
public class GodLabel : MonoBehaviour
{
    private enum Kind
    {
        Meals,
        Health
    }

    [SerializeField] private Kind kind;

    private EldritchGod god;
    private TextMeshPro text;
    private int shownA = -1;
    private int shownB = -1;

    private void Awake()
    {
        god = GetComponentInParent<EldritchGod>();
        text = GetComponent<TextMeshPro>();

        Overseer overseer = Overseer.Instance;
        if (overseer != null && overseer.WorldFont != null) text.font = overseer.WorldFont;
    }

    private void Update()
    {
        int a = kind == Kind.Meals ? god.Eaten : god.Health;
        int b = kind == Kind.Meals ? god.Required : god.MaxHealth;
        if (a == shownA && b == shownB) return;

        shownA = a;
        shownB = b;
        text.text = kind == Kind.Meals ? $"{a}/{b}" : $"<color=#ff5555>HP {a}/{b}</color>";
    }
}
