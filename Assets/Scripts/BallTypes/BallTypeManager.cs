using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Every ball is the bouncy default ball. Ball types add abilities to it: Burst fires it along
/// a circling arrow, Glass shatters it to hit everything nearby, and Split duplicates it. With
/// the skill tree, ball types are bought as nodes and each one takes the next number key in the
/// order it was unlocked; the tree's other nodes tune and combine the abilities. Scenes without
/// the tree keep the start screen, where one ball type is chosen for the run and uses E.
/// </summary>
public class BallTypeManager : MonoBehaviour
{
    public static BallTypeManager Instance { get; private set; }

    /// <summary>True while the start screen is up. Gameplay scripts should ignore input until it clears.</summary>
    public static bool IsSelecting { get; private set; }

    [Header("Default Ball")]
    [Tooltip("The bouncy ball every run starts with. Its stats apply to every ball, and a chosen type's multipliers stack on top.")]
    [SerializeField] private BallTypeInfo defaultBall;

    [Header("Controls")]
    [Tooltip("Ability keys for skill-tree ball types, in the order the ball types were unlocked.")]
    [SerializeField] private Key[] abilityKeys = { Key.Digit1, Key.Digit2, Key.Digit3 };

    [Header("Split Ball")]
    [Tooltip("Seconds between splits. Editable in the Inspector.")]
    [SerializeField, Min(0f)] private float splitCooldown = 3f;
    [Tooltip("Balls can't split while this many balls are already on the table.")]
    [SerializeField, Min(2)] private int maxBalls = 8;

    [Header("Audio")]
    [Tooltip("Plays the ball-type sounds. Lives on its own child object so other managers on this object don't pick it up.")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("Played when a ball actually splits.")]
    [SerializeField] private AudioClip splitSound;
    [SerializeField, Range(0f, 1f)] private float splitVolume = 1f;

    [Header("Glass Ball")]
    [Tooltip("How far from the ball a shatter reaches, in world units, before Bigger Pane.")]
    [SerializeField, Min(0f)] private float glassShatterRadius = 9f;
    [Tooltip("The ring that flashes out to the edge of a shatter. Under this object in the hierarchy.")]
    [SerializeField] private GlassShatterBlast glassShatterBlast;
    [Tooltip("The ring that marks the ball the next shatter will break. Starts disabled; turned on once Glass is owned.")]
    [SerializeField] private GlassShatterHighlight glassShatterHighlight;
    [Tooltip("A Burst-fired Detonation Ball shatters on the next thing it touches. Above 0, it also shatters by itself after this many seconds if it has touched nothing.")]
    [SerializeField, Min(0f)] private float detonationFuse = 0f;
    [Tooltip("The shards Shatter Shrapnel launches from a shatter.")]
    [SerializeField] private GameObject glassPiecesPrefab;
    [Tooltip("Launch speed of the Shatter Shrapnel shards, in units per second.")]
    [SerializeField, Min(0f)] private float glassPiecesLaunchSpeed = 8f;
    [Tooltip("Seconds between the tics of Shard Slice's bleed.")]
    [SerializeField, Min(0.05f)] private float bleedTickInterval = 1f;
    [Tooltip("Share of a ball hit's damage and score each bleed tic deals. 0.05 = 5%.")]
    [SerializeField, Range(0f, 1f)] private float bleedTickFraction = 0.05f;

    [Header("Burst Ball")]
    [Tooltip("Seconds between boosts for a ball chosen on the start screen. With the skill tree the Burst Ball node sets the cooldown.")]
    [SerializeField, Min(0f)] private float boosterCooldown = 5f;
    [Tooltip("Speed the ball is fired at along the arrow, in units per second, before speed upgrades. A ball already moving faster keeps its speed.")]
    [SerializeField, Min(0f)] private float boosterLaunchSpeed = 35f;
    [Tooltip("How fast the arrow circles the ball, in degrees per second.")]
    [SerializeField] private float boosterArrowSpinSpeed = 180f;

    [Header("UI")]
    [Tooltip("The ability status label, under this object in the hierarchy.")]
    [SerializeField] private BallTypeSplitHud splitHud;
    [Tooltip("Optional start screen for scenes without the skill tree. Leave empty where ball types are bought in the tree.")]
    [SerializeField] private BallTypeSelectScreen screen;
    [Tooltip("The start-screen choices in card order: keys 1, 2 and 3. Don't include the default ball.")]
    [SerializeField] private BallTypeInfo[] ballTypes;

    private static readonly Color ReadyColor = new Color(0.55f, 0.7f, 1f);
    private static readonly Color WaitingColor = new Color(0.6f, 0.6f, 0.65f);

    private readonly List<BallType> chosenAbilities = new List<BallType>(1);
    private readonly HashSet<UnityEngine.Object> shatterTargets = new HashSet<UnityEngine.Object>();
    private BallTypeInfo current;
    private Material ballMaterial;
    private Color ballMaterialColor;
    private PhysicsMaterial ballPhysicsMaterial;
    private float nextSplitTime;
    private float nextBoostTime;
    private bool choiceMade;

    /// <summary>The ball being played: the type chosen on the start screen, or the default ball.</summary>
    public BallTypeInfo Current => current != null ? current : defaultBall;

    // Static so callers needn't null-check the manager. Scenes without one play the prefab ball as-is.
    public static float PointsMultiplier => Instance != null ? Instance.Combined(t => t.PointsMultiplier) : 1f;
    public static float WeightMultiplier => Instance != null ? Instance.Combined(t => t.WeightMultiplier) : 1f;
    public static float SpeedMultiplier => Instance != null ? Instance.Combined(t => t.SpeedMultiplier) : 1f;

    /// <summary>True when the Burst ability is off cooldown. The arrows dim while it recharges.</summary>
    public static bool BoostReady => Instance != null && Time.time >= Instance.nextBoostTime;

    public static float BoosterArrowSpinSpeed => Instance != null ? Instance.boosterArrowSpinSpeed : 180f;

    /// <summary>Shatters this ball still has. Every ball counts its own.</summary>
    public static int ShattersLeft(BallSkillEffects ball) =>
        Instance != null && ball != null ? Mathf.Max(0, Instance.ShattersPerBall - ball.ShattersUsed) : 0;

    /// <summary>Splits this ball still has. Every ball counts its own.</summary>
    public static int SplitsLeft(BallSkillEffects ball) =>
        Instance != null && ball != null ? Mathf.Max(0, Instance.SplitsPerBall - ball.SplitsUsed) : 0;

    /// <summary>The ball the Glass key would shatter now, or null. The shatter ring marks it.</summary>
    public static Rigidbody FindShatterTarget() =>
        Instance != null ? Instance.FindTarget(BallType.Glass, out _, out _) : null;

    /// <summary>The ball types with a working ability, in ability-key order.</summary>
    private IReadOnlyList<BallType> Abilities =>
        SkillTreeManager.IsSkillTreeActive ? SkillTreeManager.BallUnlockOrder : chosenAbilities;

    private float BurstCooldown =>
        SkillTreeManager.IsSkillTreeActive ? SkillTreeManager.Value(SkillEffect.BurstBall) : boosterCooldown;

    private int ShattersPerBall =>
        SkillTreeManager.IsSkillTreeActive ? Mathf.RoundToInt(SkillTreeManager.Value(SkillEffect.GlassBall)) : 1;

    private int SplitsPerBall
    {
        get
        {
            if (SkillTreeManager.IsSkillTreeActive)
                return Mathf.RoundToInt(SkillTreeManager.Value(SkillEffect.SplitBall));

            return UpgradeManager.Instance != null ? UpgradeManager.Instance.SplitsPerBall : UpgradeManager.BaseSplitsPerBall;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (splitHud == null)
        {
            Debug.LogError("BallTypeManager is missing its split HUD reference. It sits under this object in the hierarchy.", this);
            enabled = false;
            return;
        }

        if (audioSource == null)
            Debug.LogWarning("BallTypeManager has no Audio Source assigned, so the split sound won't play.", this);

        if (glassShatterBlast == null)
            Debug.LogWarning("BallTypeManager has no Glass Shatter Blast assigned, so shatters have no flash.", this);

        if (!ValidateDefaultBall())
        {
            enabled = false;
            if (screen != null)
                screen.Hide();
            return;
        }

        // No start screen: ball types are bought in the skill tree and the run starts at once.
        if (screen == null)
            return;

        if (!ValidateBallTypes() || !screen.Initialize(ballTypes, Select))
        {
            Debug.LogError("BallTypeManager could not initialize its selection screen.", this);
            enabled = false;
            screen.Hide();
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
        chosenAbilities.Clear();
        chosenAbilities.Add(selected.Type);

        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
            ApplyTo(ball, defaultWeight);

        RefreshGlassHighlight();
        screen.Hide();
        StartCoroutine(BeginPlay());
    }

    private IEnumerator BeginPlay()
    {
        // Resume a frame later so the click or key that made the choice can't also be read by
        // other scripts once time starts again.
        yield return null;

        IsSelecting = false;
        Time.timeScale = 1f;
    }

    /// <summary>Gives a freshly spawned ball the look, physics and abilities of the run so far.</summary>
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

        ApplyBurstArrow(ball);
    }

    /// <summary>The Ball prefab carries the arrow, switched off until the Burst ability is owned.</summary>
    private void ApplyBurstArrow(GameObject ball)
    {
        if (!Owns(BallType.Booster))
            return;

        if (ball.TryGetComponent(out BoosterBallArrow booster))
            booster.enabled = true;
        else
            Debug.LogWarning($"Ball '{ball.name}' has no BoosterBallArrow, so it gets no Burst arrow.", ball);
    }

    /// <summary>
    /// Brings balls that already exist up to date after a skill-tree purchase. Contact skills
    /// need nothing here: the Ball prefab's BallSkillEffects checks what is owned on each hit.
    /// </summary>
    public void RefreshSkillEffects()
    {
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
            ApplyBurstArrow(ball);

        RefreshGlassHighlight();
    }

    /// <summary>Shows which ball the next shatter would break, once the Glass ability is owned.</summary>
    private void RefreshGlassHighlight()
    {
        if (!Owns(BallType.Glass))
            return;

        if (glassShatterHighlight != null)
            glassShatterHighlight.enabled = true;
        else
            Debug.LogWarning("BallTypeManager has no Glass Shatter Highlight assigned, so the shatter target isn't marked.", this);
    }

    private bool Owns(BallType type)
    {
        IReadOnlyList<BallType> abilities = Abilities;
        for (int i = 0; i < abilities.Count; i++)
        {
            if (abilities[i] == type)
                return true;
        }

        return false;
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
        float bounciness = current != null && current.Bounciness >= 0f
            ? current.Bounciness
            : defaultBall != null ? defaultBall.Bounciness : -1f;

        if (bounciness < 0f)
            return;

        bounciness = Mathf.Clamp01(bounciness);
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
        IReadOnlyList<BallType> abilities = Abilities;

        // Hidden while the game is paused, so it doesn't sit on top of the skill tree or a menu.
        bool active = abilities.Count > 0 && Time.timeScale > 0f;
        splitHud.SetVisible(active);

        if (!active)
            return;

        bool hasBallInPlay = CountBallsInPlay() > 0;

        for (int slot = 0; slot < abilities.Count; slot++)
        {
            Key key = KeyFor(slot);
            if (Keyboard.current == null || key == Key.None || !Keyboard.current[key].wasPressedThisFrame)
                continue;

            switch (abilities[slot])
            {
                case BallType.Booster:
                    UseBurst();
                    break;
                case BallType.Glass:
                    UseGlass();
                    break;
                case BallType.Split:
                    UseSplit();
                    break;
            }
        }

        string status = string.Empty;
        bool anyReady = false;
        for (int slot = 0; slot < abilities.Count; slot++)
        {
            string line = DescribeAbility(abilities[slot], KeyLabel(KeyFor(slot)), hasBallInPlay, out bool ready);
            status = status.Length > 0 ? status + "\n" + line : line;
            anyReady |= ready;
        }

        splitHud.SetStatus(status, anyReady ? ReadyColor : WaitingColor);
    }

    /// <summary>Skill-tree ball types use the number keys in unlock order. A start-screen ball uses E.</summary>
    private Key KeyFor(int slot)
    {
        if (!SkillTreeManager.IsSkillTreeActive)
            return BallTypeInfo.AbilityKey;

        return abilityKeys != null && slot < abilityKeys.Length ? abilityKeys[slot] : Key.None;
    }

    private static string KeyLabel(Key key)
    {
        if (key == Key.None)
            return "-";

        return Keyboard.current != null ? Keyboard.current[key].displayName : key.ToString();
    }

    private string DescribeAbility(BallType type, string key, bool hasBallInPlay, out bool ready)
    {
        ready = false;

        switch (type)
        {
            case BallType.Booster:
            {
                float wait = nextBoostTime - Time.time;
                if (wait > 0f)
                    return $"[{key}] Burst in {wait:0.0}s";

                ready = hasBallInPlay;
                return hasBallInPlay ? $"[{key}] Burst ready" : $"[{key}] Launch a ball to burst";
            }

            case BallType.Glass:
            {
                if (!hasBallInPlay)
                    return $"[{key}] Launch a ball to shatter";

                // A Burst-fired Detonation Ball is about to shatter without the key.
                string detonation = DescribeDetonation();

                if (FindTarget(BallType.Glass, out int left, out int balls) == null)
                    return $"[{key}] No shatters left{detonation}";

                ready = true;
                return $"[{key}] Shatter ready  {DescribeUses(left, balls)}{detonation}";
            }

            case BallType.Split:
            {
                if (!hasBallInPlay)
                    return $"[{key}] Launch a ball to split";

                if (FindTarget(BallType.Split, out int left, out int balls) == null)
                    return $"[{key}] No splits left";

                float wait = nextSplitTime - Time.time;
                if (wait > 0f)
                    return $"[{key}] Split in {wait:0.0}s  {DescribeUses(left, balls)}";

                ready = true;
                return $"[{key}] Split ready  {DescribeUses(left, balls)}";
            }

            default:
                return string.Empty;
        }
    }

    /// <summary>Uses left on the ball the key acts on, and how many balls still have some when it's more than that one.</summary>
    private static string DescribeUses(int left, int balls)
    {
        return balls > 1 ? $"({left} left, {balls} balls)" : $"({left} left)";
    }

    /// <summary>The soonest shatter a Burst has set up, for the Glass line of the HUD. Empty when no ball is armed.</summary>
    private static string DescribeDetonation()
    {
        bool armed = false;
        float soonest = float.PositiveInfinity;
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (!ball.TryGetComponent(out BallSkillEffects skills) || !skills.IsDetonating)
                continue;

            armed = true;
            if (skills.HasFuse)
                soonest = Mathf.Min(soonest, skills.FuseRemaining);
        }

        if (!armed)
            return string.Empty;

        // Its own line, in the countdown ring's orange.
        string text = float.IsPositiveInfinity(soonest) ? "Detonates on next hit" : $"Detonation in {soonest:0.0}s";
        return $"\n<color=#FF8A33>{text}</color>";
    }

    private void UseBurst()
    {
        if (Time.time < nextBoostTime || !BoostBallsInPlay())
            return;

        nextBoostTime = Time.time + BurstCooldown;

        // Potential Recovery: the Burst gives some nudge stamina back.
        float recovery = SkillTreeManager.Value(SkillEffect.PotentialRecovery);
        if (recovery > 0f && NudgeController.Instance != null)
            NudgeController.Instance.RecoverStamina(recovery);
    }

    private void UseGlass()
    {
        Rigidbody ball = FindTarget(BallType.Glass, out _, out _);
        if (ball == null)
            return;

        // With the Shatter Ball the final shatter leaves the ball on the table.
        Shatter(ball, !SkillTreeManager.Has(SkillEffect.ShatterBall));
    }

    private void UseSplit()
    {
        if (Time.time < nextSplitTime)
            return;

        Rigidbody ball = FindTarget(BallType.Split, out _, out _);
        if (ball != null && Split(ball))
            nextSplitTime = Time.time + splitCooldown;
    }

    /// <summary>Kinetic Transfer: a nudge takes a share of the full cooldown off a recharging Burst.</summary>
    public void OnNudged()
    {
        float share = SkillTreeManager.Value(SkillEffect.KineticTransfer);
        if (share > 0f && nextBoostTime > Time.time)
            nextBoostTime -= BurstCooldown * share;
    }

    /// <summary>
    /// A ball fired by a Burst has landed its hit. The Detonation Ball shatters it there and the
    /// Splat Ball splits it, each using up one of that ball's uses. The Detonation Ball goes off
    /// on anything solid; without it only an obstacle or enemy brings the ball here.
    /// </summary>
    public void TriggerArmedContact(Rigidbody ball)
    {
        if (ball == null)
            return;

        bool shattered = SkillTreeManager.Has(SkillEffect.DetonationBall) && Shatter(ball, false);

        // A shatter already splits the ball when the Shatter Ball is owned.
        bool alreadySplit = shattered && SkillTreeManager.Has(SkillEffect.ShatterBall);
        if (SkillTreeManager.Has(SkillEffect.SplatBall) && !alreadySplit)
            Split(ball);
    }

    private void PlaySplitSound()
    {
        if (splitSound == null || audioSource == null)
            return;

        audioSource.PlayOneShot(splitSound, splitVolume);
    }

    /// <summary>Fires every ball in play along its arrow. Returns false if none was in play.</summary>
    private bool BoostBallsInPlay()
    {
        float speedMultiplier = UpgradeManager.Instance != null ? UpgradeManager.Instance.BallSpeedMultiplier : 1f;
        speedMultiplier *= SpeedMultiplier;
        float speed = boosterLaunchSpeed * speedMultiplier;

        // The combo balls act on the first thing a boosted ball hits.
        bool detonation = SkillTreeManager.Has(SkillEffect.DetonationBall);
        bool arm = detonation || SkillTreeManager.Has(SkillEffect.SplatBall);

        bool boosted = false;
        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (!ball.TryGetComponent(out BoosterBallArrow booster) || !booster.Boost(speed))
                continue;

            boosted = true;
            if (arm && ball.TryGetComponent(out BallSkillEffects skills))
                skills.Arm(detonation && ShattersLeft(skills) > 0, detonationFuse);
        }

        return boosted;
    }

    /// <summary>
    /// Shatters a ball: everything within the blast takes a ball hit. Shard Slice makes what
    /// was hit bleed, Shatter Shrapnel launches shards, and the Shatter Ball splits the ball.
    /// Returns false if the ball had no shatter left.
    /// </summary>
    /// <param name="destroyOnFinalUse">The Glass ball's last shatter uses the ball up. The combo balls' doesn't.</param>
    private bool Shatter(Rigidbody ball, bool destroyOnFinalUse)
    {
        if (!ball.TryGetComponent(out BallSkillEffects skills))
            return false;

        int left = ShattersLeft(skills);
        if (left <= 0)
            return false;

        skills.ShattersUsed++;

        Vector3 center = ball.position;
        float radius = glassShatterRadius * (1f + SkillTreeManager.Value(SkillEffect.BiggerPane));
        if (glassShatterBlast != null)
            glassShatterBlast.Play(center, radius);

        int bleedTicks = Mathf.RoundToInt(SkillTreeManager.Value(SkillEffect.ShardSlice));
        shatterTargets.Clear();
        foreach (Collider hit in Physics.OverlapSphere(center, radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            if (!SkillTarget.TryGet(hit, out SkillTarget target) || !shatterTargets.Add(target.Owner))
                continue;

            target.Hit(1f, 1f, true);
            if (bleedTicks > 0)
                StartCoroutine(Bleed(target, bleedTicks));
        }

        // The split comes first: its new balls need the room the shards would be in.
        if (SkillTreeManager.Has(SkillEffect.ShatterBall))
            Split(ball);

        int shards = Mathf.RoundToInt(SkillTreeManager.Value(SkillEffect.ShatterShrapnel));
        if (shards > 0)
            SpawnShrapnel(ball, shards);

        if (left == 1 && destroyOnFinalUse)
            Destroy(ball.gameObject);

        return true;
    }

    /// <summary>Shard Slice: a stream of small hits that can't crit.</summary>
    private IEnumerator Bleed(SkillTarget target, int ticks)
    {
        WaitForSeconds wait = new WaitForSeconds(bleedTickInterval);
        for (int i = 0; i < ticks; i++)
        {
            yield return wait;
            if (!target.IsValid)
                yield break;

            target.Hit(bleedTickFraction, bleedTickFraction, false);
        }
    }

    /// <summary>Duplicates a ball, once or more with Further Division. Returns false if it couldn't split.</summary>
    private bool Split(Rigidbody ball)
    {
        if (!ball.TryGetComponent(out BallSkillEffects skills) || SplitsLeft(skills) <= 0)
            return false;

        int room = maxBalls - GameObject.FindGameObjectsWithTag("Ball").Length;
        if (room <= 0)
            return false;

        // Counted before the copies are made: they start with the uses this ball has left.
        skills.SplitsUsed++;

        // Further Division's value is the number of extra balls. Without it a split adds one.
        int copies = Mathf.Max(1, Mathf.RoundToInt(SkillTreeManager.Value(SkillEffect.FurtherDivision)));
        if (!BallSplitter.TrySplit(ball, 0.1f, Mathf.Min(copies, room)))
        {
            skills.SplitsUsed--;
            return false;
        }

        PlaySplitSound();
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

    private bool ValidateDefaultBall()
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

        return true;
    }

    private bool ValidateBallTypes()
    {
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

    /// <summary>
    /// The ball a Glass or Split key press acts on: the ball rolling on the table with the most
    /// uses of that ability left, and the fastest of those. So the key goes round the balls
    /// rather than using one ball up first, and skips a ball that has none left.
    /// </summary>
    /// <param name="left">Uses that ball has left.</param>
    /// <param name="ballsWithUses">How many balls in play still have a use.</param>
    private Rigidbody FindTarget(BallType ability, out int left, out int ballsWithUses)
    {
        Rigidbody target = null;
        left = 0;
        ballsWithUses = 0;

        foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
        {
            if (!ball.TryGetComponent(out Rigidbody body) || body.isKinematic || !ball.TryGetComponent(out BallSkillEffects skills))
                continue;

            int uses = ability == BallType.Glass ? ShattersLeft(skills) : SplitsLeft(skills);
            if (uses <= 0)
                continue;

            ballsWithUses++;
            bool better = target == null || uses > left ||
                          (uses == left && body.linearVelocity.sqrMagnitude > target.linearVelocity.sqrMagnitude);
            if (better)
            {
                target = body;
                left = uses;
            }
        }

        return target;
    }

    /// <summary>The fastest ball rolling on the table, or null.</summary>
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

    /// <summary>Shatter Shrapnel: shards fly out evenly around the ball until they hit something.</summary>
    private void SpawnShrapnel(Rigidbody sourceBall, int count)
    {
        if (glassPiecesPrefab == null)
        {
            Debug.LogError("BallTypeManager requires a Glass Pieces prefab for Shatter Shrapnel.", this);
            return;
        }

        if (!glassPiecesPrefab.TryGetComponent(out BallPieceProjectile _))
        {
            Debug.LogError("The Glass Pieces prefab needs a Rigidbody and a BallPieceProjectile.", glassPiecesPrefab);
            return;
        }

        Collider sourceCollider = sourceBall.GetComponent<Collider>();
        float sourceRadius = sourceCollider != null
            ? Mathf.Max(sourceCollider.bounds.extents.x, sourceCollider.bounds.extents.z)
            : 0f;

        GameObject[] balls = GameObject.FindGameObjectsWithTag("Ball");
        float startAngle = UnityEngine.Random.Range(0f, 2f * Mathf.PI);
        for (int i = 0; i < count; i++)
        {
            float angle = startAngle + 2f * Mathf.PI * i / count;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 spawnPosition = sourceBall.position + direction * sourceRadius;
            GameObject piece = Instantiate(glassPiecesPrefab, spawnPosition, Quaternion.identity);

            Collider pieceCollider = piece.GetComponent<Collider>();
            float pieceRadius = pieceCollider != null
                ? Mathf.Max(pieceCollider.bounds.extents.x, pieceCollider.bounds.extents.z)
                : 0f;
            piece.transform.position = sourceBall.position + direction * (sourceRadius + pieceRadius + 0.1f);

            // Shards are after obstacles and enemies. They fly straight through the balls.
            if (pieceCollider != null)
            {
                foreach (GameObject other in balls)
                {
                    if (other.TryGetComponent(out Collider ballCollider))
                        Physics.IgnoreCollision(pieceCollider, ballCollider);
                }
            }

            Rigidbody pieceBody = piece.GetComponent<Rigidbody>(); // BallPieceProjectile requires one.
            pieceBody.linearVelocity = direction * glassPiecesLaunchSpeed;
            pieceBody.angularVelocity = Vector3.zero;
        }
    }
}
