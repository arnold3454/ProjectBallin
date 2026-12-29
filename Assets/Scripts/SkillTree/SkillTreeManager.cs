using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>What a skill-tree node does. Stored by number in the scene, so add new entries at the end.</summary>
public enum SkillEffect
{
    None,

    // Ball types (green). Their rank value is the ability's tuning: cooldown or uses per ball.
    BurstBall,
    GlassBall,
    SplitBall,

    // Combo ball types (blue). Each needs both of its ball types.
    DetonationBall,
    SplatBall,
    ShatterBall,

    // Basic upgrades (grey).
    NudgeStrength,
    NudgeStamina,
    ItemEffect,
    CritChance,
    CritDamage,

    // Burst branch power spikes.
    PotentialRecovery,
    KineticTransfer,
    Afterimage,

    // Glass branch power spikes.
    ShardSlice,
    BiggerPane,
    ShatterShrapnel,

    // Split branch power spikes.
    FurtherDivision,
    SelfScore,
    TimeToCombo,
}

/// <summary>The colour groups of the Tier 1 V2 board.</summary>
public enum SkillNodeKind
{
    Start,
    BallType,
    ComboBall,
    BasicUpgrade,
    MinorPowerSpike,
    MajorPowerSpike,
}

/// <summary>
/// Owns the between-round skill tree (Tier 1 V2): three ball types around the start, the combo
/// balls between them, and a branch of upgrades behind each ball type. Every node, line and
/// panel is an object under Canvas/SkillTree, wired here in the Inspector. Tokens come from XP
/// levels; the tree opens after a won round when there is a token to spend.
/// </summary>
public sealed class SkillTreeManager : MonoBehaviour
{
    [Serializable]
    private sealed class Node
    {
        [SerializeField] public string id;
        [SerializeField] public string title;
        [SerializeField, TextArea(2, 6)] public string description;
        [SerializeField] public SkillNodeKind kind;
        [SerializeField] public SkillEffect effect;
        [Tooltip("IDs of the nodes this one is connected to. Owning any one of them unlocks it.")]
        [SerializeField] public string[] prerequisites;
        [Tooltip("Combo balls need every prerequisite, not just one.")]
        [SerializeField] public bool requireAllPrerequisites;
        [Tooltip("Token cost of each rank, in order. The number of entries is the number of ranks.")]
        [SerializeField] public int[] rankCosts;
        [Tooltip("What each rank is worth. Percentages are stored as fractions (0.05 = 5%).")]
        [SerializeField] public float[] rankValues;
        [Tooltip("How a rank value reads in the details panel, e.g. \"{0:0.#} s cooldown\".")]
        [SerializeField] public string valueFormat;
        [Tooltip("Show the rank value times 100, for values stored as fractions.")]
        [SerializeField] public bool valueIsPercent;
        [SerializeField] public bool startNode;
        [SerializeField] public SkillTreeNodeView view;

        public int MaxRank => rankCosts != null ? rankCosts.Length : 0;
    }

    [Header("Tree UI")]
    [Tooltip("Pre-authored tree panel in the scene. Shown after a successful round, and whenever the player presses the open key.")]
    [SerializeField] private GameObject panelRoot;
    [Tooltip("Pre-authored button that closes the tree and goes back to the game or on to the win screen.")]
    [SerializeField] private Button continueButton;
    [Tooltip("Opens the tree during play, and closes it again. None turns the key off.")]
    [SerializeField] private Key openKey = Key.I;
    [SerializeField] private TextMeshProUGUI tokenText;
    [SerializeField] private string tokenFormat = "Skill tokens: {0}";
    [Tooltip("Panel beside the tree that describes the node under the pointer.")]
    [SerializeField] private SkillTreeDetailPanel detailPanel;

    [Header("Nodes")]
    [Tooltip("Create and position each node's UI in the scene, then assign its SkillTreeNodeView here.")]
    [SerializeField] private Node[] nodes = CreateDefaultNodes();

    [Header("Critical Hits")]
    [Tooltip("Score and damage multiplier of a critical hit before any Crit Damage nodes.")]
    [SerializeField, Min(1f)] private float baseCriticalMultiplier = 2f;

    private static readonly BallType[] NoBalls = Array.Empty<BallType>();

    private readonly Dictionary<string, int> nodeIndexById = new Dictionary<string, int>();
    private readonly List<BallType> ballUnlockOrder = new List<BallType>();
    private int[] ranks;
    private int tokensEarned;
    private int tokensSpent;
    private int lastObservedXpLevel;
    private bool xpLevelObserved;
    private bool subscribed;
    private int shownNode = -1;
    private float resumeTimeScale = 1f;
    private UnityEngine.Events.UnityAction continueHandler;

    /// <summary>Raised whenever the number of tokens left to spend may have changed.</summary>
    public static event Action TokensChanged;

    public static SkillTreeManager Instance { get; private set; }
    public bool IsOpen { get; private set; }
    public static bool IsSkillTreeOpen => Instance != null && Instance.IsOpen;
    public int AvailableTokens => Mathf.Max(0, tokensEarned - tokensSpent);
    public int TotalRanks { get; private set; }

    private bool IsSelectedSystem =>
        ProgressionManager.Instance != null && ProgressionManager.Instance.UseSkillTreeSystem;

    public static bool IsSkillTreeActive =>
        Instance != null && Instance.IsSelectedSystem;

    /// <summary>The current rank's value of every owned node with this effect, added up. 0 when none is owned.</summary>
    public static float Value(SkillEffect effect) =>
        IsSkillTreeActive ? Instance.GetEffectValue(effect) : 0f;

    /// <summary>True when a node with this effect has at least one rank.</summary>
    public static bool Has(SkillEffect effect) =>
        IsSkillTreeActive && Instance.HasEffect(effect);

    /// <summary>The ball types bought so far, oldest first. The ability keys follow this order.</summary>
    public static IReadOnlyList<BallType> BallUnlockOrder =>
        IsSkillTreeActive ? Instance.ballUnlockOrder : NoBalls;

    /// <summary>Score multiplier from Time to Combo stacks.</summary>
    public static float ScoreMultiplier =>
        IsSkillTreeActive ? ComboTracker.ScoreMultiplier : 1f;

    public static float ItemEffectMultiplier => 1f + Value(SkillEffect.ItemEffect);
    public static float NudgeStaminaMultiplier => 1f + Value(SkillEffect.NudgeStamina);
    public static float NudgeStrengthMultiplier => 1f + Value(SkillEffect.NudgeStrength);
    public static float CriticalChance => Mathf.Clamp01(Value(SkillEffect.CritChance));

    public static float CriticalMultiplier =>
        IsSkillTreeActive
            ? Instance.baseCriticalMultiplier * (1f + Value(SkillEffect.CritDamage))
            : 1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (nodes == null)
            nodes = Array.Empty<Node>();

        ranks = new int[nodes.Length];
        BuildNodeIndex();

        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null)
                continue;

            if (nodes[i].startNode)
                ranks[i] = 1;

            if (nodes[i].view != null)
            {
                int nodeIndex = i;
                nodes[i].view.Bind(() => Purchase(nodeIndex), () => ShowDetails(nodeIndex));
            }
        }

        if (panelRoot != null)
            panelRoot.SetActive(false);
        else
            Debug.LogWarning("SkillTreeManager has no tree panel assigned.", this);

        if (detailPanel == null)
            Debug.LogWarning("SkillTreeManager has no details panel assigned, so nodes can't show what they do.", this);

        if (continueButton != null)
        {
            continueHandler = Close;
            continueButton.onClick.AddListener(continueHandler);
        }

        RecountRanks();
        RefreshViews();
    }

    private void OnEnable()
    {
        TrySubscribeToXpLevels();
    }

    private void Start()
    {
        TrySubscribeToXpLevels();
    }

    private void OnDisable()
    {
        UnsubscribeFromXpLevels();
    }

    private void OnDestroy()
    {
        UnsubscribeFromXpLevels();

        if (continueButton != null && continueHandler != null)
            continueButton.onClick.RemoveListener(continueHandler);

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!IsSelectedSystem || openKey == Key.None || Keyboard.current == null)
            return;

        if (!Keyboard.current[openKey].wasPressedThisFrame)
            return;

        if (IsOpen)
            Close();
        else
            TryOpen();
    }

    /// <summary>Opens the tree when the player has earned tokens; returns false if there is nothing to show.</summary>
    public bool TryOpenForRound()
    {
        return AvailableTokens > 0 && TryOpen();
    }

    /// <summary>
    /// Opens the tree and pauses the game, with or without tokens to spend. Returns false while
    /// another screen has the game paused (pause menu, shop, win screen, game over).
    /// </summary>
    public bool TryOpen()
    {
        if (!IsSelectedSystem || IsOpen || Time.timeScale <= 0f)
            return false;

        if (panelRoot == null)
        {
            Debug.LogError("SkillTreeManager cannot open the skill tree without a panel assigned.", this);
            return false;
        }

        if (continueButton == null)
        {
            Debug.LogError("SkillTreeManager cannot open the skill tree without a Continue button assigned.", this);
            return false;
        }

        shownNode = -1;
        RefreshViews();
        IsOpen = true;
        panelRoot.SetActive(true);
        resumeTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        return true;
    }

    /// <summary>Closes the tree and returns control to the game or the round-win flow.</summary>
    public void Close()
    {
        if (!IsOpen)
            return;

        IsOpen = false;
        if (panelRoot != null)
            panelRoot.SetActive(false);

        if (GameTimer.Instance == null || !GameTimer.Instance.IsGameOver)
            Time.timeScale = resumeTimeScale;
    }

    /// <summary>Gives skill tokens outside the XP bar, e.g. as a reward. Also on the component's context menu for testing.</summary>
    public void AddTokens(int amount)
    {
        if (amount <= 0)
            return;

        tokensEarned += amount;
        RefreshViews();
    }

    [ContextMenu("Add 5 Skill Tokens")]
    private void AddFiveTokens()
    {
        AddTokens(5);
    }

    /// <summary>Buys the next rank of a node by ID, as a click on it would. Returns false if it can't be bought.</summary>
    public bool TryPurchase(string nodeId)
    {
        return nodeIndexById.TryGetValue(nodeId, out int index) && Purchase(index);
    }

    /// <summary>Ranks bought of the node with this ID. 0 for an unknown ID.</summary>
    public int GetRank(string nodeId)
    {
        return nodeIndexById.TryGetValue(nodeId, out int index) ? ranks[index] : 0;
    }

    public bool HasEffect(SkillEffect effect)
    {
        if (nodes == null || ranks == null)
            return false;

        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] != null && nodes[i].effect == effect && ranks[i] > 0)
                return true;
        }

        return false;
    }

    public static bool RollCritical(out float multiplier)
    {
        multiplier = CriticalMultiplier;
        float chance = CriticalChance;
        return chance > 0f && UnityEngine.Random.value < chance;
    }

    private void TrySubscribeToXpLevels()
    {
        if (subscribed || UpgradeManager.Instance == null)
            return;

        UpgradeManager manager = UpgradeManager.Instance;
        manager.XpLevelCompleted += OnXpLevelCompleted;
        subscribed = true;

        int currentLevel = manager.UpgradeLevel;
        if (!xpLevelObserved)
        {
            tokensEarned += currentLevel;
            xpLevelObserved = true;
        }
        else if (currentLevel > lastObservedXpLevel)
        {
            tokensEarned += currentLevel - lastObservedXpLevel;
        }

        lastObservedXpLevel = currentLevel;
        RefreshViews();
    }

    private void UnsubscribeFromXpLevels()
    {
        if (!subscribed)
            return;

        if (UpgradeManager.Instance != null)
            UpgradeManager.Instance.XpLevelCompleted -= OnXpLevelCompleted;
        subscribed = false;
    }

    private void OnXpLevelCompleted(int level)
    {
        if (level <= lastObservedXpLevel)
            return;

        tokensEarned += level - lastObservedXpLevel;
        lastObservedXpLevel = level;
        RefreshViews();
    }

    private void BuildNodeIndex()
    {
        nodeIndexById.Clear();

        for (int i = 0; i < nodes.Length; i++)
        {
            Node node = nodes[i];
            if (node == null || string.IsNullOrWhiteSpace(node.id))
            {
                Debug.LogError($"Skill tree node at index {i} has no ID.", this);
                continue;
            }

            node.prerequisites ??= Array.Empty<string>();
            node.rankCosts ??= Array.Empty<int>();
            node.rankValues ??= Array.Empty<float>();

            if (nodeIndexById.ContainsKey(node.id))
                Debug.LogError($"Skill tree contains duplicate node ID '{node.id}'.", this);
            else
                nodeIndexById.Add(node.id, i);

            if (!node.startNode && node.rankCosts.Length == 0)
                Debug.LogError($"Skill tree node '{node.id}' needs at least one rank cost.", this);
            else if (!node.startNode && node.rankValues.Length > 0 && node.rankValues.Length != node.rankCosts.Length)
                Debug.LogWarning($"Skill tree node '{node.id}' has different rank-cost and rank-value counts.", this);

            if (node.view == null)
                Debug.LogWarning($"Skill tree node '{node.id}' has no view assigned.", this);
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            Node node = nodes[i];
            if (node == null || node.startNode || node.prerequisites == null)
                continue;

            foreach (string prerequisite in node.prerequisites)
            {
                if (!nodeIndexById.ContainsKey(prerequisite))
                    Debug.LogError($"Skill tree node '{node.id}' references missing prerequisite '{prerequisite}'.", this);
            }
        }
    }

    private bool Purchase(int index)
    {
        if (!IsSelectedSystem || index < 0 || index >= nodes.Length || nodes[index] == null || !CanPurchase(index))
            return false;

        Node node = nodes[index];
        tokensSpent += Mathf.Max(0, node.rankCosts[ranks[index]]);
        ranks[index]++;

        // The first rank of a ball type gives it the next free ability key.
        if (ranks[index] == 1 && TryGetBallType(node.effect, out BallType ballType) && !ballUnlockOrder.Contains(ballType))
            ballUnlockOrder.Add(ballType);

        RecountRanks();
        shownNode = index;
        RefreshViews();

        if (NudgeController.Instance != null)
            NudgeController.Instance.RefreshUpgrades();
        if (BallTypeManager.Instance != null)
            BallTypeManager.Instance.RefreshSkillEffects();

        return true;
    }

    private static bool TryGetBallType(SkillEffect effect, out BallType ballType)
    {
        switch (effect)
        {
            case SkillEffect.BurstBall:
                ballType = BallType.Booster;
                return true;
            case SkillEffect.GlassBall:
                ballType = BallType.Glass;
                return true;
            case SkillEffect.SplitBall:
                ballType = BallType.Split;
                return true;
            default:
                ballType = BallType.Default;
                return false;
        }
    }

    private bool CanPurchase(int index)
    {
        Node node = nodes[index];
        if (node == null || node.startNode || ranks[index] >= node.MaxRank)
            return false;

        int nextCost = Mathf.Max(0, node.rankCosts[ranks[index]]);
        return AvailableTokens >= nextCost && IsUnlocked(node);
    }

    /// <summary>A node unlocks once a node it is connected to is owned. Combo balls need both of theirs.</summary>
    private bool IsUnlocked(Node node)
    {
        if (node.startNode)
            return true;

        if (node.prerequisites == null || node.prerequisites.Length == 0)
            return false;

        foreach (string prerequisite in node.prerequisites)
        {
            bool owned = nodeIndexById.TryGetValue(prerequisite, out int index) && ranks[index] > 0;
            if (owned && !node.requireAllPrerequisites)
                return true;
            if (!owned && node.requireAllPrerequisites)
                return false;
        }

        return node.requireAllPrerequisites;
    }

    private float GetEffectValue(SkillEffect effect)
    {
        float total = 0f;
        for (int i = 0; i < nodes.Length; i++)
        {
            Node node = nodes[i];
            if (node == null || node.effect != effect || ranks[i] <= 0 || node.rankValues == null || node.rankValues.Length == 0)
                continue;

            total += node.rankValues[Mathf.Min(ranks[i] - 1, node.rankValues.Length - 1)];
        }

        return total;
    }

    private void RecountRanks()
    {
        TotalRanks = 0;
        if (ranks == null)
            return;

        for (int i = 0; i < ranks.Length; i++)
        {
            if (nodes[i] != null && !nodes[i].startNode)
                TotalRanks += ranks[i];
        }
    }

    private void RefreshViews()
    {
        if (tokenText != null)
            tokenText.text = string.Format(tokenFormat, AvailableTokens);

        TokensChanged?.Invoke();

        if (nodes == null || ranks == null)
            return;

        for (int i = 0; i < nodes.Length; i++)
        {
            Node node = nodes[i];
            if (node == null || node.view == null)
                continue;

            // Single-rank nodes show they are owned with their frame alone.
            string rank = node.MaxRank > 1 ? $"{ranks[i]}/{node.MaxRank}" : string.Empty;
            node.view.SetState(node.title, rank, CanPurchase(i), IsUnlocked(node), ranks[i] > 0);
        }

        ShowDetails(shownNode);
    }

    private void ShowDetails(int index)
    {
        if (detailPanel == null)
            return;

        if (index < 0 || index >= nodes.Length || nodes[index] == null)
        {
            shownNode = -1;
            detailPanel.Clear();
            return;
        }

        shownNode = index;
        Node node = nodes[index];
        int rank = ranks[index];

        string rankLine = node.MaxRank > 1 ? $"Rank {rank}/{node.MaxRank}" : string.Empty;
        detailPanel.Show(node.title, KindLabel(node.kind), node.description, rankLine, BuildValueLine(node, rank), BuildStatusLine(node, index));
    }

    private static string KindLabel(SkillNodeKind kind)
    {
        switch (kind)
        {
            case SkillNodeKind.BallType: return "Ball Type";
            case SkillNodeKind.ComboBall: return "Combo Ball Type";
            case SkillNodeKind.BasicUpgrade: return "Basic Upgrade";
            case SkillNodeKind.MinorPowerSpike: return "Minor Power Spike";
            case SkillNodeKind.MajorPowerSpike: return "Major Power Spike";
            default: return string.Empty;
        }
    }

    private static string BuildValueLine(Node node, int rank)
    {
        if (node.rankValues == null || node.rankValues.Length == 0 || string.IsNullOrEmpty(node.valueFormat))
            return string.Empty;

        // Single-rank nodes say what they give in their title already.
        if (node.rankValues.Length == 1)
            return string.Empty;

        string current = rank > 0 ? FormatValue(node, node.rankValues[Mathf.Min(rank - 1, node.rankValues.Length - 1)]) : "-";
        string next = rank < node.rankValues.Length ? FormatValue(node, node.rankValues[rank]) : "Max";
        return $"Now: {current}\nNext: {next}";
    }

    private static string FormatValue(Node node, float value)
    {
        return string.Format(node.valueFormat, node.valueIsPercent ? value * 100f : value);
    }

    private string BuildStatusLine(Node node, int index)
    {
        if (node.startNode)
            return "Starting point";

        if (ranks[index] >= node.MaxRank)
            return TryGetAbilityKeyLine(node, out string maxedKey) ? $"Maxed\n{maxedKey}" : "Maxed";

        if (!IsUnlocked(node))
        {
            return node.requireAllPrerequisites
                ? $"Locked: needs {PrerequisiteTitles(node, " and ")}"
                : "Locked: buy a connected node first";
        }

        int cost = Mathf.Max(0, node.rankCosts[ranks[index]]);
        string status = cost == 1 ? "Cost: 1 token" : $"Cost: {cost} tokens";
        if (AvailableTokens < cost)
            status += " (not enough tokens)";

        return TryGetAbilityKeyLine(node, out string key) ? $"{status}\n{key}" : status;
    }

    /// <summary>Ball types say which number key their ability is on, or would take if bought now.</summary>
    private bool TryGetAbilityKeyLine(Node node, out string line)
    {
        line = string.Empty;
        if (!TryGetBallType(node.effect, out BallType ballType))
            return false;

        int slot = ballUnlockOrder.IndexOf(ballType);
        line = slot >= 0
            ? $"Ability key: {slot + 1}"
            : $"Ability key when bought now: {ballUnlockOrder.Count + 1}";
        return true;
    }

    private string PrerequisiteTitles(Node node, string separator)
    {
        List<string> titles = new List<string>();
        foreach (string prerequisite in node.prerequisites)
        {
            if (nodeIndexById.TryGetValue(prerequisite, out int index) && nodes[index] != null)
                titles.Add(nodes[index].title);
        }

        return string.Join(separator, titles);
    }

    // The Tier 1 V2 board. The scene's copy on the GameManager is what the game reads; this is
    // what a freshly added component starts with.
    private static Node[] CreateDefaultNodes()
    {
        int[] oneRank = { 1 };
        int[] threeRanks = { 1, 1, 1 };
        int[] fiveRanks = { 1, 1, 1, 1, 1 };

        return new[]
        {
            new Node
            {
                id = "start", title = "Start", description = "Every run starts here with the plain ball. Buy a ball type to give it an ability.",
                kind = SkillNodeKind.Start, startNode = true,
                prerequisites = Array.Empty<string>(), rankCosts = Array.Empty<int>(), rankValues = Array.Empty<float>(),
            },

            // Ball types.
            new Node
            {
                id = "burst", title = "Burst Ball", kind = SkillNodeKind.BallType, effect = SkillEffect.BurstBall,
                description = "A ball used to achieve high speed. Press its ability key to launch the ball in the direction indicated by the arrow. Upgrades shorten the cooldown.",
                prerequisites = new[] { "start" }, rankCosts = fiveRanks,
                rankValues = new[] { 7f, 6f, 5f, 4f, 3f }, valueFormat = "{0:0.#} second cooldown",
            },
            new Node
            {
                id = "glass", title = "Glass Ball", kind = SkillNodeKind.BallType, effect = SkillEffect.GlassBall,
                description = "A ball used to cause massive shatters. Press its ability key to shatter the ball, causing damage to all nearby obstacles and enemies. Shattering the ball for the final time will destroy the ball.",
                prerequisites = new[] { "start" }, rankCosts = fiveRanks,
                rankValues = new[] { 1f, 2f, 3f, 4f, 5f }, valueFormat = "{0:0} shatter(s) per ball",
            },
            new Node
            {
                id = "split", title = "Split Ball", kind = SkillNodeKind.BallType, effect = SkillEffect.SplitBall,
                description = "A ball capable of multiplying. Press its ability key to split one of the balls on the board in two. Each ball has the same attributes as the original.",
                prerequisites = new[] { "start" }, rankCosts = fiveRanks,
                rankValues = new[] { 1f, 2f, 3f, 4f, 5f }, valueFormat = "{0:0} split(s) per ball",
            },

            // Combo ball types.
            new Node
            {
                id = "detonation", title = "Detonation Ball", kind = SkillNodeKind.ComboBall, effect = SkillEffect.DetonationBall,
                description = "A combination of the Glass and Burst Ball. Press the Burst key to launch the ball in the direction indicated by the arrow. The ball shatters the moment it touches the next thing in its way: an obstacle, an enemy or a wall. The shatter uses and the Burst cooldown are linked to the Glass and Burst Ball upgrades. The ball is not destroyed by its final shatter.",
                prerequisites = new[] { "glass", "burst" }, requireAllPrerequisites = true, rankCosts = oneRank,
                rankValues = Array.Empty<float>(),
            },
            new Node
            {
                id = "splat", title = "Splat Ball", kind = SkillNodeKind.ComboBall, effect = SkillEffect.SplatBall,
                description = "A combination of the Burst and Split Ball. Press the Burst key to launch the ball in the direction indicated by the arrow. When the ball makes contact with an obstacle or enemy, it will split. The split uses and the Burst cooldown are linked to the Burst and Split Ball upgrades.",
                prerequisites = new[] { "burst", "split" }, requireAllPrerequisites = true, rankCosts = oneRank,
                rankValues = Array.Empty<float>(),
            },
            new Node
            {
                id = "shatter-ball", title = "Shatter Ball", kind = SkillNodeKind.ComboBall, effect = SkillEffect.ShatterBall,
                description = "A combination of the Split and Glass Ball. Press the Glass key to shatter the ball, dealing damage to all nearby enemies and obstacles. Upon shattering, the ball will split. The split and shatter uses are linked to the Glass and Split Ball upgrades. Balls are not destroyed by the final shatter, but will not shatter after it.",
                prerequisites = new[] { "split", "glass" }, requireAllPrerequisites = true, rankCosts = oneRank,
                rankValues = Array.Empty<float>(),
            },

            // Burst branch.
            Basic("burst-nudge-strength", "+5% Nudge Strength", "Increase Nudge strength by 5%.", SkillEffect.NudgeStrength, 0.05f, "burst", "potential-recovery"),
            new Node
            {
                id = "potential-recovery", title = "Potential Recovery", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.PotentialRecovery,
                description = "Using the Burst ability will recover some nudge stamina.",
                prerequisites = new[] { "burst-nudge-strength", "recovery-nudge-stamina" }, rankCosts = fiveRanks,
                rankValues = new[] { 0.10f, 0.15f, 0.20f, 0.30f, 0.50f }, valueFormat = "{0:0}% stamina recovered", valueIsPercent = true,
            },
            Basic("recovery-nudge-stamina", "+5% Nudge Stamina", "Increase Nudge stamina by 5%.", SkillEffect.NudgeStamina, 0.05f, "potential-recovery", "afterimage"),
            Basic("burst-nudge-stamina", "+5% Nudge Stamina", "Increase Nudge stamina by 5%.", SkillEffect.NudgeStamina, 0.05f, "burst", "kinetic-transfer"),
            new Node
            {
                id = "kinetic-transfer", title = "Kinetic Transfer", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.KineticTransfer,
                description = "Using Nudge will reduce the cooldown of the Burst ability.",
                prerequisites = new[] { "burst-nudge-stamina", "transfer-nudge-strength" }, rankCosts = fiveRanks,
                rankValues = new[] { 0.10f, 0.20f, 0.30f, 0.40f, 0.50f }, valueFormat = "{0:0}% off the Burst cooldown", valueIsPercent = true,
            },
            Basic("transfer-nudge-strength", "+5% Nudge Strength", "Increase Nudge strength by 5%.", SkillEffect.NudgeStrength, 0.05f, "kinetic-transfer", "afterimage"),
            new Node
            {
                id = "afterimage", title = "Afterimage", kind = SkillNodeKind.MajorPowerSpike, effect = SkillEffect.Afterimage,
                description = "The ball gains an afterimage. This afterimage will follow the ball and will strike whatever the ball strikes again to deal additional damage and score.",
                prerequisites = new[] { "recovery-nudge-stamina", "transfer-nudge-strength" }, rankCosts = fiveRanks,
                rankValues = new[] { 0.10f, 0.15f, 0.20f, 0.35f, 0.50f }, valueFormat = "{0:0}% of the hit, again", valueIsPercent = true,
            },

            // Glass branch.
            Basic("glass-crit-rate", "+5% Crit Rate", "Increase critical hit rate by 5%.", SkillEffect.CritChance, 0.05f, "glass", "shard-slice"),
            new Node
            {
                id = "shard-slice", title = "Shard Slice", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.ShardSlice,
                description = "Upon shattering the ball, all obstacles and enemies hit will have a bleed effect applied to them. During its duration, a continuous stream of score will be earned. This effect can not crit. Each tic is 5% of the ball's hit on that obstacle or enemy.",
                prerequisites = new[] { "glass-crit-rate", "slice-crit-damage" }, rankCosts = fiveRanks,
                rankValues = new[] { 5f, 6f, 7f, 9f, 12f }, valueFormat = "{0:0} tics of damage",
            },
            Basic("slice-crit-damage", "+5% Crit Damage", "Increase Crit damage by 5%.", SkillEffect.CritDamage, 0.05f, "shard-slice", "shatter-shrapnel"),
            Basic("glass-crit-damage", "+5% Crit Damage", "Increase Crit damage by 5%.", SkillEffect.CritDamage, 0.05f, "glass", "bigger-pane"),
            new Node
            {
                id = "bigger-pane", title = "Bigger Pane", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.BiggerPane,
                description = "Upon shattering the ball, it will shatter into a bigger radius.",
                prerequisites = new[] { "glass-crit-damage", "pane-crit-rate" }, rankCosts = fiveRanks,
                rankValues = new[] { 0.10f, 0.15f, 0.20f, 0.30f, 0.45f }, valueFormat = "{0:0}% larger", valueIsPercent = true,
            },
            Basic("pane-crit-rate", "+5% Crit Rate", "Increase critical hit rate by 5%.", SkillEffect.CritChance, 0.05f, "bigger-pane", "shatter-shrapnel"),
            new Node
            {
                id = "shatter-shrapnel", title = "Shatter Shrapnel", kind = SkillNodeKind.MajorPowerSpike, effect = SkillEffect.ShatterShrapnel,
                description = "Upon shattering the ball, shards of glass will launch out, flying off until they impact something. Upon hitting an obstacle or enemy, 25% of the score for hitting that obstacle or enemy will be earned.",
                prerequisites = new[] { "slice-crit-damage", "pane-crit-rate" }, rankCosts = fiveRanks,
                rankValues = new[] { 3f, 4f, 5f, 7f, 9f }, valueFormat = "{0:0} shards",
            },

            // Split branch.
            Basic("split-item-effect", "+10% Item Effect", "Increase the effectiveness of items by 10%.", SkillEffect.ItemEffect, 0.10f, "split", "further-division"),
            new Node
            {
                id = "further-division", title = "Further Division", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.FurtherDivision,
                description = "The split ball can now split into more than 1 additional ball.",
                prerequisites = new[] { "split-item-effect", "division-nudge-stamina" }, rankCosts = threeRanks,
                rankValues = new[] { 2f, 3f, 4f }, valueFormat = "{0:0} additional balls",
            },
            Basic("division-nudge-stamina", "+10% Nudge Stamina", "Increase nudge stamina by 10%.", SkillEffect.NudgeStamina, 0.10f, "further-division", "time-to-combo"),
            Basic("split-nudge-stamina", "+10% Nudge Stamina", "Increase nudge stamina by 10%.", SkillEffect.NudgeStamina, 0.10f, "split", "self-score"),
            new Node
            {
                id = "self-score", title = "Self Score", kind = SkillNodeKind.MinorPowerSpike, effect = SkillEffect.SelfScore,
                description = "The balls can now score when they collide with each other.",
                prerequisites = new[] { "split-nudge-stamina", "score-item-effect" }, rankCosts = fiveRanks,
                // The board's 100/125/150/200/300 counts a bumper hit as 100 points; a bumper hit scores 1 in the game.
                rankValues = new[] { 1f, 1.25f, 1.5f, 2f, 3f }, valueFormat = "{0:0.##} score per collision",
            },
            Basic("score-item-effect", "+10% Item Effect", "Increase the effectiveness of items by 10%.", SkillEffect.ItemEffect, 0.10f, "self-score", "time-to-combo"),
            new Node
            {
                id = "time-to-combo", title = "Time to Combo!", kind = SkillNodeKind.MajorPowerSpike, effect = SkillEffect.TimeToCombo,
                description = "Upon hitting 3 obstacles or enemies within 5 seconds, a combo will be applied. Achieving this buff will increase score earned. This buff can stack up to five times. Each one lasts 5 seconds, and will decay individually.",
                prerequisites = new[] { "division-nudge-stamina", "score-item-effect" }, rankCosts = fiveRanks,
                rankValues = new[] { 0.05f, 0.06f, 0.07f, 0.08f, 0.10f }, valueFormat = "{0:0}% score per stack", valueIsPercent = true,
            },
        };
    }

    private static Node Basic(string id, string title, string description, SkillEffect effect, float value, params string[] connectedTo)
    {
        return new Node
        {
            id = id, title = title, description = description, kind = SkillNodeKind.BasicUpgrade, effect = effect,
            prerequisites = connectedTo, rankCosts = new[] { 1 },
            rankValues = new[] { value }, valueFormat = "+{0:0}%", valueIsPercent = true,
        };
    }
}
