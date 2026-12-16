using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Default is the bouncy ball every run starts with. The other three are the start-screen
/// choices, and each adds an ability on top of the bouncy ball. The numbers are stored in
/// the ball type assets, so don't renumber them (1 was the old Bouncy choice).
/// </summary>
public enum BallType
{
    Default = 0,
    Split = 2,
    Glass = 3,
    Booster = 4,
}

/// <summary>
/// Everything that makes one ball type different from the others. The start screen
/// writes its text from these numbers so the descriptions can't drift out of sync.
/// The chosen type's multipliers stack on top of the default (bouncy) ball's.
/// </summary>
[CreateAssetMenu(fileName = "BallTypeInfo", menuName = "Ball Types/Ball Type")]
public class BallTypeInfo : ScriptableObject
{
    /// <summary>Key that uses the chosen ball's ability: split, shatter or boost.</summary>
    public const Key AbilityKey = Key.E;

    [SerializeField] private BallType type;
    [SerializeField] private string displayName;
    [SerializeField, TextArea(2, 5)] private string flavor;
    [SerializeField] private Color color = Color.white;

    /// <summary>Base multiplier on every point scored, before any upgrades.</summary>
    [SerializeField, Min(0f)] private float pointsMultiplier = 1f;
    [SerializeField, Min(0f)] private float weightMultiplier = 1f;
    [SerializeField, Min(0f)] private float speedMultiplier = 1f;

    /// <summary>Physics bounciness (0-1) the ball gets. Negative keeps the default ball's bounciness.</summary>
    [SerializeField, Range(-1f, 1f)] private float bounciness = -1f;

    public BallType Type => type;
    public string Name => displayName;
    public string Flavor => flavor;
    public Color Color => color;
    public float PointsMultiplier => pointsMultiplier;
    public float WeightMultiplier => weightMultiplier;
    public float SpeedMultiplier => speedMultiplier;
    public float Bounciness => bounciness;

    public string PointsText => "Base points: " + PointsMultiplier.ToString("0.##") + "x";
}
