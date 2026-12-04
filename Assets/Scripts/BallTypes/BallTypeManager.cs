using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Shows the start screen where the player picks a ball type, then holds that choice for
/// the rest of the game: points multiplier, weight, speed, looks, and abilities. The game
/// is paused until a ball is chosen.
/// </summary>
public class BallTypeManager : MonoBehaviour
{
    public static BallTypeManager Instance { get; private set; }

    /// <summary>True while the start screen is up. Gameplay scripts should ignore input until it clears.</summary>
    public static bool IsSelecting { get; private set; }

    [Header("Split Ball")]
    [Tooltip("Seconds between splits for the Split ball or the Split Ball skill-tree ability. Editable in the Inspector.")]
    [SerializeField, Min(0f)] private float splitCooldown = 3f;
    [Tooltip("The Split ball can't duplicate while this many balls are already on the table.")]
    [SerializeField, Min(2)] private int maxBalls = 8;

    [Header("Audio")]
    [Tooltip("Played when the player activates the Split ball's ability and a ball actually splits.")]
    [SerializeField] private AudioClip splitSound;
    [SerializeField, Range(0f, 1f)] private float splitVolume = 1f;

    [Header("Glass Ball")]
    [Tooltip("Seconds between uses of the Glass Ball skill-tree ability. Editable in the Inspector.")]
    [SerializeField, Min(0f)] private float glassCooldown = 10f;
    [SerializeField] private GameObject glassPiecesPrefab;
    [Tooltip("Initial launch speed for the eight Glass Ball pieces, in units per second.")]
    [SerializeField, Min(0f)] private float glassPiecesLaunchSpeed = 8f;


    [Header("UI Prefabs")]
    [SerializeField] private GameObject screenPrefab;
    [SerializeField] private GameObject splitHudPrefab;
    [Tooltip("Assign one asset for each ball type. They are matched by their BallType value.")]
    [SerializeField] private BallTypeInfo[] ballTypes;

    private BallTypeSelectScreen screen;
    private BallTypeSplitHud splitHud;
    private BallTypeInfo current;
    private BallTypeInfo[] ballTypesByType;
    private Material ballMaterial;
    private PhysicsMaterial ballPhysicsMaterial;
    private AudioSource audioSource;
    private float nextSplitTime;
    private float nextGlassTime;
    private int splitsUsed;
    private bool choiceMade;
    private const Key GlassKey = Key.Q;
    private const int GlassPieceCount = 8;

    public BallTypeInfo Current => current;

    // Static so callers needn't null-check the manager. Scenes without one play as the default ball.
    public static float PointsMultiplier => Instance != null && Instance.current != null ? Instance.current.PointsMultiplier : 1f;
    public static float WeightMultiplier => Instance != null && Instance.current != null ? Instance.current.WeightMultiplier : 1f;
    public static float SpeedMultiplier => Instance != null && Instance.current != null ? Instance.current.SpeedMultiplier : 1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D sound

        if (screenPrefab == null || splitHudPrefab == null)
        {
            Debug.LogError("BallTypeManager is missing its selection screen prefab or split HUD prefab reference.", this);
            enabled = false;
            return;
        }

        if (!TryGetBallTypesByType(out ballTypesByType))
        {
            enabled = false;
            return;
        }

        current = ballTypesByType[(int)BallType.Default];
        GameObject screenObject = Instantiate(screenPrefab, transform);
        screen = screenObject.GetComponent<BallTypeSelectScreen>();
        if (screen == null)
        {
            Debug.LogError("BallTypeManager selection screen prefab is missing BallTypeSelectScreen.", this);
            enabled = false;
            Destroy(screenObject);
            return;
        }

        if (!screen.Initialize(ballTypesByType, Select))
        {
            Debug.LogError("BallTypeManager could not initialize its selection screen prefab.", this);
            enabled = false;
            Destroy(screen.gameObject);
            return;
        }

        GameObject splitHudObject = Instantiate(splitHudPrefab, transform);
        splitHud = splitHudObject.GetComponent<BallTypeSplitHud>();
        if (splitHud == null)
        {
            Debug.LogError("BallTypeManager split HUD prefab is missing BallTypeSplitHud.", this);
            enabled = false;
            Destroy(splitHudObject);
            Destroy(screen.gameObject);
            return;
        }

        // Pause until a ball is picked. Other scripts set the time scale back to 1 in their
        // Start, so Update keeps it at 0 while the screen is up.
        IsSelecting = true;
        Time.timeScale = 0f;
        screen.Show();
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        Instance = null;
        IsSelecting = false;

        if (ballMaterial != null)
            Destroy(ballMaterial);
        if (ballPhysicsMaterial != null)
            Destroy(ballPhysicsMaterial);
    }

    private void Update()
    {
        if (IsSelecting)
        {
            Time.timeScale = 0f;
            HandleSelectKeys();
            return;
        }

        UpdateAbilities();
    }

    private void HandleSelectKeys()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame)
            Select(BallType.Default);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
            Select(BallType.Bouncy);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
            Select(BallType.Split);
    }

    private void Select(BallType type)
    {
        if (choiceMade)
            return;

        BallTypeInfo selected = GetBallType(type);
        if (selected == null)
        {
            Debug.LogError($"No ball type asset is configured for {type}.", this);
            return;
        }

        choiceMade = true;
        current = selected;

        // A ball may already be waiting on the plunger from before the choice was made.
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
            ApplyTo(ball);

        screen.Hide();
        StartCoroutine(BeginPlay());
    }

    private IEnumerator BeginPlay()
    {
        // Resume a frame later so the click or key that made the choice can't also be read by
        // other scripts (the 1-3 keys use items) once time starts again.
        yield return null;

        IsSelecting = false;
        Time.timeScale = 1f;
    }

    /// <summary>Gives a freshly spawned ball the look and physics of the chosen type.</summary>
    public static void Apply(GameObject ball)
    {
        if (Instance != null)
            Instance.ApplyTo(ball);
    }

    private void ApplyTo(GameObject ball)
    {
        if (current == null || ball == null)
            return;

        if (current.Type != BallType.Default)
        {
            // Called once per ball. The weight slider applies the same multiplier when it is moved.
            if (ball.TryGetComponent(out Rigidbody body))
                body.mass *= current.WeightMultiplier;

            if (ball.TryGetComponent(out MeshRenderer ballRenderer))
            {
                if (ballMaterial == null)
                    ballMaterial = CreateTintedMaterial(ballRenderer.sharedMaterial, current.Color);

                ballRenderer.sharedMaterial = ballMaterial;
            }
        }

        if (ball.TryGetComponent(out Collider ballCollider))
        {
            ApplyBounciness(ballCollider);
        }

        if (SkillTreeManager.DotUnlocked && !ball.TryGetComponent(out BallSkillEffects _))
            ball.AddComponent<BallSkillEffects>();
    }

    /// <summary>Refreshes skills on balls that already exist after a tree purchase.</summary>
    public void RefreshSkillEffects()
    {
        if (ballPhysicsMaterial != null)
        {
            Destroy(ballPhysicsMaterial);
            ballPhysicsMaterial = null;
        }

        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (ball.TryGetComponent(out Collider ballCollider))
                ApplyBounciness(ballCollider);

            if (SkillTreeManager.DotUnlocked && !ball.TryGetComponent(out BallSkillEffects _))
                ball.AddComponent<BallSkillEffects>();
        }
    }

    private void ApplyBounciness(Collider ballCollider)
    {
        float skillMultiplier = SkillTreeManager.BouncinessMultiplier;
        if (current.Bounciness < 0f && Mathf.Approximately(skillMultiplier, 1f))
            return;

        float baseBounciness = current.Bounciness >= 0f
            ? current.Bounciness
            : ballCollider.sharedMaterial != null ? ballCollider.sharedMaterial.bounciness : 0f;
        float bounciness = Mathf.Clamp01(baseBounciness * skillMultiplier);

        if (ballPhysicsMaterial == null || !Mathf.Approximately(ballPhysicsMaterial.bounciness, bounciness))
        {
            if (ballPhysicsMaterial != null)
                Destroy(ballPhysicsMaterial);

            ballPhysicsMaterial = CreateBouncyMaterial(ballCollider.sharedMaterial, bounciness);
        }

        ballCollider.sharedMaterial = ballPhysicsMaterial;
    }

    private static Material CreateTintedMaterial(Material source, Color color)
    {
        Material material = new Material(source);

        // Cover both the built-in (_Color) and URP (_BaseColor) shaders.
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);

        return material;
    }

    private static PhysicsMaterial CreateBouncyMaterial(PhysicsMaterial source, float bounciness)
    {
        PhysicsMaterial material = source != null
            ? new PhysicsMaterial { dynamicFriction = source.dynamicFriction, staticFriction = source.staticFriction, frictionCombine = source.frictionCombine }
            : new PhysicsMaterial { dynamicFriction = 0f, staticFriction = 0f };

        material.name = "BouncyBall";
        material.bounciness = bounciness;

        // Let the contacted surface contribute so a bouncy ball can't keep maximum
        // rebound against every obstacle.
        material.bounceCombine = PhysicsMaterialCombine.Average;
        return material;
    }

    private void UpdateAbilities()
    {
        bool skillSplit = SkillTreeManager.SplitUnlocked;
        bool splitActive = current != null && current.Type == BallType.Split || skillSplit;
        bool glassActive = SkillTreeManager.GlassUnlocked;
        bool active = splitActive || glassActive;
        if (splitHud != null)
            splitHud.SetVisible(active);

        if (!active || Time.timeScale <= 0f)
            return;

        // Splits are per ball: once nothing is in play, the next ball launched gets a fresh set.
        int ballsInPlay = CountBallsInPlay();
        if (ballsInPlay == 0)
            splitsUsed = 0;

        int splitsPerBall = UpgradeManager.Instance != null ? UpgradeManager.Instance.SplitsPerBall : UpgradeManager.BaseSplitsPerBall;
        int splitsLeft = Mathf.Max(0, splitsPerBall - splitsUsed);
        float splitWait = nextSplitTime - Time.time;
        float glassWait = nextGlassTime - Time.time;
        bool hasBallInPlay = ballsInPlay > 0;
        string status = "";
        bool abilityReady = false;

        if (splitActive)
        {
            if (!skillSplit && splitsLeft <= 0)
            {
                status = $"[{BallTypeInfo.SplitKey}] No splits left this ball";
            }
            else if (splitWait > 0f)
            {
                status = skillSplit
                    ? $"[{BallTypeInfo.SplitKey}] Split in {splitWait:0.0}s"
                    : $"[{BallTypeInfo.SplitKey}] Split in {splitWait:0.0}s  ({splitsLeft} left)";
            }
            else
            {
                status = skillSplit
                    ? $"[{BallTypeInfo.SplitKey}] Split ready"
                    : $"[{BallTypeInfo.SplitKey}] Split ready  ({splitsLeft} left)";
                abilityReady = true;
            }
        }

        if (glassActive)
        {
            if (status.Length > 0)
                status += "\n";

            if (glassWait > 0f)
            {
                status += $"[{GlassKey}] Shatter in {glassWait:0.0}s";
            }
            else
            {
                status += hasBallInPlay
                    ? $"[{GlassKey}] Shatter ready"
                    : $"[{GlassKey}] No ball in play";
                abilityReady |= hasBallInPlay;
            }
        }

        splitHud.SetStatus(
            status,
            abilityReady ? new Color(0.55f, 0.7f, 1f) : new Color(0.6f, 0.6f, 0.65f));

        if (Keyboard.current == null)
            return;

        if (splitActive && (skillSplit || splitsLeft > 0) && splitWait <= 0f &&
            Keyboard.current[BallTypeInfo.SplitKey].wasPressedThisFrame &&
            GameObject.FindGameObjectsWithTag("Ball").Length < maxBalls &&
            BallSplitter.TrySplit())
        {
            nextSplitTime = Time.time + splitCooldown;
            if (!skillSplit)
                splitsUsed++;
            PlaySplitSound();
        }

        if (glassActive && glassWait <= 0f && Keyboard.current[GlassKey].wasPressedThisFrame)
        {
            Rigidbody ball = FindFastestBallInPlay();
            if (ball != null && TrySpawnGlassPieces(ball))
            {
                Destroy(ball.gameObject);
                nextGlassTime = Time.time + glassCooldown;
            }
        }
    }

    private void PlaySplitSound()
    {
        if (splitSound == null || audioSource == null)
            return;

        audioSource.PlayOneShot(splitSound, splitVolume);
    }

    /// <summary>Balls rolling on the table. A ball waiting on the plunger is kinematic and doesn't count.</summary>
    private static int CountBallsInPlay()
    {
        int count = 0;
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (ball.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                count++;
        }

        return count;
    }

    private bool TryGetBallTypesByType(out BallTypeInfo[] typesByType)
    {
        int typeCount = (int)BallType.Split + 1;
        typesByType = new BallTypeInfo[typeCount];

        if (ballTypes == null || ballTypes.Length != typeCount)
        {
            Debug.LogError($"BallTypeManager expects {typeCount} ball type assets, but has {(ballTypes == null ? 0 : ballTypes.Length)}.", this);
            return false;
        }

        for (int i = 0; i < ballTypes.Length; i++)
        {
            BallTypeInfo info = ballTypes[i];
            if (info == null)
            {
                Debug.LogError($"BallTypeManager ball type asset at array index {i} is unassigned.", this);
                return false;
            }

            int typeIndex = (int)info.Type;
            if (typeIndex < 0 || typeIndex >= typeCount)
            {
                Debug.LogError($"Ball type asset '{info.name}' has an unsupported BallType value: {info.Type}.", this);
                return false;
            }

            if (typesByType[typeIndex] != null)
            {
                Debug.LogError($"BallTypeManager has more than one asset assigned for {info.Type}.", this);
                return false;
            }

            typesByType[typeIndex] = info;
        }

        for (int i = 0; i < typesByType.Length; i++)
        {
            if (typesByType[i] != null)
                continue;

            Debug.LogError($"BallTypeManager has no asset assigned for {(BallType)i}.", this);
            return false;
        }

        return true;
    }

    private BallTypeInfo GetBallType(BallType type)
    {
        int index = (int)type;
        return index >= 0 && index < ballTypesByType.Length
            ? ballTypesByType[index]
            : null;
    }

    private static Rigidbody FindFastestBallInPlay()
    {
        Rigidbody fastest = null;
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (!ball.TryGetComponent(out Rigidbody body) || body.isKinematic)
                continue;

            if (fastest == null || body.linearVelocity.sqrMagnitude > fastest.linearVelocity.sqrMagnitude)
                fastest = body;
        }

        return fastest;
    }

    private bool TrySpawnGlassPieces(Rigidbody sourceBall)
    {
        if (glassPiecesPrefab == null)
        {
            Debug.LogError("BallTypeManager requires a Glass Pieces prefab to use the Glass Ball ability.", this);
            return false;
        }

        Collider sourceCollider = sourceBall.GetComponent<Collider>();
        float sourceRadius = sourceCollider != null
            ? Mathf.Max(sourceCollider.bounds.extents.x, sourceCollider.bounds.extents.z)
            : 0f;

        for (int i = 0; i < GlassPieceCount; i++)
        {
            float angle = 2f * Mathf.PI * i / GlassPieceCount;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 spawnPosition = sourceBall.position + direction * sourceRadius;
            GameObject piece = Instantiate(glassPiecesPrefab, spawnPosition, Quaternion.identity);

            Collider pieceCollider = piece.GetComponent<Collider>();
            float pieceRadius = pieceCollider != null
                ? Mathf.Max(pieceCollider.bounds.extents.x, pieceCollider.bounds.extents.z)
                : 0f;
            piece.transform.position = sourceBall.position + direction * (sourceRadius + pieceRadius + 0.1f);

            Rigidbody pieceBody = piece.GetComponent<Rigidbody>();
            if (pieceBody == null)
                pieceBody = piece.AddComponent<Rigidbody>();

            if (!piece.TryGetComponent(out BallPieceProjectile _))
                piece.AddComponent<BallPieceProjectile>();

            pieceBody.linearVelocity = direction * glassPiecesLaunchSpeed;
            pieceBody.angularVelocity = Vector3.zero;
        }

        return true;
    }
}

