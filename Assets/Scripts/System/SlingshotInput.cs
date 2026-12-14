using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;
using UnityEngine.InputSystem;

// Short tap: kills soldiers around the tap point.
// Long press: grabs every soldier around the press point; drag back and release to launch them.
public class SlingshotInput : MonoBehaviour
{
    [Header("Tap")]
    [SerializeField] private float holdTime = 0.25f;
    [SerializeField] private float tapMaxDragPixels = 30f;
    [SerializeField] private float killRadius = 0.05f;
    [SerializeField] private float tapDamage = 20f;

    [Header("Capture")]
    [SerializeField] private float captureRadius = 0.08f;
    [SerializeField] private int maxCaptured = 12;
    [SerializeField] private float holdHeight = 0.02f;
    [SerializeField] private float clusterSpacing = 0.008f;
    [SerializeField] private float followSmoothing = 20f;
    [Tooltip("Captured soldiers break free by themselves after this many seconds")]
    [SerializeField] private float maxHoldSeconds = 5f;

    [Header("Launch")]
    [SerializeField] private float minPull = 0.03f;
    [SerializeField] private float maxPull = 0.25f;
    [SerializeField] private float maxLaunchSpeed = 1.4f;
    [SerializeField, Range(0f, 80f)] private float launchAngle = 25f;
    [SerializeField] private float launchSpread = 0.06f;

    [Header("Visuals")]
    [SerializeField] private LineRenderer band;
    [SerializeField] private LineRenderer trajectory;
    [SerializeField] private int trajectorySteps = 30;
    [SerializeField] private float trajectoryStep = 0.03f;

    private enum Mode
    {
        Idle,
        Pressing,
        Aiming,
        Ignoring
    }

    public bool IsAiming => mode == Mode.Aiming;
    public float HoldProgress => IsAiming ? Mathf.Clamp01((Time.time - aimStart) / maxHoldSeconds) : 0f;

    private readonly List<Human> captured = new List<Human>();
    private readonly List<Vector3> path = new List<Vector3>();
    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;
    private Mode mode;
    private float pressTime;
    private float aimStart;
    private Vector2 pressScreen;
    private Vector3 anchor;
    private Vector3 holdPoint;
    private Vector3 lastWorld;

    private void Start()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;
        ShowLines(false);
    }

    private void Update()
    {
        var pointer = Pointer.current;
        if (pointer == null) return;

        if (!colony.IsPlaying || Time.frameCount <= overseer.GodSpawnFrame)
        {
            if (mode == Mode.Aiming) Cancel();
            mode = Mode.Idle;
            return;
        }

        Vector2 screen = pointer.position.ReadValue();

        if (pointer.press.wasPressedThisFrame)
            OnPress(screen);

        switch (mode)
        {
            case Mode.Pressing:
                UpdatePressing(screen, pointer.press.wasReleasedThisFrame);
                break;
            case Mode.Aiming:
                UpdateAiming(screen, pointer.press.wasReleasedThisFrame);
                break;
            case Mode.Ignoring:
                if (!pointer.press.isPressed) mode = Mode.Idle;
                break;
        }
    }

    private void OnPress(Vector2 screen)
    {
        if (overseer.Hud != null && overseer.Hud.IsOverUI(screen))
        {
            mode = Mode.Ignoring;
            return;
        }

        if (!TryWorldPoint(screen, out anchor))
        {
            mode = Mode.Ignoring;
            return;
        }

        pressTime = Time.time;
        pressScreen = screen;
        mode = Mode.Pressing;
    }

    private void UpdatePressing(Vector2 screen, bool released)
    {
        bool dragged = (screen - pressScreen).sqrMagnitude > tapMaxDragPixels * tapMaxDragPixels;

        if (released)
        {
            if (!dragged) Tap(anchor);
            mode = Mode.Idle;
            return;
        }

        if (!dragged && Time.time - pressTime < holdTime) return;

        mode = Capture() ? Mode.Aiming : Mode.Ignoring;
    }

    // With a spell selected a tap casts it, otherwise it smites soldiers around the point
    private void Tap(Vector3 point)
    {
        SpellCaster spells = overseer.Spells;
        if (spells != null && spells.HasSelection)
            spells.TryCast(point);
        else
            Smite(point);
    }

    private void Smite(Vector3 point)
    {
        visualEffects.PlayEffect("smokePuff", point, 0.05f, 2f);

        float sqr = killRadius * killRadius;
        var humans = colony.Humans;
        for (int i = humans.Count - 1; i >= 0; i--)
        {
            Human h = humans[i];
            if (h.Current == Human.State.Captured || h.IsFriendly) continue;
            if (FlatSqr(h.transform.position - point) <= sqr) h.TakeDamage(tapDamage, true);
        }
    }

    private bool Capture()
    {
        captured.Clear();

        float sqr = captureRadius * captureRadius;
        var humans = colony.Humans;
        for (int i = 0; i < humans.Count && captured.Count < maxCaptured; i++)
        {
            Human h = humans[i];
            if (!h.CanBeGrabbed) continue;
            if (FlatSqr(h.transform.position - anchor) <= sqr) captured.Add(h);
        }

        if (captured.Count == 0) return false;

        foreach (Human h in captured) h.SetCaptured(true);
        holdPoint = anchor + Vector3.up * holdHeight;
        lastWorld = anchor;
        aimStart = Time.time;

        if (overseer.God != null) overseer.God.OpenMouth();
        ShowLines(true);
        return true;
    }

    private void UpdateAiming(Vector2 screen, bool released)
    {
        // Pooled soldiers are never null: drop any that were killed (and possibly respawned) meanwhile
        captured.RemoveAll(h => h == null || !h.isActiveAndEnabled || h.Current != Human.State.Captured);
        if (captured.Count == 0)
        {
            Cancel();
            mode = released ? Mode.Idle : Mode.Ignoring;
            return;
        }

        // Held too long: the soldiers break free
        if (Time.time - aimStart >= maxHoldSeconds)
        {
            Cancel();
            mode = released ? Mode.Idle : Mode.Ignoring;
            return;
        }

        if (TryWorldPoint(screen, out Vector3 world)) lastWorld = world;

        Vector3 pull = anchor - lastWorld;
        pull.y = 0f;
        pull = Vector3.ClampMagnitude(pull, maxPull);

        Vector3 target = anchor - pull + Vector3.up * holdHeight;
        holdPoint = Vector3.Lerp(holdPoint, target, 1f - Mathf.Exp(-followSmoothing * Time.deltaTime));

        bool armed = pull.magnitude >= minPull;
        Vector3 velocity = LaunchVelocity(pull);

        if (overseer.God != null) overseer.God.AimAt(holdPoint);

        ArrangeCaptured(pull);
        DrawLines(armed, velocity);

        if (!released) return;

        if (armed) Fire(velocity);
        else Cancel();

        mode = Mode.Idle;
    }

    private Vector3 LaunchVelocity(Vector3 pull)
    {
        float length = pull.magnitude;
        if (length < 1e-5f) return Vector3.zero;

        float power = Mathf.Clamp01(length / maxPull) * maxLaunchSpeed;
        float rad = launchAngle * Mathf.Deg2Rad;
        Vector3 flat = pull / length;
        return (flat * Mathf.Cos(rad) + Vector3.up * Mathf.Sin(rad)) * power;
    }

    // Packs the captured soldiers in a small disc around the hold point
    private void ArrangeCaptured(Vector3 pull)
    {
        Vector3 facing = pull.sqrMagnitude > 1e-6f ? pull : Vector3.zero;

        for (int i = 0; i < captured.Count; i++)
        {
            float r = clusterSpacing * Mathf.Sqrt(i);
            float a = i * 2.39996f; // golden angle
            Vector3 offset = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            captured[i].HoldAt(holdPoint + offset, facing);
        }
    }

    private void Fire(Vector3 velocity)
    {
        foreach (Human h in captured)
        {
            Vector3 spread = Random.insideUnitSphere * (launchSpread * velocity.magnitude);
            h.Launch(velocity + spread);
            if (!h.IsFriendly) SoundManager.Play(Sfx.Launch, h.transform);
        }

        captured.Clear();
        ShowLines(false);
        if (overseer.God != null) overseer.God.CloseMouthSoon();
    }

    private void Cancel()
    {
        foreach (Human h in captured)
        {
            if (h != null && h.isActiveAndEnabled && h.Current == Human.State.Captured) h.SetCaptured(false);
        }

        captured.Clear();
        ShowLines(false);
        if (overseer.God != null) overseer.God.CloseMouthSoon();
    }

    private void DrawLines(bool armed, Vector3 velocity)
    {
        if (band != null)
        {
            band.positionCount = 2;
            band.SetPosition(0, anchor + Vector3.up * holdHeight);
            band.SetPosition(1, holdPoint);
        }

        if (trajectory == null) return;

        trajectory.enabled = armed;
        if (!armed) return;

        float g = captured.Count > 0 ? captured[0].Gravity : 2f;
        Vector3 pos = holdPoint;
        Vector3 v = velocity;

        path.Clear();
        path.Add(pos);
        for (int i = 0; i < trajectorySteps; i++)
        {
            v += Vector3.down * (g * trajectoryStep);
            pos += v * trajectoryStep;
            path.Add(pos);
            if (pos.y < colony.GroundY) break;
        }

        trajectory.positionCount = path.Count;
        for (int i = 0; i < path.Count; i++) trajectory.SetPosition(i, path[i]);
    }

    private void ShowLines(bool show)
    {
        if (band != null) band.enabled = show;
        if (trajectory != null) trajectory.enabled = show;
    }

    // The pointer projected onto the horizontal plane the god stands on
    private bool TryWorldPoint(Vector2 screen, out Vector3 world)
    {
        world = default;

        Ray ray = overseer.Cam.ScreenPointToRay(screen);
        var plane = new Plane(Vector3.up, new Vector3(0f, colony.GroundY, 0f));
        if (!plane.Raycast(ray, out float enter) || enter > 20f) return false;

        world = ray.GetPoint(enter);
        return true;
    }

    private static float FlatSqr(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude;
    }
}
