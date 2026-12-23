using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Every ball is the bouncy default ball. The start screen offers three ball types that each
/// add an ability on the ability key (E): Split duplicates the ball, Glass shatters it into
/// pieces that hit everything nearby, and Booster fires it along a circling arrow. This holds
/// the choice for the rest of the game: points multiplier, weight, speed, looks, and abilities.
/// The game is paused until a ball is chosen.
/// </summary>
public class BallTypeManager : MonoBehaviour
{
    public static BallTypeManager Instance { get; private set; }

    /// <summary>True while the start screen is up. Gameplay scripts should ignore input until it clears.</summary>
    public static bool IsSelecting { get; private set; }

    /// <summary>Key for the Split Ball skill-tree ability when the chosen ball's own ability already uses E.</summary>
    public const Key SkillSplitKey = Key.R;

    [Header("Default Ball")]
    [Tooltip("The bouncy ball every run starts with. Its stats apply to every ball, and the chosen type's multipliers stack on top.")]
    [SerializeField] private BallTypeInfo defaultBall;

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
    [Tooltip("Seconds between uses of the Glass Ball skill-tree ability (Q). The Glass ball type's own shatter has no cooldown: it uses up the ball.")]
    [SerializeField, Min(0f)] private float glassCooldown = 10f;
    [SerializeField] private GameObject glassPiecesPrefab;
    [Tooltip("Initial launch speed for the eight Glass Ball pieces, in units per second.")]
    [SerializeField, Min(0f)] private float glassPiecesLaunchSpeed = 8f;

    [Header("Booster Ball")]
    [Tooltip("Seconds between boosts. Boosts are unlimited.")]
    [SerializeField, Min(0f)] private float boosterCooldown = 5f;
    [Tooltip("Speed the ball is fired at along the arrow, in units per second, before speed upgrades. A ball already moving faster keeps its speed.")]
    [SerializeField, Min(0f)] private float boosterLaunchSpeed = 35f;
    [Tooltip("How fast the arrow circles the ball, in degrees per second.")]
    [SerializeField] private float boosterArrowSpinSpeed = 180f;
    [Tooltip("Optional. Material for the arrow; Sprites/Default is used when empty.")]
    [SerializeField] private Material boosterArrowMaterial;

    [Header("UI Prefabs")]
    [SerializeField] private GameObject screenPrefab;
    [SerializeField] private GameObject splitHudPrefab;
    [Tooltip("The start-screen choices in card order: keys 1, 2 and 3. Don't include the default ball.")]
    [SerializeField] private BallTypeInfo[] ballTypes;

    private BallTypeSelectScreen screen;
    private BallTypeSplitHud splitHud;
    private BallTypeInfo current;
    private Material ballMaterial;
    private Color ballMaterialColor;
    private Material arrowMaterial;
    private PhysicsMaterial ballPhysicsMaterial;
    private AudioSource audioSource;
    private float nextSplitTime;
    private float nextGlassTime;
    private float nextBoostTime;
    private int splitsUsed;
    private bool choiceMade;
    private const Key SkillGlassKey = Key.Q;
    private const int GlassPieceCount = 8;

    /// <summary>The ball being played: the chosen type, or the default ball before a choice is made.</summary>
    public BallTypeInfo Current => current != null ? current : defaultBall;

    // Static so callers needn't null-check the manager. Scenes without one play the prefab ball as-is.
    public static float PointsMultiplier => Instance != null ? Instance.Combined(t => t.PointsMultiplier) : 1f;
    public static float WeightMultiplier => Instance != null ? Instance.Combined(t => t.WeightMultiplier) : 1f;
    public static float SpeedMultiplier => Instance != null ? Instance.Combined(t => t.SpeedMultiplier) : 1f;

    /// <summary>True when the Booster ball's ability is off cooldown. The arrows dim while it recharges.</summary>
    public static bool BoostReady => Instance != null && Time.time >= Instance.nextBoostTime;

    public static float BoosterArrowSpinSpeed => Instance != null ? Instance.boosterArrowSpinSpeed : 180f;

    /// <summary>Shared material for the Booster ball's arrows, created on first use.</summary>
    public static Material BoosterArrowMaterial => Instance != null ? Instance.GetArrowMaterial() : null;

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

        if (!ValidateBallTypes())
        {
            enabled = false;
            return;
        }

        GameObject screenObject = Instantiate(screenPrefab, transform);
        screen = screenObject.GetComponent<BallTypeSelectScreen>();
        if (screen == null)
        {
            Debug.LogError("BallTypeManager selection screen prefab is missing BallTypeSelectScreen.", this);
            enabled = false;
            Destroy(screenObject);
            return;
        }

        if (!screen.Initialize(ballTypes, Select))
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
        if (arrowMaterial != null)
            Destroy(arrowMaterial);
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
            SelectCard(0);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
            SelectCard(1);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
            SelectCard(2);
    }

    private void SelectCard(int index)
    {
        if (index < ballTypes.Length)
            Select(ballTypes[index].Type);
    }

    private void Select(BallType type)
    {
        if (choiceMade)
            return;

        BallTypeInfo selected = Array.Find(ballTypes, info => info.Type == type);
        if (selected == null)
        {
            Debug.LogError($"No ball type asset is configured for {type}.", this);
            return;
        }

        // A ball may already be waiting on the plunger from before the choice was made. It has
        // the default ball's weight, so only the chosen type's part is still to be applied.
        float defaultWeight = WeightMultiplier;

        choiceMade = true;
        current = selected;

        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
            ApplyTo(ball, defaultWeight);

        // Show which ball the next shatter would break.
        if (selected.Type == BallType.Glass && !TryGetComponent(out GlassShatterHighlight _))
            gameObject.AddComponent<GlassShatterHighlight>();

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

    /// <summary>Gives a freshly spawned ball the look, physics and ability of the chosen type.</summary>
    public static void Apply(GameObject ball)
    {
        if (Instance != null)
            Instance.ApplyTo(ball, 1f);
    }

    /// <param name="appliedWeight">Weight multiplier the ball's mass already includes.</param>
    private void ApplyTo(GameObject ball, float appliedWeight)
    {
        BallTypeInfo info = Current;
        if (info == null || ball == null)
            return;

        if (ball.TryGetComponent(out Rigidbody body))
        {
            if (BallSettingsManager.Instance != null)
                body.mass = BallSettingsManager.Instance.EffectiveWeight; // Includes the ball type's weight.
            else if (appliedWeight > 0f)
                body.mass *= WeightMultiplier / appliedWeight;
        }

        if (ball.TryGetComponent(out MeshRenderer ballRenderer))
            ballRenderer.sharedMaterial = GetBallMaterial(ballRenderer.sharedMaterial, info.Color);

        if (ball.TryGetComponent(out Collider ballCollider))
            ApplyBounciness(ballCollider);

        if (SkillTreeManager.DotUnlocked && !ball.TryGetComponent(out BallSkillEffects _))
            ball.AddComponent<BallSkillEffects>();

        if (info.Type == BallType.Booster && !ball.TryGetComponent(out BoosterBallArrow _))
            ball.AddComponent<BoosterBallArrow>();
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

    /// <summary>The default ball's stat, times the chosen type's once one is picked.</summary>
    private float Combined(Func<BallTypeInfo, float> stat)
    {
        float value = defaultBall != null ? stat(defaultBall) : 1f;
        if (current != null)
            value *= stat(current);
        return value;
    }

    private void ApplyBounciness(Collider ballCollider)
    {
        float typeBounciness = current != null && current.Bounciness >= 0f
            ? current.Bounciness
            : defaultBall != null ? defaultBall.Bounciness : -1f;

        float skillMultiplier = SkillTreeManager.BouncinessMultiplier;
        if (typeBounciness < 0f && Mathf.Approximately(skillMultiplier, 1f))
            return;

        float baseBounciness = typeBounciness >= 0f
            ? typeBounciness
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

    private Material GetBallMaterial(Material source, Color color)
    {
        if (ballMaterial != null && ballMaterialColor == color)
            return ballMaterial;

        // The colour changes once, when the choice is made. Select re-tints every ball right
        // after, so nothing keeps using the old material.
        Material previous = ballMaterial;
        ballMaterial = CreateTintedMaterial(source, color);
        ballMaterialColor = color;

        if (previous != null)
            Destroy(previous);

        return ballMaterial;
    }

    private Material GetArrowMaterial()
    {
        if (arrowMaterial != null)
            return arrowMaterial;

        if (boosterArrowMaterial != null)
        {
            arrowMaterial = new Material(boosterArrowMaterial);
            return arrowMaterial;
        }

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("BallTypeManager could not find the Sprites/Default shader for the Booster arrow. Assign a Booster Arrow Material.", this);
            return null;
        }

        arrowMaterial = new Material(shader) { name = "BoosterArrow" };
        return arrowMaterial;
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
        BallType type = current != null ? current.Type : BallType.Default;
        bool skillSplit = SkillTreeManager.SplitUnlocked;
        bool splitActive = type == BallType.Split || skillSplit;
        // The Split ball splits on E. Any other ball already uses E, so the skill-tree split moves to R.
        Key splitKey = type == BallType.Split ? BallTypeInfo.AbilityKey : SkillSplitKey;
        bool glassBall = type == BallType.Glass;
        bool skillGlass = SkillTreeManager.GlassUnlocked;
        bool boosterBall = type == BallType.Booster;
        bool active = splitActive || glassBall || skillGlass || boosterBall;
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
        float boostWait = nextBoostTime - Time.time;
        bool hasBallInPlay = ballsInPlay > 0;
        string status = "";
        bool abilityReady = false;
        Key abilityKey = BallTypeInfo.AbilityKey;

        if (splitActive)
        {
            if (!skillSplit && splitsLeft <= 0)
            {
                status = $"[{splitKey}] No splits left this ball";
            }
            else if (splitWait > 0f)
            {
                status = skillSplit
                    ? $"[{splitKey}] Split in {splitWait:0.0}s"
                    : $"[{splitKey}] Split in {splitWait:0.0}s  ({splitsLeft} left)";
            }
            else
            {
                status = skillSplit
                    ? $"[{splitKey}] Split ready"
                    : $"[{splitKey}] Split ready  ({splitsLeft} left)";
                abilityReady = true;
            }
        }

        if (glassBall)
        {
            AppendLine(ref status, hasBallInPlay
                ? $"[{abilityKey}] Shatter ready"
                : $"[{abilityKey}] Launch a ball to shatter");
            abilityReady |= hasBallInPlay;
        }

        if (boosterBall)
        {
            if (boostWait > 0f)
            {
                AppendLine(ref status, $"[{abilityKey}] Boost in {boostWait:0.0}s");
            }
            else
            {
                AppendLine(ref status, hasBallInPlay
                    ? $"[{abilityKey}] Boost ready"
                    : $"[{abilityKey}] Launch a ball to boost");
                abilityReady |= hasBallInPlay;
            }
        }

        if (skillGlass)
        {
            if (glassWait > 0f)
            {
                AppendLine(ref status, $"[{SkillGlassKey}] Shatter in {glassWait:0.0}s");
            }
            else
            {
                AppendLine(ref status, hasBallInPlay
                    ? $"[{SkillGlassKey}] Shatter ready"
                    : $"[{SkillGlassKey}] No ball in play");
                abilityReady |= hasBallInPlay;
            }
        }

        splitHud.SetStatus(
            status,
            abilityReady ? new Color(0.55f, 0.7f, 1f) : new Color(0.6f, 0.6f, 0.65f));

        if (Keyboard.current == null)
            return;

        if (splitActive && (skillSplit || splitsLeft > 0) && splitWait <= 0f &&
            Keyboard.current[splitKey].wasPressedThisFrame &&
            GameObject.FindGameObjectsWithTag("Ball").Length < maxBalls &&
            BallSplitter.TrySplit())
        {
            nextSplitTime = Time.time + splitCooldown;
            if (!skillSplit)
                splitsUsed++;
            PlaySplitSound();
        }

        // The Glass ball's shatter uses the ball up, which is its once-per-ball limit.
        if (glassBall && Keyboard.current[abilityKey].wasPressedThisFrame)
            TryShatterFastestBall();

        if (boosterBall && boostWait <= 0f && Keyboard.current[abilityKey].wasPressedThisFrame && BoostBallsInPlay())
            nextBoostTime = Time.time + boosterCooldown;

        if (skillGlass && glassWait <= 0f && Keyboard.current[SkillGlassKey].wasPressedThisFrame && TryShatterFastestBall())
            nextGlassTime = Time.time + glassCooldown;
    }

    private static void AppendLine(ref string status, string line)
    {
        status = status.Length > 0 ? status + "\n" + line : line;
    }

    private void PlaySplitSound()
    {
        if (splitSound == null || audioSource == null)
            return;

        audioSource.PlayOneShot(splitSound, splitVolume);
    }

    /// <summary>Fires every Booster ball in play along its arrow. Returns false if none was in play.</summary>
    private bool BoostBallsInPlay()
    {
        float speedMultiplier = UpgradeManager.Instance != null ? UpgradeManager.Instance.BallSpeedMultiplier : 1f;
        speedMultiplier *= SpeedMultiplier;
        float speed = boosterLaunchSpeed * speedMultiplier;

        bool boosted = false;
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (ball.TryGetComponent(out BoosterBallArrow booster) && booster.Boost(speed))
                boosted = true;
        }

        return boosted;
    }

    /// <summary>Breaks the fastest ball in play into Glass pieces. Returns false if nothing shattered.</summary>
    private bool TryShatterFastestBall()
    {
        Rigidbody ball = FindFastestBallInPlay();
        if (ball == null || !TrySpawnGlassPieces(ball))
            return false;

        Destroy(ball.gameObject);
        return true;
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

    private bool ValidateBallTypes()
    {
        if (defaultBall == null)
        {
            Debug.LogError("BallTypeManager needs its Default Ball assigned.", this);
            return false;
        }

        if (defaultBall.Type != BallType.Default)
        {
            Debug.LogError($"BallTypeManager's Default Ball '{defaultBall.name}' must have the Default type, not {defaultBall.Type}.", this);
            return false;
        }

        if (ballTypes == null || ballTypes.Length == 0)
        {
            Debug.LogError("BallTypeManager has no ball types to choose from.", this);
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

            if (info.Type == BallType.Default)
            {
                Debug.LogError($"Ball type asset '{info.name}' is the default ball. It goes in Default Ball, not in the choices.", this);
                return false;
            }

            for (int j = 0; j < i; j++)
            {
                if (ballTypes[j].Type == info.Type)
                {
                    Debug.LogError($"BallTypeManager has more than one asset assigned for {info.Type}.", this);
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The ball a shatter would break now: the fastest one rolling on the table, or null.</summary>
    public static Rigidbody FindFastestBallInPlay()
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
