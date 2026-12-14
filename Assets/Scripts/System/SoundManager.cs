using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public enum Sfx
{
    Launch,
    Bounce,
    Slap,
    Death,
    Explosion,
    Fire,
    Ice,
    Burp,
    SmallBurp,
    Nyah = 11, // the scene stores these numbers, so they keep their values
    BomberScream = 12,
    DeathCrunch = 13,
    GodHit = 14
}

// Plays the music and every sound effect of the game. Effects are 3D: each one sounds from the object that
// caused it. A cue plays with its chance; the total number of simultaneous sounds is capped.
public class SoundManager : MonoBehaviour
{
    [Serializable]
    public class Variant
    {
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Seconds of leading silence to skip")]
        public float startAt;
    }

    [Serializable]
    public class Cue
    {
        public Sfx id;
        [Tooltip("One of these is picked at random")]
        public Variant[] variants;
        [Tooltip("Probability that a request is heard")]
        [Range(0f, 1f)] public float chance = 1f;
        [Range(0f, 0.3f)] public float pitchJitter = 0.05f;
        [Tooltip("Random delay up to this many seconds, so a crowd does not start on the same sample")]
        public float maxDelay;
    }

    [SerializeField] private AudioClip music;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.11f;
    [SerializeField, Range(0f, 1f)] private float effectsVolume = 0.5f;
    [Tooltip("Most effects playing at once; beyond this the oldest one is replaced")]
    [SerializeField] private int maxSounds = 100;
    [Header("End of the game")]
    [SerializeField] private AudioClip winSound;
    [SerializeField] private AudioClip lossSound;
    [SerializeField, Range(0f, 1f)] private float resultVolume = 0.2f;
    [Header("3D")]
    [Tooltip("Up to this distance from the camera a sound is at full volume")]
    [SerializeField] private float fullVolumeDistance = 0.7f;
    [Tooltip("The volume fades linearly to zero at this distance")]
    [SerializeField] private float silentDistance = 4f;
    [SerializeField] private Cue[] cues = new Cue[0];

    private class Voice
    {
        public AudioSource source;
        public Transform follow;
        public float startedAt;
    }

    private static SoundManager instance;

    private readonly Dictionary<Sfx, Cue> cueById = new Dictionary<Sfx, Cue>();
    private readonly List<Voice> voices = new List<Voice>();
    private AudioSource musicSource;
    private AudioSource resultSource;
    private Overseer overseer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    private void Awake()
    {
        instance = this;

        foreach (Cue cue in cues)
            cueById[cue.id] = cue;

        // The music has no source in the world, so it stays 2D
        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.spatialBlend = 0f;
        musicSource.clip = music;
        musicSource.loop = true;
        musicSource.volume = musicVolume;
        musicSource.priority = 0;

        // Like the music, the verdict is for the player rather than from a place in the room
        resultSource = gameObject.AddComponent<AudioSource>();
        resultSource.playOnAwake = false;
        resultSource.spatialBlend = 0f;
        resultSource.priority = 0;
    }

    private void Start()
    {
        overseer = Overseer.Instance;
        overseer.GodSpawned += StartMusic;
        overseer.Colony.Won += PlayWin;
        overseer.Colony.Lost += PlayLoss;
        if (overseer.God != null) StartMusic(overseer.God);
    }

    private void OnDestroy()
    {
        if (overseer == null) return;

        overseer.GodSpawned -= StartMusic;
        if (overseer.Colony == null) return;

        overseer.Colony.Won -= PlayWin;
        overseer.Colony.Lost -= PlayLoss;
    }

    private void StartMusic(EldritchGod god)
    {
        if (music != null && !musicSource.isPlaying) musicSource.Play();
    }

    private void PlayWin() => EndMusic(winSound);

    private void PlayLoss() => EndMusic(lossSound);

    // The music stays off until the game is started over (Play again reloads the scene)
    private void EndMusic(AudioClip result)
    {
        musicSource.Stop();
        if (result == null) return;

        resultSource.clip = result;
        resultSource.volume = resultVolume * effectsVolume;
        resultSource.Play();
    }

    // A sound that stays where it happened
    public static void Play(Sfx id, Vector3 position)
    {
        if (instance != null) instance.PlayCue(id, position, null, false);
    }

    // A sound that moves with its object
    public static void Play(Sfx id, Transform target)
    {
        if (instance != null) instance.PlayCue(id, target.position, target, false);
    }

    // Repeats until the object is released
    public static void PlayLoop(Sfx id, Transform target)
    {
        if (instance != null) instance.PlayCue(id, target.position, target, true);
    }

    // The object is going away: its loops end, its one-shot sounds finish where they are
    public static void Release(Transform target)
    {
        if (instance == null) return;

        foreach (Voice v in instance.voices)
        {
            // While a scene unloads, the sources can be gone before the manager itself
            if (v.source == null || v.follow != target) continue;

            if (v.source.loop) v.source.Stop();
            v.follow = null;
        }
    }

    private void PlayCue(Sfx id, Vector3 position, Transform follow, bool loop)
    {
        if (!cueById.TryGetValue(id, out Cue cue) || cue.variants == null || cue.variants.Length == 0) return;

        if (cue.chance < 1f && Random.value >= cue.chance) return;

        Variant variant = cue.variants[Random.Range(0, cue.variants.Length)];
        if (variant.clip == null) return;

        Voice voice = FreeVoice();
        if (voice == null) return;

        voice.follow = follow;
        voice.startedAt = Time.unscaledTime;

        AudioSource source = voice.source;
        source.transform.position = position;
        source.clip = variant.clip;
        source.loop = loop;
        source.volume = variant.volume * effectsVolume;
        source.pitch = 1f + Random.Range(-cue.pitchJitter, cue.pitchJitter);
        source.time = Mathf.Clamp(variant.startAt, 0f, Mathf.Max(0f, variant.clip.length - 0.01f));

        if (cue.maxDelay > 0f) source.PlayDelayed(Random.Range(0f, cue.maxDelay));
        else source.Play();
    }

    private Voice FreeVoice()
    {
        Voice oldest = null;
        foreach (Voice v in voices)
        {
            if (!v.source.isPlaying) return v;
            if (!v.source.loop && (oldest == null || v.startedAt < oldest.startedAt)) oldest = v;
        }

        if (voices.Count < maxSounds) return NewVoice();

        if (oldest != null) oldest.source.Stop();
        return oldest;
    }

    private Voice NewVoice()
    {
        var go = new GameObject("Sound");
        go.transform.SetParent(transform, false);

        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = fullVolumeDistance;
        source.maxDistance = silentDistance;
        source.dopplerLevel = 0f; // flying soldiers would otherwise bend the pitch of their screams

        var voice = new Voice { source = source };
        voices.Add(voice);
        return voice;
    }

    private void LateUpdate()
    {
        Colony colony = overseer != null ? overseer.Colony : null;
        bool over = colony != null && !colony.IsPlaying;

        foreach (Voice v in voices)
        {
            if (!v.source.isPlaying) continue;

            if (over && v.source.loop) v.source.Stop();
            else if (v.follow != null) v.source.transform.position = v.follow.position;
        }
    }
}
