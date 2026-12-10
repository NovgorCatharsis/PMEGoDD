using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;

// A soldier that marches on the god. It can be captured and launched by the player,
// and while airborne it is a dynamic rigidbody that knocks others around.
[RequireComponent(typeof(Rigidbody))]
public class Human : MonoBehaviour
{
    public enum State
    {
        Marching,
        Captured,
        Flying
    }

    [SerializeField] private SoldierType type = SoldierType.Grunt;
    [SerializeField] private float speed = 0.03f;
    [SerializeField] private int damage = 1;
    [SerializeField] private float radius = 0.015f;
    [SerializeField] private bool runs;

    [Header("Cultist (the player's suicide bomber)")]
    [Tooltip("Friendly soldiers walk to the nearest building instead of the god and are spared by taps and burps")]
    [SerializeField] private bool friendly;
    [Tooltip("Seconds after spawn until it explodes on its own; 0 = never")]
    [SerializeField] private float fuseTime;
    [SerializeField] private float explosionRadius = 0.15f;
    [SerializeField] private float explosionEffectScale = 0.25f;

    [Header("Flight")]
    [SerializeField] private float gravity = 2f;
    [SerializeField] private float settleSpeed = 0.04f;
    [SerializeField] private float settleTime = 0.3f;
    [SerializeField] private float maxFlightTime = 4f;
    [SerializeField] private float recoverStun = 0.6f;
    [SerializeField] private float fallKillDepth = 0.5f;

    [Header("Knockback")]
    [SerializeField] private float knockTransfer = 0.7f;
    [SerializeField] private float knockLift = 0.35f;
    [SerializeField] private float minKnockSpeed = 0.08f;

    [Header("Animation")]
    [SerializeField] private string idleState = "Idle";
    [SerializeField] private string walkState = "Walk";
    [SerializeField] private string runState = "Run";
    [SerializeField] private string grabState = "Grab";
    [SerializeField] private float animFade = 0.15f;

    private enum Anim
    {
        None,
        Idle,
        Walk,
        Run,
        Grab
    }

    public SoldierType Type => type;
    public State Current { get; private set; } = State.Marching;
    public float Radius => radius;
    public float Gravity => gravity;
    public bool CanBeGrabbed => Current != State.Captured;
    public bool IsFriendly => friendly;

    private Overseer overseer;
    private Colony colony;
    private VisualEffects visualEffects;
    private Rigidbody body;
    private Animator animator;
    private int[] animHashes;
    private Anim currentAnim;
    private float stun;
    private float flightTimer;
    private float settleTimer;
    private Vector3 lastVelocity;
    private bool dead;
    private float fuse;

    private void Awake()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;

        animHashes = new[]
        {
            0,
            Animator.StringToHash(idleState),
            Animator.StringToHash(walkState),
            Animator.StringToHash(runState),
            Animator.StringToHash(grabState)
        };
    }

    // Awake runs once per instance; OnEnable runs on every spawn from the pool
    private void OnEnable()
    {
        colony.RegisterHuman(this);

        dead = false;
        Current = State.Marching;
        stun = 0f;
        flightTimer = 0f;
        settleTimer = 0f;
        lastVelocity = Vector3.zero;
        fuse = fuseTime;
        body.isKinematic = true;

        currentAnim = Anim.Idle;
        if (animator != null) animator.Play(animHashes[(int)Anim.Idle], 0, Random.value);
    }

    private void OnDisable()
    {
        if (colony != null) colony.UnregisterHuman(this);
    }

    // Called by the pool after placing a reused soldier
    public void SyncBody()
    {
        body.position = transform.position;
        body.rotation = transform.rotation;
    }

    public Human PoolSource { get; set; }

    private void Despawn()
    {
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        HumanPool.Release(this);
    }

    private void Update()
    {
        if (fuseTime > 0f && colony.IsPlaying)
        {
            fuse -= Time.deltaTime;
            if (fuse <= 0f)
            {
                Explode();
                return;
            }
        }

        if (Current != State.Marching) return;

        if (!colony.IsPlaying)
        {
            SetAnim(Anim.Idle);
            return;
        }

        if (stun > 0f)
        {
            stun -= Time.deltaTime;
            SetAnim(Anim.Idle);
            Separate();
            return;
        }

        March();
        Separate();
    }

    private void FixedUpdate()
    {
        if (Current != State.Flying) return;

        body.AddForce(Vector3.down * gravity, ForceMode.Acceleration);
        lastVelocity = body.linearVelocity;
        flightTimer += Time.fixedDeltaTime;

        Vector3 pos = body.position;
        if (pos.y < colony.GroundY - fallKillDepth)
        {
            Kill(false);
            return;
        }

        bool grounded = pos.y <= colony.GroundY + radius;
        if (grounded && lastVelocity.sqrMagnitude < settleSpeed * settleSpeed)
            settleTimer += Time.fixedDeltaTime;
        else
            settleTimer = 0f;

        if (settleTimer >= settleTime || (grounded && flightTimer >= maxFlightTime))
            Recover();
    }

    private void March()
    {
        Vector3 pos = transform.position;
        Vector3 to;

        if (friendly)
        {
            Building target = NearestBuilding(pos);
            if (target == null)
            {
                SetAnim(Anim.Idle);
                return;
            }

            to = target.transform.position - pos;
            to.y = 0f;
            if (to.magnitude <= target.Radius + radius + 0.01f)
            {
                Explode();
                return;
            }
        }
        else
        {
            EldritchGod god = overseer.God;
            if (god == null) return;

            if (god.FlatDistance(pos) <= radius)
            {
                god.TakeDamage(damage);
                visualEffects.PlayEffect("smokePuff", pos, 0.03f, 2f);
                dead = true;
                Despawn();
                return;
            }

            to = god.transform.position - pos;
            to.y = 0f;
        }

        if (to.sqrMagnitude < 1e-8f) return;
        Vector3 dir = to.normalized;

        pos += dir * (speed * Time.deltaTime);
        pos.y = overseer.GroundAt(pos, out Vector3 ground) ? ground.y : colony.GroundY;

        transform.position = pos;
        Face(dir);
        SetAnim(runs ? Anim.Run : Anim.Walk);
    }

    private Building NearestBuilding(Vector3 from)
    {
        Building best = null;
        float bestSqr = float.MaxValue;

        var buildings = colony.Buildings;
        for (int i = 0; i < buildings.Count; i++)
        {
            Vector3 d = buildings[i].transform.position - from;
            d.y = 0f;
            if (d.sqrMagnitude >= bestSqr) continue;

            bestSqr = d.sqrMagnitude;
            best = buildings[i];
        }
        return best;
    }

    // Kills every soldier in range and wrecks buildings; the god is unaffected
    private void Explode()
    {
        if (dead) return;
        dead = true;

        Vector3 center = transform.position;
        visualEffects.PlayEffect("explosion", center, explosionEffectScale, 3f);

        float sqr = explosionRadius * explosionRadius;

        // Copies: killing a soldier returns it to the pool, which edits colony.Humans
        var humans = new List<Human>(colony.Humans);
        for (int i = 0; i < humans.Count; i++)
        {
            Human h = humans[i];
            if (h == this) continue;
            if ((h.transform.position - center).sqrMagnitude <= sqr) h.Kill();
        }

        var buildings = new List<Building>(colony.Buildings);
        for (int i = 0; i < buildings.Count; i++)
        {
            Building b = buildings[i];
            Vector3 d = b.transform.position - center;
            d.y = 0f;
            float reach = explosionRadius + b.Radius;
            if (d.sqrMagnitude <= reach * reach) b.Demolish();
        }

        Despawn();
    }

    private void Face(Vector3 dir)
    {
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, 10f * Time.deltaTime);
    }

    // Keeps marching soldiers from overlapping each other and walking through buildings
    private void Separate()
    {
        Vector3 pos = transform.position;

        var buildings = colony.Buildings;
        for (int i = 0; i < buildings.Count; i++)
            PushOut(ref pos, buildings[i].transform.position, buildings[i].Radius + radius);

        var humans = colony.Humans;
        for (int i = 0; i < humans.Count; i++)
        {
            Human other = humans[i];
            if (other == this || other.Current != State.Marching) continue;

            PushOut(ref pos, other.transform.position, (radius + other.radius) * 0.5f);
        }

        transform.position = pos;
    }

    private static void PushOut(ref Vector3 pos, Vector3 center, float minDist)
    {
        Vector3 d = pos - center;
        d.y = 0f;

        float sqr = d.sqrMagnitude;
        if (sqr >= minDist * minDist) return;

        if (sqr < 1e-8f)
        {
            Vector2 r = Random.insideUnitCircle.normalized;
            pos += new Vector3(r.x, 0f, r.y) * minDist;
            return;
        }

        float dist = Mathf.Sqrt(sqr);
        pos += d / dist * (minDist - dist);
    }

    private void SetAnim(Anim anim)
    {
        if (anim == currentAnim) return;

        currentAnim = anim;
        if (animator != null)
            animator.CrossFadeInFixedTime(animHashes[(int)anim], animFade);
    }

    public void SetCaptured(bool captured)
    {
        if (captured)
        {
            Current = State.Captured;
            body.isKinematic = true;
            SetAnim(Anim.Grab);
            return;
        }

        if (Current == State.Captured) Land(0f);
    }

    // Moves a captured soldier; the slingshot drives this every frame
    public void HoldAt(Vector3 position, Vector3 facing)
    {
        transform.position = position;
        if (facing.sqrMagnitude > 1e-6f) Face(facing);
    }

    public void Launch(Vector3 velocity)
    {
        Current = State.Flying;
        flightTimer = 0f;
        settleTimer = 0f;

        SyncBody();
        body.isKinematic = false;
        body.linearVelocity = velocity;
        body.angularVelocity = Random.insideUnitSphere * 6f;
        lastVelocity = velocity;

        SetAnim(Anim.Grab);
    }

    public void Knock(Vector3 velocity)
    {
        if (dead) return;

        if (Current == State.Flying)
        {
            body.linearVelocity += velocity;
            return;
        }

        if (Current == State.Marching) Launch(velocity);
    }

    private void Recover()
    {
        Land(recoverStun);
    }

    private void Land(float stunTime)
    {
        body.isKinematic = true;
        Current = State.Marching;
        stun = stunTime;

        Vector3 pos = transform.position;
        pos.y = overseer.GroundAt(pos, out Vector3 ground) ? ground.y : colony.GroundY;
        transform.position = pos;

        Vector3 forward = transform.forward;
        forward.y = 0f;
        transform.rotation = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity;

        SetAnim(Anim.Idle);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (Current != State.Flying || dead) return;

        EldritchGod god = collision.collider.GetComponentInParent<EldritchGod>();

        if (fuseTime > 0f)
        {
            if (god != null || collision.collider.GetComponentInParent<Human>() != null ||
                collision.collider.GetComponentInParent<Building>() != null)
                Explode();
            return;
        }

        // Feeding is decided by the mouth trigger boxes on the god (see GodMouth); the body just bounces it
        if (god != null) return;

        Human other = collision.collider.GetComponentInParent<Human>();
        if (other == null || other.Current != State.Marching) return;

        float impact = lastVelocity.magnitude;
        if (impact < minKnockSpeed) return;

        float massRatio = body.mass / Mathf.Max(0.01f, other.body.mass);
        Vector3 push = lastVelocity * (knockTransfer * massRatio);
        push.y = Mathf.Max(push.y, 0f) + impact * knockLift * massRatio;
        other.Knock(push);
    }

    // Called by a mouth trigger when this soldier flies into it
    public void EnterMouth(EldritchGod god)
    {
        if (dead || Current != State.Flying) return;

        if (fuseTime > 0f) Explode();
        else god.Eat(this);
    }

    // Swallowed by the god: removed without leaving anything behind
    public void Consume()
    {
        if (dead) return;
        dead = true;
        Despawn();
    }

    public void Kill(bool bloody = true)
    {
        if (dead) return;
        dead = true;

        if (bloody) visualEffects.PlayEffect("blood", transform.position, 0.05f, 3f);
        Despawn();
    }
}
