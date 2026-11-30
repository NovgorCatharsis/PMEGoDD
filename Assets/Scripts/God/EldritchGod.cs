using System;
using System.Linq;
using Humans;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using Random = UnityEngine.Random;

public class EldritchGod : MonoBehaviour
{
    [SerializeField] private float scalePerGrowth = 0.1f;
    [SerializeField] private int growthPerHuman = 1;
    [SerializeField] private int maxGrowth = 0;
    [SerializeField] private float scaleSmoothing = 10f;

    [SerializeField] private int baseRequired = 2;
    [SerializeField] private float multiplierStep = 0.25f;
    [SerializeField] private float taskTimeMinutes = 3f;

    [SerializeField] private GameObject taskText;
    
    [SerializeField] private int[] progressToNextStage = { 1, 2, 3 };
    
    [SerializeField] private float animFade = 0.15f;
    private readonly string _feedOpenState = "Feed_Open";
    private readonly string _feedCloseState = "Feed_Close";
    
    public int Stage { get; private set; } = 1;
    
    public int NextStageThreshold => Stage <= progressToNextStage.Length ? progressToNextStage[Stage - 1] : 0;

    public int Growth => growth;
    public float SizeMultiplier => 1f + growth * scalePerGrowth;
    public GodTask Task { get; private set; }
    public float TimeLeft { get; private set; }
    public bool IsDead { get; private set; }
    public int tasksCompleted { get; private set; }

    public event Action<GodTask> TaskChanged;
    public event Action Died;

    private Colony colony;
    private Vector3 baseScale;
    private Vector3 targetScale;
    private int growth;
    private float multiplier = 1f;
    private Animator animator;
    private bool mouthOpen;
    private int feedOpenHash;
    private int feedCloseHash;

    private void Awake()
    {
        baseScale = transform.localScale;
        targetScale = baseScale;

        colony = Overseer.Instance.Colony;
        colony.EraChanged += OnEraChanged;

        feedOpenHash = Animator.StringToHash(_feedOpenState);
        feedCloseHash = Animator.StringToHash(_feedCloseState);
        RefreshAnimator();
    }

    private void Start()
    {
        tasksCompleted = 0;
        NewTask();
    }

    private void OnDestroy()
    {
        if (colony != null) colony.EraChanged -= OnEraChanged;
    }

    private void Update()
    {
        transform.localScale = Vector3.Lerp(
            transform.localScale, targetScale, 1f - Mathf.Exp(-scaleSmoothing * Time.deltaTime));

        if (IsDead || colony.GameOver) return;

        //TimeLeft -= Time.deltaTime;
        //Debug.Log("Time left: " + TimeLeft);
        //if (TimeLeft <= 0f) Die();
    }

    public void Feed(Human human)
    {
        if (IsDead)
        {
            human.SetHeld(false);
            return;
        }
        bool counts = Task.Accepts(human);

        human.Death();
        
        if (!counts)
        {
            Debug.Log(" GOD NOT SATISFIED. " + Task.Done+ "/" +Task.Required);
            return;
        }



        Grow(growthPerHuman);
        Task.Done++;
        Debug.Log("GOD SATISFIED. " + Task.Done+ "/" + Task.Required);

        if (Task.Done >= Task.Required)
        {
            multiplier += multiplierStep;
            tasksCompleted++;
            if (tasksCompleted >= NextStageThreshold) // REWRITE NORMALLY LATER
            {
                if (Stage == 1)
                {
                    var monster1 = GetChildGameObject(gameObject, "AR_monster_1_rig");
                    var monster2 = GetChildGameObject(gameObject, "AR_monster_2_rig");
                    monster1.SetActive(false);
                    monster2.SetActive(true);

                    taskText.transform.localPosition = new Vector3(0,0.08f,0);
                    // GetChildGameObject(gameObject, "AR_monster_1_rig").SetActive(false);
                    // GetChildGameObject(gameObject, "AR_monster_2_rig").SetActive(true);
                }
                else
                {
                    var monster2 = GetChildGameObject(gameObject, "AR_monster_2_rig");
                    var monster3 = GetChildGameObject(gameObject, "AR_monster_3_rig");
                    monster2.SetActive(false);
                    monster3.SetActive(true);
                    
                    taskText.transform.localPosition = new Vector3(0,0.24f,0);
                }
                
                RefreshAnimator();
                tasksCompleted = 0;
                Stage++;
            }

            NewTask();
        }
        else
        {
            TaskChanged?.Invoke(Task);
        }
    }

    private void Grow(int amount)
    {
        if (maxGrowth > 0 && growth >= maxGrowth) return;

        growth += amount;
        if (maxGrowth > 0) growth = Mathf.Min(growth, maxGrowth);

        targetScale = baseScale * SizeMultiplier;
    }

    private void NewTask()
    {
        Profession professions = Profession.Any;
        int eraMask = (1 << colony.Era) - 1;

        // Build the task around a living human so at least one of them satisfies it
        var humans = colony.Humans;
        if (humans.Count > 0)
        {
            Human seed = humans[Random.Range(0, humans.Count)];
            professions = seed.Profession | (Profession)Random.Range(0, (int)Profession.Any + 1);
            eraMask = (1 << (seed.Era - 1)) | Random.Range(0, 1 << colony.Era);
        }

        Task = new GodTask
        {
            Professions = professions,
            EraMask = eraMask,
            Required = Mathf.CeilToInt(baseRequired * multiplier)
        };
        Debug.Log("GOD DEMANDS " + Task.Professions + ", eras mask " + Task.EraMask + ". " + Task.Done+"/"+Task.Required);
        
        //TimeLeft = taskTimeMinutes * 60f;
        TaskChanged?.Invoke(Task);
    }

    private void OnEraChanged(int era)
    {
        multiplier = 1f;
    }

    public void OpenMouth()
    {
        if (IsDead || mouthOpen) return;

        mouthOpen = true;
        Play(feedOpenHash);
    }

    public void CloseMouth()
    {
        if (!mouthOpen) return;

        mouthOpen = false;
        Play(feedCloseHash);
    }

    private void Play(int state)
    {
        if (animator != null) animator.CrossFadeInFixedTime(state, animFade);
    }

    // each stage has its own
    private void RefreshAnimator()
    {
        animator = GetComponentInChildren<Animator>();
        mouthOpen = false;
    }

    private void Die()
    {
        IsDead = true;
        Died?.Invoke();
    }
    
    private GameObject GetChildGameObject(GameObject fromGameObject, string withName)
    {
        var allKids = fromGameObject.GetComponentsInChildren<Transform>(true);
        Debug.Log(allKids);
        var kid = allKids.FirstOrDefault(k => k.gameObject.name == withName);
        Debug.Log(kid);
        if (kid == null) return null;
        return kid.gameObject;
    }
}