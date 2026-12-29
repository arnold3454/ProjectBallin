using System;
using UnityEngine;

/// <summary>
/// An enemy that patrols back and forth along a line near the top of the table.
/// Every ball hit scores points and wears it down; the hit that kills it scores a bonus.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Enemy : MonoBehaviour
{
    [Header("Patrol")]
    [SerializeField] private float speed = 6f;

    [Header("Health")]
    [SerializeField, Min(1)] private int maxHealth = 5;

    [Header("Scoring")]
    [SerializeField] private int hitPoints = 3;
    [SerializeField] private int killPoints = 10;

    [Header("Visuals")]
    [SerializeField] private Renderer visualRenderer;
    [SerializeField] private Color healthyColor = new Color(0.85f, 0.15f, 0.15f);
    [SerializeField] private Color damagedColor = new Color(0.35f, 0.05f, 0.05f);
    [SerializeField] private Color flashColor = Color.white;
    [SerializeField] private float flashTime = 0.1f;

    [Header("Audio")]
    [Tooltip("Sound played when the enemy dies.")]
    [SerializeField] private AudioClip deathClip;
    [SerializeField, Range(0f, 1f)] private float deathVolume = 0.8f;
    [Tooltip("Random pitch variation so repeated kills don't sound identical. 0 for none.")]
    [SerializeField, Range(0f, 0.3f)] private float deathPitchVariance = 0.05f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Rigidbody body;
    private MaterialPropertyBlock colorBlock;
    private Vector3 leftPoint;
    private Vector3 rightPoint;
    private int direction = 1;
    private float health;
    private float flashTimer;

    /// <summary>Raised once when the enemy's health reaches zero, just before it is destroyed.</summary>
    public event Action<Enemy> Died;

    public int Health => Mathf.CeilToInt(health);
    public int MaxHealth => maxHealth;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        if (visualRenderer == null)
            visualRenderer = GetComponentInChildren<Renderer>();

        // Tougher as the run goes on: more health per upgrade taken and per boss beaten.
        maxHealth = ProgressionManager.ScaleEnemyHealth(maxHealth);
        health = maxHealth;
        leftPoint = rightPoint = transform.position;
        ApplyColor(healthyColor);
    }

    /// <summary>Sets the patrol line and starts the enemy at the left end heading right.</summary>
    public void SetPatrol(Vector3 left, Vector3 right)
    {
        leftPoint = left;
        rightPoint = right;
        direction = 1;
        transform.position = left;
    }

    private void Update()
    {
        if (flashTimer <= 0f)
            return;

        flashTimer -= Time.deltaTime;
        if (flashTimer <= 0f)
            ApplyColor(Color.Lerp(damagedColor, healthyColor, health / maxHealth));
    }

    private void FixedUpdate()
    {
        if (GameTimer.Instance != null && GameTimer.Instance.IsGameOver)
            return;

        Vector3 target = direction > 0 ? rightPoint : leftPoint;
        Vector3 next = Vector3.MoveTowards(body.position, target, speed * Time.fixedDeltaTime);
        body.MovePosition(next);

        if ((next - target).sqrMagnitude < 0.0001f)
            direction = -direction;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (health <= 0 || !collision.collider.CompareTag("Ball"))
            return;

        bool hasTreeCritical = SkillTreeManager.CriticalChance > 0f;
        bool critical = SkillTreeManager.RollCritical(out float criticalMultiplier);
        float damage = UpgradeManager.CurrentDamageMultiplier * (critical ? criticalMultiplier : 1f);
        ApplyDamage(damage, hitPoints, critical, hasTreeCritical);
        OnBallHit(collision);
    }

    /// <summary>
    /// A hit from a ball skill (shatter, bleed, afterimage, shard) worth a fraction of a ball
    /// hit: 1 is a full hit's damage or hit score. The fractions of score add up between hits.
    /// </summary>
    public void ApplySkillHit(float damageFraction, float scoreFraction, bool canCrit)
    {
        if (health <= 0f)
            return;

        if (scoreFraction > 0f && ScoreManager.Instance != null)
            ScoreManager.Instance.AddFractionalScore(hitPoints * scoreFraction, canCrit);

        if (damageFraction > 0f)
            ApplyDamage(damageFraction * UpgradeManager.CurrentDamageMultiplier, 0, false, false);
    }

    /// <summary>Called on every ball hit, after the damage and score. Variants add their effect here.</summary>
    protected virtual void OnBallHit(Collision collision) { }

    private void ApplyDamage(float amount, int hitScore, bool critical, bool forceCriticalScore)
    {
        if (health <= 0f || amount <= 0f)
            return;

        health = Mathf.Max(0f, health - amount);

        if (hitScore > 0)
            AddScore(hitScore, forceCriticalScore ? critical : (bool?)null);

        if (health > 0f)
        {
            flashTimer = flashTime;
            ApplyColor(flashColor);
            return;
        }

        AddScore(killPoints, forceCriticalScore ? critical : (bool?)null);
        PlayDeathSound();
        Died?.Invoke(this);
        Destroy(gameObject);
    }

    private static void AddScore(int amount, bool? forceCritical)
    {
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.AddScore(amount, forceCritical);
    }
    private void PlayDeathSound()
    {
        if (deathClip == null)
            return;

        // Play from a temporary object so the sound isn't cut off when the enemy is destroyed.
        GameObject soundObject = new GameObject("EnemyDeathSound");
        soundObject.transform.position = transform.position;

        AudioSource source = soundObject.AddComponent<AudioSource>();
        source.clip = deathClip;
        source.volume = deathVolume;
        source.pitch = 1f + UnityEngine.Random.Range(-deathPitchVariance, deathPitchVariance);
        source.spatialBlend = 0f; // 2D, so volume doesn't depend on camera distance
        source.Play();

        Destroy(soundObject, deathClip.length / Mathf.Max(0.1f, source.pitch) + 0.1f);
    }

    private void ApplyColor(Color color)
    {
        if (visualRenderer == null)
            return;

        colorBlock ??= new MaterialPropertyBlock();
        visualRenderer.GetPropertyBlock(colorBlock);
        colorBlock.SetColor(BaseColorId, color);
        colorBlock.SetColor(ColorId, color);
        visualRenderer.SetPropertyBlock(colorBlock);
    }
}