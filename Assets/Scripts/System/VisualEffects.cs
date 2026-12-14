using System.Collections.Generic;
using CartoonFX;
using UnityEngine;

namespace DefaultNamespace
{
    // Plays one-shot particle effects from pools instead of instantiating and destroying them.
    // Each effect keeps a stack of idle instances; a single Update returns finished ones, so there are
    // no per-effect Destroy calls, coroutines or timers. A cap per effect recycles the oldest one when
    // a mass event (a burp, a horde dying) asks for more than the cap.
    public class VisualEffects : MonoBehaviour
    {
        [SerializeField] private GameObject smokePuff;
        [SerializeField] private GameObject explosion;
        [SerializeField] private GameObject blood;
        [SerializeField] private GameObject skull;
        [SerializeField] private GameObject iceHit;
        [SerializeField] private GameObject fireBreath;
        [SerializeField] private GameObject poisonCloud;

        [Header("Pooling")]
        [Tooltip("Instances created up front for each effect")]
        [SerializeField] private int prewarmCount = 8;
        [Tooltip("Most simultaneous instances of one effect; beyond this the oldest is restarted")]
        [SerializeField] private int maxActivePerEffect = 40;

        private class Instance
        {
            public GameObject go;
            public ParticleSystem[] systems;
            public Vector3 baseScale;
            public float[] baseGravity;
            public float[] baseSpeedLimit;
            public float releaseTime;
        }

        private class Pool
        {
            public GameObject prefab;
            public bool scaleGravity;
            public bool scaleSpeedLimit;
            public readonly Stack<Instance> idle = new Stack<Instance>();
            public readonly List<Instance> active = new List<Instance>();
        }

        private readonly Dictionary<string, Pool> pools = new Dictionary<string, Pool>();
        private Transform root;

        private void Awake()
        {
            Init();
        }

        private void Init()
        {
            if (root != null) return;

            root = new GameObject("EffectPool").transform;
            root.SetParent(transform, false);

            Register("smokePuff", smokePuff);
            Register("explosion", explosion);
            Register("blood", blood);
            Register("skull", skull);
            Register("ice", iceHit);
            Register("fireBreath", fireBreath, true);
            Register("poison", poisonCloud, scaleSpeedLimit: true);
        }

        // scaleGravity: flames rise by gravity, which does not shrink with the effect, so a tiny breath needs it scaled down
        // scaleSpeedLimit: the velocity clamp that stops a puff does not shrink either; without scaling it a small
        // cloud never reaches the limit and drifts across the whole scene
        private void Register(string effectName, GameObject prefab, bool scaleGravity = false, bool scaleSpeedLimit = false)
        {
            if (prefab == null) return;

            var pool = new Pool { prefab = prefab, scaleGravity = scaleGravity, scaleSpeedLimit = scaleSpeedLimit };
            pools[effectName] = pool;

            for (int i = 0; i < prewarmCount; i++)
                pool.idle.Push(Create(pool));
        }

        private Instance Create(Pool pool)
        {
            GameObject go = Instantiate(pool.prefab, root);
            go.SetActive(false);

            // Cartoon FX effects destroy their own object when finished by default; pooled ones must survive,
            // because the pool decides when they go back to idle
            foreach (CFXR_Effect cfxr in go.GetComponentsInChildren<CFXR_Effect>(true))
                cfxr.clearBehavior = CFXR_Effect.ClearBehavior.None;

            var systems = go.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem ps in systems)
            {
                var main = ps.main;
                main.stopAction = ParticleSystemStopAction.None;
            }

            return new Instance
            {
                go = go,
                systems = systems,
                baseScale = pool.prefab.transform.localScale,
                baseGravity = System.Array.ConvertAll(systems, ps => ps.main.gravityModifierMultiplier),
                baseSpeedLimit = System.Array.ConvertAll(systems, ps => ps.limitVelocityOverLifetime.limitMultiplier)
            };
        }

        public void PlayEffect(string effectName, Transform objectTransform, float effectScale, float effectLifetime)
        {
            PlayEffect(effectName, objectTransform.position, effectScale, effectLifetime, objectTransform.rotation);
        }

        public void PlayEffect(string effectName, Vector3 position, float effectScale, float effectLifetime)
        {
            PlayEffect(effectName, position, effectScale, effectLifetime, Quaternion.identity);
        }

        public void PlayEffect(string effectName, Vector3 position, float effectScale, float effectLifetime,
            Quaternion rotation)
        {
            Init();
            if (!pools.TryGetValue(effectName, out Pool pool)) return;

            Instance fx;
            if (pool.idle.Count > 0)
            {
                fx = pool.idle.Pop();
                if (fx.go == null) fx = Create(pool); // destroyed from outside, e.g. a scene unload
            }
            else if (pool.active.Count >= maxActivePerEffect)
            {
                // Over the cap: take over the effect that has been playing the longest
                fx = pool.active[0];
                pool.active.RemoveAt(0);
                Stop(fx);
            }
            else
            {
                fx = Create(pool);
            }

            Transform t = fx.go.transform;
            t.SetPositionAndRotation(position, rotation);
            t.localScale = fx.baseScale * effectScale;

            if (pool.scaleGravity)
            {
                for (int i = 0; i < fx.systems.Length; i++)
                {
                    var main = fx.systems[i].main;
                    main.gravityModifierMultiplier = fx.baseGravity[i] * effectScale;
                }
            }

            if (pool.scaleSpeedLimit)
            {
                for (int i = 0; i < fx.systems.Length; i++)
                {
                    var clamp = fx.systems[i].limitVelocityOverLifetime;
                    clamp.limitMultiplier = fx.baseSpeedLimit[i] * effectScale;
                }
            }

            fx.releaseTime = Time.time + effectLifetime;
            fx.go.SetActive(true);
            foreach (ParticleSystem ps in fx.systems) ps.Play(false);

            pool.active.Add(fx);
        }

        private void Update()
        {
            float now = Time.time;

            foreach (Pool pool in pools.Values)
            {
                // Effects are added in order but lifetimes differ, so check them all; the lists are short
                for (int i = pool.active.Count - 1; i >= 0; i--)
                {
                    Instance fx = pool.active[i];
                    if (now < fx.releaseTime) continue;

                    pool.active.RemoveAt(i);
                    Stop(fx);
                    pool.idle.Push(fx);
                }
            }
        }

        private static void Stop(Instance fx)
        {
            foreach (ParticleSystem ps in fx.systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            fx.go.SetActive(false);
        }
    }
}
