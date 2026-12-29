using UnityEngine;

[RequireComponent(typeof(BallHitboxTrigger))]
public class Bouncer : MonoBehaviour
{
    [Header("Bounce Settings")]
    [SerializeField] private float accelerationForce = 2f;

    /// <summary>Points a ball scores for hitting a bumper.</summary>
    private const int HitScore = 1;

    private BallHitboxTrigger hitboxTrigger;

    private void Awake()
    {
        hitboxTrigger = GetComponent<BallHitboxTrigger>();
    }

    private void OnEnable()
    {
        if (hitboxTrigger == null)
            hitboxTrigger = GetComponent<BallHitboxTrigger>();

        hitboxTrigger.BallHit += BounceBall;
    }

    private void OnDisable()
    {
        if (hitboxTrigger != null)
            hitboxTrigger.BallHit -= BounceBall;
    }

    /// <summary>
    /// A ball skill (shatter, bleed, afterimage, shard) hit the bumper. It scores a fraction of
    /// a ball hit and nothing bounces.
    /// </summary>
    public void RegisterSkillHit(float scoreFraction, bool canCrit)
    {
        if (scoreFraction > 0f && ScoreManager.Instance != null)
            ScoreManager.Instance.AddFractionalScore(HitScore * scoreFraction, canCrit);
    }

    private void BounceBall(Collider ballCollider)
    {
        Rigidbody ballBody = ballCollider.attachedRigidbody;
        if (ballBody == null)
            return;

        ScoreManager.Instance.AddScore(HitScore);

        Collider bouncerCollider = GetComponent<Collider>();
        Vector3 bouncerCenter = bouncerCollider != null
            ? bouncerCollider.bounds.center
            : transform.position;
        Vector3 awayDirection = Vector3.ProjectOnPlane(
            ballCollider.bounds.center - bouncerCenter,
            Vector3.up);

        if (awayDirection.sqrMagnitude < 0.0001f)
        {
            awayDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (awayDirection.sqrMagnitude < 0.0001f)
                awayDirection = Vector3.right;
        }

        awayDirection.Normalize();
        Vector3 velocity = ballBody.linearVelocity;
        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
        float currentSpeed = horizontalVelocity.magnitude;
        float verticalVelocity = Mathf.Min(velocity.y, 0f);

        ballBody.linearVelocity = awayDirection * currentSpeed + Vector3.up * verticalVelocity;
        float speedMultiplier = UpgradeManager.Instance != null ? UpgradeManager.Instance.BallSpeedMultiplier : 1f;
        speedMultiplier *= BallTypeManager.SpeedMultiplier;
        ballBody.AddForce(awayDirection * accelerationForce * speedMultiplier, ForceMode.Impulse);
    }
}