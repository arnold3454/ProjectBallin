using UnityEngine;

/// <summary>
/// What a ball does on contact because of skill-tree nodes. Hits on obstacles and enemies
/// count towards Time to Combo, are struck again by the Afterimage, and set off a Burst that
/// the Detonation or Splat Ball armed. Balls that bump into each other score with Self Score.
/// Sits on the Ball prefab.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BallSkillEffects : MonoBehaviour
{
    // A bumper reports a hit through both its trigger and its solid collider. Count it once.
    private const float RepeatHitDelay = 0.1f;

    [Tooltip("The afterimage on this ball. It strikes again whatever the ball hits.")]
    [SerializeField] private BallAfterimage afterimage;

    private Rigidbody body;
    private bool armed;
    private Object lastTarget;
    private float lastTargetTime = float.NegativeInfinity;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    /// <summary>Called when a Burst fires this ball: its next hit sets off the combo balls.</summary>
    public void Arm()
    {
        armed = true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        Rigidbody other = collision.rigidbody;
        if (other != null && other.TryGetComponent(out BallSkillEffects _))
        {
            ScoreBallCollision();
            return;
        }

        HandleContact(collision.collider, false);
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleContact(other, true);
    }

    private void HandleContact(Collider target, bool viaTrigger)
    {
        if (!SkillTarget.TryGet(target, out SkillTarget skillTarget))
            return;

        // Enemies and the boss take their hits from collisions; only bumpers use a trigger.
        if (viaTrigger && !skillTarget.IsBumper)
            return;

        if (skillTarget.Owner == lastTarget && Time.time - lastTargetTime < RepeatHitDelay)
            return;

        lastTarget = skillTarget.Owner;
        lastTargetTime = Time.time;

        ComboTracker.RegisterHit();

        if (afterimage != null)
            afterimage.QueueStrike(skillTarget);

        if (armed)
        {
            armed = false;
            if (BallTypeManager.Instance != null)
                BallTypeManager.Instance.TriggerArmedContact(body);
        }
    }

    /// <summary>Self Score: both balls get this callback, so each scores half of the points.</summary>
    private static void ScoreBallCollision()
    {
        float points = SkillTreeManager.Value(SkillEffect.SelfScore);
        if (points > 0f && ScoreManager.Instance != null)
            ScoreManager.Instance.AddFractionalScore(points * 0.5f, true);
    }
}
