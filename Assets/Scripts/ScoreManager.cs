using System;
using UnityEngine;
using TMPro;

public class ScoreManager : MonoBehaviour
{
public static ScoreManager Instance
    {
get; private set;
    }
public int CurrentScore { 
get; private set; 
    }
    [SerializeField] private TextMeshProUGUI scoreText;

/// <summary>Every point ever scored this run. Unlike CurrentScore it never goes down when score is spent in the shop.</summary>
public int TotalEarned { get; private set; }

    /// <summary>Raised with the new total after every change to the score.</summary>
    public event Action<int> ScoreChanged;

    /// <summary>Raised with the points a critical hit just scored.</summary>
    public event Action<int> CritScored;

    [Header("Audio")]
    [Tooltip("Played whenever score is added.")]
    [SerializeField] private AudioClip scoreClip;
    [SerializeField, Range(0f, 1f)] private float scoreVolume = 1f;

private AudioSource audioSource;
private float scoreRemainder;
private float skillScoreRemainder;

private void Awake()
    {
Instance = this;
UpdateScoreUI();

audioSource = GetComponent<AudioSource>();
if (audioSource == null)
    {
audioSource = gameObject.AddComponent<AudioSource>();
    }
audioSource.playOnAwake = false;
audioSource.spatialBlend = 0f;
    }

public void AddScore(int amount)
{
AddScore(amount, null);
}

/// <summary>Adds score with a known critical result, or lets the upgrade systems roll one.</summary>
public void AddScore(int amount, bool? forceCritical)
    {
bool crit = false;
if (UpgradeManager.Instance != null)
    amount = UpgradeManager.Instance.ModifyPoints(amount, out crit, forceCritical);
else if (amount > 0)
{
    bool critical = forceCritical ?? SkillTreeManager.RollCritical(out _);
    amount = Mathf.RoundToInt(amount * SkillTreeManager.ScoreMultiplier);
    if (critical)
    {
        amount = Mathf.RoundToInt(amount * SkillTreeManager.CriticalMultiplier);
        crit = true;
    }
}

// The ball type's base multiplier. Fractions carry over to the next score so a below-1x
// ball still earns points (0.5x scores a point every second hit).
if (amount > 0)
{
    float value = amount * BallTypeManager.PointsMultiplier + scoreRemainder;
    amount = Mathf.FloorToInt(value);
    scoreRemainder = value - amount;
}

CurrentScore += amount;
if (amount > 0)
TotalEarned += amount;
Debug.Log(crit ? $"CRIT! +{amount} Score: {CurrentScore}" : $"Score: {CurrentScore}");

UpdateScoreUI();
// Don't ding until a whole point lands.
if (amount > 0)
PlayScoreSFX();
ScoreChanged?.Invoke(CurrentScore);
if (crit)
CritScored?.Invoke(amount);
    }

/// <summary>
/// Adds score from a skill effect that is worth less than a whole point at a time (a bleed tic,
/// a shard, half of a ball-on-ball hit). The fraction left over carries to the next one.
/// </summary>
public void AddFractionalScore(float amount, bool canCrit)
{
if (amount <= 0f)
return;

skillScoreRemainder += amount;
int whole = Mathf.FloorToInt(skillScoreRemainder);
if (whole <= 0)
return;

skillScoreRemainder -= whole;
AddScore(whole, canCrit ? (bool?)null : false);
}

/// <summary>
/// Takes points off the score, e.g. for a shop purchase. Returns false and changes nothing
/// if the player can't cover it. Levelling reads TotalEarned, so spending doesn't cost XP.
/// </summary>
public bool TrySpendScore(int amount)
    {
if (amount < 0 || amount > CurrentScore)
return false;

CurrentScore -= amount;
Debug.Log($"Spent {amount}. Score: {CurrentScore}");
UpdateScoreUI();
ScoreChanged?.Invoke(CurrentScore);
return true;
    }

private void PlayScoreSFX()
    {
if (scoreClip == null || audioSource == null)
return;

audioSource.PlayOneShot(scoreClip, scoreVolume);
    }

private void UpdateScoreUI()
    {
if (scoreText != null)
        {
scoreText.text = "Score: " + CurrentScore;
        }
    }
}