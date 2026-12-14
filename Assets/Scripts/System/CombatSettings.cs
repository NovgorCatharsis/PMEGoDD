using UnityEngine;

// Scene-wide combat tuning. Put one on any object in the scene and adjust the numbers in the inspector;
// if there is none, defaults are used.
public class CombatSettings : MonoBehaviour
{
    private static CombatSettings instance;

    public static CombatSettings Current
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<CombatSettings>();
                if (instance == null) instance = new GameObject("CombatSettings (defaults)").AddComponent<CombatSettings>();
            }
            return instance;
        }
    }

    [Header("Collision damage")]
    [Tooltip("Relative impact speed below this does no damage")]
    [SerializeField] private float minImpactSpeed = 0.15f;
    [Tooltip("Relative impact speed at which damage reaches its maximum")]
    [SerializeField] private float maxImpactSpeed = 1.5f;
    [Tooltip("Damage of the lightest impact (a small drop)")]
    [SerializeField] private float minImpactDamage = 2.5f;
    [Tooltip("Damage of a full-speed impact")]
    [SerializeField] private float maxImpactDamage = 25f;
    [Tooltip("Buildings take this share of the impact damage")]
    [SerializeField, Range(0f, 1f)] private float buildingImpactShare = 0.1f;
    [Tooltip("After taking impact damage a soldier or building ignores further impacts for this long, so a pile-up cannot chain damage")]
    [SerializeField] private float impactCooldown = 0.3f;

    public float BuildingImpactShare => buildingImpactShare;
    public float ImpactCooldown => impactCooldown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    private void Awake()
    {
        if (instance != null && instance != this) return;
        instance = this;
    }

    // Damage for an impact of the given relative speed: 0 below the minimum speed, then rising linearly
    public float ImpactDamage(float speed)
    {
        if (speed < minImpactSpeed) return 0f;

        float t = Mathf.InverseLerp(minImpactSpeed, maxImpactSpeed, speed);
        return Mathf.Lerp(minImpactDamage, maxImpactDamage, t);
    }
}
