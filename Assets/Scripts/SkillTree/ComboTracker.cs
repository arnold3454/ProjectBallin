using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Time to Combo! (skill tree): hitting three obstacles or enemies within five seconds adds a
/// combo stack. Every stack raises the score earned, lasts five seconds and runs out on its own.
/// Lives on the GameManager; the combo label it writes sits under the Canvas.
/// </summary>
public sealed class ComboTracker : MonoBehaviour
{
    public static ComboTracker Instance { get; private set; }

    [Tooltip("Label under the Canvas that shows the stacks. Hidden while there are none.")]
    [SerializeField] private TextMeshProUGUI comboLabel;
    [Tooltip("{0} is the number of stacks, {1} the total score bonus in percent.")]
    [SerializeField] private string labelFormat = "COMBO x{0}  +{1:0}% score";
    [SerializeField, Min(1)] private int hitsPerStack = 3;
    [Tooltip("Seconds the hits have to land within.")]
    [SerializeField, Min(0.1f)] private float hitWindow = 5f;
    [Tooltip("Seconds each stack lasts.")]
    [SerializeField, Min(0.1f)] private float stackDuration = 5f;
    [SerializeField, Min(1)] private int maxStacks = 5;

    private readonly List<float> hitTimes = new List<float>();
    private readonly List<float> stackEndTimes = new List<float>();
    private int shownStacks = -1;
    private float shownBonus = -1f;

    public int Stacks => stackEndTimes.Count;

    /// <summary>Multiplier on score earned: 1 plus the Time to Combo percentage for every stack.</summary>
    public static float ScoreMultiplier =>
        Instance != null ? 1f + Instance.Stacks * SkillTreeManager.Value(SkillEffect.TimeToCombo) : 1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("More than one ComboTracker in the scene. Only the first is used.", this);
            enabled = false;
            return;
        }

        Instance = this;

        if (comboLabel == null)
            Debug.LogWarning("ComboTracker has no combo label assigned (under the Canvas), so combo stacks aren't shown.", this);
        else
            comboLabel.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    /// <summary>Counts a ball's hit on an obstacle or enemy towards the next stack.</summary>
    public static void RegisterHit()
    {
        if (Instance != null && SkillTreeManager.Has(SkillEffect.TimeToCombo))
            Instance.AddHit();
    }

    private void AddHit()
    {
        float now = Time.time;
        hitTimes.RemoveAll(time => now - time > hitWindow);
        hitTimes.Add(now);

        if (hitTimes.Count < hitsPerStack)
            return;

        hitTimes.Clear();

        // At the cap a new combo replaces the stack closest to running out.
        if (stackEndTimes.Count >= maxStacks)
            stackEndTimes.RemoveAt(0);

        stackEndTimes.Add(now + stackDuration);
    }

    private void Update()
    {
        float now = Time.time;
        stackEndTimes.RemoveAll(endTime => endTime <= now);
        RefreshLabel();
    }

    private void RefreshLabel()
    {
        if (comboLabel == null)
            return;

        int stacks = Stacks;
        float bonus = stacks * SkillTreeManager.Value(SkillEffect.TimeToCombo) * 100f;
        if (stacks == shownStacks && Mathf.Approximately(bonus, shownBonus))
            return;

        shownStacks = stacks;
        shownBonus = bonus;
        comboLabel.gameObject.SetActive(stacks > 0);
        if (stacks > 0)
            comboLabel.text = string.Format(labelFormat, stacks, bonus);
    }
}
