using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Floating damage numbers: pooled world-space TextMeshPro labels that rise from the victim, fade out
// and turn to face the camera. Created on first use, so no scene setup is needed.
public class DamageNumbers : MonoBehaviour
{
    [SerializeField] private float fontSize = 0.35f;
    [SerializeField] private float riseDistance = 0.06f;
    [SerializeField] private float lifetime = 0.8f;
    [SerializeField] private float horizontalJitter = 0.015f;
    [Tooltip("Numbers over soldiers")]
    [SerializeField] private Color color = new Color(1f, 0.85f, 0.2f, 1f);
    [Tooltip("Numbers over buildings")]
    [SerializeField] private Color buildingColor = new Color(0.7f, 0.7f, 0.7f, 1f);
    [SerializeField] private int maxActive = 40;

    private class Entry
    {
        public TextMeshPro text;
        public Vector3 start;
        public float age;
        public Color color;
    }

    private static DamageNumbers instance;

    private readonly Stack<Entry> idle = new Stack<Entry>();
    private readonly List<Entry> active = new List<Entry>();
    private Camera cam;

    public static void Show(Vector3 position, float amount, bool building = false)
    {
        if (instance == null)
        {
            instance = new GameObject("DamageNumbers").AddComponent<DamageNumbers>();
        }

        instance.Spawn(position, amount, building);
    }

    private void Spawn(Vector3 position, float amount, bool building)
    {
        Entry e;
        if (idle.Count > 0)
        {
            e = idle.Pop();
        }
        else if (active.Count >= maxActive)
        {
            // Mass damage (a burp, a horde dying): recycle the oldest number
            e = active[0];
            active.RemoveAt(0);
        }
        else
        {
            e = Create();
        }

        Vector2 jitter = Random.insideUnitCircle * horizontalJitter;
        Vector3 offset = cam != null ? cam.transform.right * jitter.x : new Vector3(jitter.x, 0f, 0f);

        e.start = position + offset;
        e.age = 0f;
        e.text.text = Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();
        e.color = building ? buildingColor : color;
        e.text.color = e.color;
        e.text.transform.position = e.start;
        e.text.gameObject.SetActive(true);
        active.Add(e);
    }

    private Entry Create()
    {
        var go = new GameObject("DamageNumber");
        go.transform.SetParent(transform, false);

        var text = go.AddComponent<TextMeshPro>();
        Overseer overseer = Overseer.Instance;
        if (overseer != null && overseer.WorldFont != null) text.font = overseer.WorldFont; // before the outline settings
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.outlineWidth = 0.25f;
        text.outlineColor = Color.black;
        text.raycastTarget = false;
        text.sortingOrder = 10;
        go.SetActive(false);

        return new Entry { text = text };
    }

    private void LateUpdate()
    {
        if (active.Count == 0) return;

        if (cam == null)
        {
            Overseer overseer = Overseer.Instance;
            cam = overseer != null ? overseer.Cam : Camera.main;
        }

        float dt = Time.deltaTime;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            Entry e = active[i];
            e.age += dt;
            float t = e.age / lifetime;

            if (t >= 1f)
            {
                e.text.gameObject.SetActive(false);
                active.RemoveAt(i);
                idle.Push(e);
                continue;
            }

            Transform tr = e.text.transform;
            tr.position = e.start + Vector3.up * (riseDistance * Mathf.Sin(t * Mathf.PI * 0.5f));
            if (cam != null) tr.rotation = cam.transform.rotation;

            // Pop in, hold, fade out over the last half
            tr.localScale = Vector3.one * Mathf.Lerp(1.4f, 1f, Mathf.Clamp01(t * 6f));
            Color c = e.color;
            c.a = t < 0.5f ? 1f : 1f - (t - 0.5f) * 2f;
            e.text.color = c;
        }
    }
}
