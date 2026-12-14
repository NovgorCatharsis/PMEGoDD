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

    [SerializeField] private SoldierType type = SoldierType.Warrior1;
    [SerializeField] private float speed = 0.03f;
    [SerializeField] private int damage = 1;
    [SerializeField] private float radius = 0.015f;
    [SerializeField] private bool runs;
    [Tooltip("A random 0..this value is added to the speed of every enemy at spawn")]
    [SerializeField] private float speedSpread = 0.05f;

    [Header("Health")]
    [SerializeField] private float maxHealth = 10f;

    [Header("Attack on the god")]
    [Tooltip("Seconds from the start of the attack animation to the moment the god takes damage")]
    [SerializeField] private float attackHitDelay = 0.9f;
    [Tooltip("An attack is called off when the god gets farther than this (it turned, moved or evolved) before the hit lands")]
    [SerializeField] private float attackBreakDistance = 0.02f;

    [Header("Spell effects")]
    [SerializeField] private Color frostTint = new Color(0.45f, 0.75f, 1f, 1f);
    [Tooltip("Height above the soldier where damage numbers appear")]
    [SerializeField] private float damageNumberHeight = 0.05f;

    [Header("Cultist (the player's suicide bomber)")]
    [Tooltip("Friendly soldiers walk to the nearest building instead of the god and are spared by taps and burps")]
    [SerializeField] private bool friendly;
    [Tooltip("Seconds after spawn until it explodes on its own; 0 = never")]
    [SerializeField] private float fuseTime;
    [Tooltip("Damage at the epicenter, falling off linearly to the minimum at the edge of the radius")]
    [SerializeField] private float explosionMaxDamage = 150f;
    [SerializeField] private float explosionMinDamage = 45f;
    [SerializeField] private float explosionRadius = 0.15f;
    [SerializeField] private float explosionEffectScale = 0.25f;
    [Tooltip("A walking cultist explodes when an enemy gets this close (edge to edge)")]
    [SerializeField] private float contactRange = 0.02f;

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
    [Tooltip("Slower contacts than this are bodies resting on each other, not bouncing off")]
    [SerializeField] private float bounceSoundSpeed = 0.08f;
    [SerializeField] private float bounceSoundDelay = 0.15f;

    [Header("Animation")]
    [SerializeField] private string idleState = "Idle";
    [SerializeField] private string walkState = "Walk";
    [SerializeField] private string runState = "Run";
    [SerializeField] private string grabState = "Grab";
    [SerializeField] private string attackState = "Attack";
    [Tooltip("Played by everyone lying on the ground after a fall")]
    [SerializeField] private string deathState = "Death";
    [SerializeField] private float animFade = 0.15f;

    private enum Anim
    {
        None,
        Idle,
        Walk,
        Run,
        Grab,
        Attack,
        Death
    }

    public SoldierType Type => type;
    public State Current { get; private set; } = State.Marching;
    public float Radius => radius;
    public float Gravity => gravity;
    public bool CanBeGrabbed => Current != State.Captured;
    public bool IsFriendly => friendly;
    public float Health { get; private set; }
    public float MaxHealth => maxHealth;
    public bool IsFrozen => frozenTime > 0f;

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
    private bool attacking;
    private float attackTimer;
    private bool lying;
    private bool airborne; // off the ground since the last slap
    private float bounceSoundAt; // 0 when no bounce is waiting to be heard
    private Collider bodyShape;
    private RigidbodyConstraints defaultConstraints;
    private float nextImpactTime;
    private float currentSpeed;
    private float frozenTime;
    private bool frostApplied;
    private Renderer[] renderers;
    private static readonly int ColorId = Shader.PropertyToID("_color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static MaterialPropertyBlock frostBlock;

    private void Awake()
    {
        overseer = Overseer.Instance;
        colony = overseer.Colony;
        visualEffects = overseer.VisualEffects;
        body = GetComponent<Rigidbody>();
        bodyShape = GetComponent<Collider>();
        defaultConstraints = body.constraints;
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        renderers = GetComponentsInChildren<Renderer>(true);
        animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;

        animHashes = new[]
        {
            0,
            Animator.StringToHash(idleState),
            Animator.StringToHash(walkState),
            Animator.StringToHash(runState),
            Animator.StringToHash(grabState),
            Animator.StringToHash(attackState),
            Animator.StringToHash(deathState)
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
        Health = maxHealth;
        StandUp();
        attacking = false;
        nextImpactTime = 0f;
        fuse = fuseTime;
        airborne = false;
        bounceSoundAt = 0f;
        if (friendly) SoundManager.PlayLoop(Sfx.BomberScream, transform);
        currentSpeed = speed + (friendly ? 0f : Random.Range(0f, speedSpread));
        Unfreeze();
        body.isKinematic = true;

        currentAnim = Anim.Idle;
        if (animator != null) animator.Play(animHashes[(int)Anim.Idle], 0, Random.value);
    }

    private void OnDisable()
    {
        if (colony != null) colony.UnregisterHuman(this);
        SoundManager.Release(transform);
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

        if (bounceSoundAt > 0f && Time.time >= bounceSoundAt) PlayBounce();

        if (Current != State.Marching) return;

        if (frozenTime > 0f)
        {
            frozenTime -= Time.deltaTime;
            if (frozenTime <= 0f) Unfreeze();
            return;
        }

        if (!colony.IsPlaying)
        {
            SetAnim(Anim.Idle);
            return;
        }

        if (stun > 0f)
        {
            stun -= Time.deltaTime;
            SetAnim(Anim.Death);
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
        UpdateLying();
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

    // While airborne a soldier flails; once it is on the ground it drops into the death pose, upright so
    // the animation reads correctly instead of being played on a tumbled body
    private void UpdateLying()
    {
        float lift = bodyShape.bounds.min.y - colony.GroundY;
        if (lift > 0.01f) airborne = true;

        if (!lying && lift <= 0.004f && body.linearVelocity.y <= 0.05f)
        {
            lying = true;
            body.angularVelocity = Vector3.zero;
            body.constraints = defaultConstraints | RigidbodyConstraints.FreezeRotation;

            Quaternion upright = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
            Vector3 onGround = body.position;
            onGround.y = colony.GroundY;
            body.rotation = upright;
            body.position = onGround;
            Slap();

            SetAnim(Anim.Death);
        }
        else if (lying && lift > 0.03f)
        {
            // Bounced back into the air
            StandUp();
            SetAnim(Anim.Grab);
        }
    }

    // An enemy hitting the ground, once per time in the air. It follows the landing rather than the floor
    // collision: physics reports that contact early, while the soldier is still a few centimetres up
    private void Slap()
    {
        if (!airborne || friendly) return;

        airborne = false;
        SoundManager.Play(Sfx.Slap, transform.position);
    }

    private void StandUp()
    {
        lying = false;
        if (body != null) body.constraints = defaultConstraints;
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

            if (TouchesEnemy(pos))
            {
                Explode();
                return;
            }
        }
        else
        {
            EldritchGod god = overseer.God;
            if (god == null) return;

            Vector3 body = god.ClosestBodyPoint(pos, out float reach);

            // The god may have turned or grown since the attack began: only a soldier still touching it keeps attacking
            if (attacking && reach > attackBreakDistance) attacking = false;

            if (attacking || reach <= radius)
            {
                Attack(god, pos);
                return;
            }

            to = body - pos;
            to.y = 0f;
        }

        if (to.sqrMagnitude < 1e-8f) return;
        Vector3 dir = to.normalized;

        pos += dir * (currentSpeed * Time.deltaTime);
        pos.y = overseer.GroundAt(pos, out Vector3 ground) ? ground.y : colony.GroundY;

        transform.position = pos;
        Face(dir);
        SetAnim(runs ? Anim.Run : Anim.Walk);
    }

    // Stops at the god, plays the attack animation, and only then deals the damage
    private void Attack(EldritchGod god, Vector3 pos)
    {
        if (!attacking)
        {
            attacking = true;
            attackTimer = attackHitDelay;
            SetAnim(Anim.Attack);
        }

        Vector3 toGod = god.transform.position - pos;
        toGod.y = 0f;
        if (toGod.sqrMagnitude > 1e-8f) Face(toGod.normalized);

        attackTimer -= Time.deltaTime;
        if (attackTimer > 0f) return;

        god.TakeDamage(damage);
        visualEffects.PlayEffect("smokePuff", pos, 0.03f, 2f);
        dead = true;
        Despawn();
    }

    // Walking cultists have no physics collision (marching soldiers are kinematic), so contact is a distance check
    private bool TouchesEnemy(Vector3 pos)
    {
        var humans = colony.Humans;
        for (int i = 0; i < humans.Count; i++)
        {
            Human h = humans[i];
            if (h == this || h.friendly || h.dead) continue;

            Vector3 d = h.transform.position - pos;
            d.y = 0f;
            float reach = radius + h.radius + contactRange;
            if (d.sqrMagnitude <= reach * reach) return true;
        }
        return false;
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
        SoundManager.Play(Sfx.Explosion, center);

        float sqr = explosionRadius * explosionRadius;

        // Copies: killing a soldier returns it to the pool, which edits colony.Humans
        var humans = new List<Human>(colony.Humans);
        for (int i = 0; i < humans.Count; i++)
        {
            Human h = humans[i];
            if (h == this) continue;

            float distSqr = (h.transform.position - center).sqrMagnitude;
            if (distSqr <= sqr) h.TakeDamage(ExplosionDamage(Mathf.Sqrt(distSqr)));
        }

        var buildings = new List<Building>(colony.Buildings);
        for (int i = 0; i < buildings.Count; i++)
        {
            Building b = buildings[i];
            Vector3 d = b.transform.position - center;
            d.y = 0f;
            // Measured to the building edge, so a big building is not shielded by its own size
            float edge = Mathf.Max(0f, d.magnitude - b.Radius);
            if (edge <= explosionRadius) b.TakeDamage(ExplosionDamage(edge));
        }

        Despawn();
    }

    private float ExplosionDamage(float distance)
    {
        return Mathf.Lerp(explosionMaxDamage, explosionMinDamage, Mathf.Clamp01(distance / explosionRadius));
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
            Unfreeze();
            StandUp();
            attacking = false;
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
        Unfreeze();
        StandUp();
        attacking = false;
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

        StandUp();
        SetAnim(stunTime > 0f ? Anim.Death : Anim.Idle);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (Current != State.Flying || dead) return;

        EldritchGod god = collision.collider.GetComponentInParent<EldritchGod>();

        if (fuseTime > 0f)
        {
            if (collision.collider.GetComponentInParent<Human>() != null ||
                collision.collider.GetComponentInParent<Building>() != null)
                Explode();
            return;
        }

        Human other = collision.collider.GetComponentInParent<Human>();
        Building building = collision.collider.GetComponentInParent<Building>();

        float normalSpeed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal));
        bool floor = god == null && other == null && building == null;
        // Two flying soldiers both get this collision: one bounce is enough for the pair
        if (!floor && !lying && normalSpeed >= bounceSoundSpeed &&
                 !(other != null && other.Current == State.Flying && other.GetHashCode() < GetHashCode()))
        {
            // Heard a moment later: on the way into the mouth a soldier often clips the god or a neighbour,
            // and being eaten within that moment cancels the sound
            if (bounceSoundAt == 0f) bounceSoundAt = Time.time + bounceSoundDelay;
        }

        // The knock is applied first and the damage after it: a hit that kills this soldier must not
        // cancel the shove the other one was due to receive (the flying soldier's own velocity is read
        // from lastVelocity, so it survives the despawn)
        // Feeding is decided by the mouth trigger boxes on the god (see GodMouth); the body just bounces it
        if (god == null) KnockOther(other);

        // Hitting anything at speed hurts: this soldier, and whatever it ran into
        CombatSettings combat = CombatSettings.Current;
        // Only the speed along the contact normal counts: sliding along the ground at full speed is not a hit
        float hit = combat.ImpactDamage(normalSpeed);
        if (hit <= 0f) return;

        TakeImpact(hit);
        if (dead && floor) Slap(); // a soldier killed by the fall never gets as far as landing
        if (other != null) other.TakeImpact(hit);
        else if (building != null) building.TakeImpact(hit * combat.BuildingImpactShare);
    }

    private void KnockOther(Human other)
    {
        if (other == null || other.Current != State.Marching) return;

        float impact = lastVelocity.magnitude;
        if (impact < minKnockSpeed) return;

        float massRatio = body.mass / Mathf.Max(0.01f, other.body.mass);
        Vector3 push = lastVelocity * (knockTransfer * massRatio);
        push.y = Mathf.Max(push.y, 0f) + impact * knockLift * massRatio;
        other.Knock(push);
    }

    // Collision damage with a cooldown: two soldiers in a pile-up cannot keep hurting each other every frame
    public void TakeImpact(float amount)
    {
        if (dead || Time.time < nextImpactTime) return;

        nextImpactTime = Time.time + CombatSettings.Current.ImpactCooldown;
        TakeDamage(amount, true);
    }

    // deathSound: a soldier killed by a tap or a collision may squelch
    public void TakeDamage(float amount, bool deathSound = false)
    {
        if (dead || amount <= 0f) return;

        if (!friendly)
            DamageNumbers.Show(transform.position + Vector3.up * damageNumberHeight, amount);

        Health -= amount;
        if (Health > 0f) return;

        if (deathSound && !friendly)
        {
            // A wet squelch and a crunch together
            SoundManager.Play(Sfx.Death, transform.position);
            SoundManager.Play(Sfx.DeathCrunch, transform.position);
        }
        Kill();
    }

    // Frozen soldiers stand still (no marching, no attacking) with a frosty tint; only marching enemies freeze
    public void Freeze(float seconds)
    {
        if (dead || friendly || Current != State.Marching) return;

        frozenTime = Mathf.Max(frozenTime, seconds);
        frostApplied = true;
        if (animator != null) animator.speed = 0f;

        frostBlock ??= new MaterialPropertyBlock();
        frostBlock.SetColor(ColorId, frostTint);
        frostBlock.SetColor(BaseColorId, frostTint);
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].SetPropertyBlock(frostBlock);
    }

    private void Unfreeze()
    {
        frozenTime = 0f;
        if (!frostApplied) return;
        frostApplied = false;

        if (animator != null) animator.speed = 1f;
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].SetPropertyBlock(null);
    }

    // Called by a mouth trigger when this soldier flies into it
    public void EnterMouth(EldritchGod god)
    {
        if (dead || Current != State.Flying) return;

        if (friendly) god.EatCultist(this);
        else god.Eat(this);
    }

    // Swallowed by the god: removed without leaving anything behind
    private void PlayBounce()
    {
        bounceSoundAt = 0f;
        SoundManager.Play(Sfx.Bounce, transform.position);
    }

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

        if (bounceSoundAt > 0f) PlayBounce(); // killed by the hit itself: it still bounced
        if (bloody) visualEffects.PlayEffect("blood", transform.position, 0.05f, 3f);
        Despawn();
    }
}
