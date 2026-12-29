using UnityEngine;

/// <summary>
/// A ball's own share of the ball abilities and skill-tree nodes. It counts the shatters and
/// splits this ball has used, so every ball on the table gets its own. Hits on obstacles and
/// enemies count towards Time to Combo, are struck again by the Afterimage, and set off a Burst
/// that the Detonation or Splat Ball armed. An armed Detonation Ball shatters on the very next
/// thing it touches, walls and flippers included. Balls that bump into each other score with
/// Self Score.
/// Sits on the Ball prefab.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BallSkillEffects : MonoBehaviour
{
    // A bumper reports a hit through both its trigger and its solid collider. Count it once.
    private const float RepeatHitDelay = 0.1f;

    // A contact whose normal points this much up or down is the table under the ball, not
    // something the ball ran into.
    private const float FloorNormalY = 0.6f;

    // Where the ring sits while armed without a fuse: 0 is tight on the ball, 1 is its full size.
    private const float ArmedRingSize = 0.3f;

    [Tooltip("The afterimage on this ball. It strikes again whatever the ball hits.")]
    [SerializeField] private BallAfterimage afterimage;
    [Tooltip("The ring under this ball that counts down to a Detonation Ball's shatter.")]
    [SerializeField] private DetonationCountdownRing detonationRing;

    private Rigidbody body;
    private Collider ballCollider;
    private bool armed;
    private bool detonates;
    private float fuseDuration;
    private float fuseEnd;
    private Object lastTarget;
    private float lastTargetTime = float.NegativeInfinity;

    /// <summary>Shatters this ball has used.</summary>
    public int ShattersUsed { get; set; }

    /// <summary>Splits this ball has used.</summary>
    public int SplitsUsed { get; set; }

    /// <summary>True while a Burst has this ball set to shatter on the next thing it touches.</summary>
    public bool IsDetonating => armed && detonates;

    /// <summary>True when the armed ball also goes off by itself after a while. Off by default: only a hit sets it off.</summary>
    public bool HasFuse => fuseDuration > 0f;

    /// <summary>Seconds until an armed ball goes off by itself.</summary>
    public float FuseRemaining => Mathf.Max(0f, fuseEnd - Time.time);

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        ballCollider = GetComponent<Collider>();
    }

    /// <summary>A ball made by a split starts with the uses its original had left, not a fresh set.</summary>
    public void InheritUses(BallSkillEffects original)
    {
        ShattersUsed = original.ShattersUsed;
        SplitsUsed = original.SplitsUsed;
    }

    /// <summary>Called when a Burst fires this ball: its next hit sets off the combo balls.</summary>
    /// <param name="willDetonate">The Detonation Ball is owned and this ball has a shatter left.</param>
    /// <param name="fuseSeconds">Seconds until a detonating ball shatters by itself. 0 for only on a hit.</param>
    public void Arm(bool willDetonate, float fuseSeconds)
    {
        armed = true;
        detonates = willDetonate;
        fuseDuration = willDetonate ? Mathf.Max(0f, fuseSeconds) : 0f;
        fuseEnd = Time.time + fuseDuration;
    }

    private void Update()
    {
        if (!IsDetonating)
            return;

        // The shatter it was armed for is gone, e.g. the Glass key spent it first.
        if (BallTypeManager.ShattersLeft(this) <= 0)
        {
            detonates = false;
            return;
        }

        if (HasFuse && Time.time >= fuseEnd)
            SetOff();
    }

    private void LateUpdate()
    {
        if (detonationRing == null)
            return;

        if (!IsDetonating)
        {
            detonationRing.Hide();
            return;
        }

        float radius = ballCollider != null ? ballCollider.bounds.extents.x : 0.5f * transform.lossyScale.x;
        // With no fuse there is nothing to count down: the ring sits close in and flashes fast.
        detonationRing.Show(transform.position, radius, HasFuse ? FuseRemaining / fuseDuration : ArmedRingSize);
    }

    private void OnDisable()
    {
        if (detonationRing != null)
            detonationRing.Hide();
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

        // A Detonation Ball shatters right where it lands its next hit, whatever that is. An
        // obstacle or enemy has already set it off above.
        if (IsDetonating && IsSideHit(collision))
            SetOff();
    }

    /// <summary>True when the ball ran into something, rather than touching down on the table.</summary>
    private static bool IsSideHit(Collision collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            if (Mathf.Abs(collision.GetContact(i).normal.y) < FloorNormalY)
                return true;
        }

        return false;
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
            SetOff();
    }

    /// <summary>The armed Burst goes off: the Detonation Ball shatters this ball, the Splat Ball splits it.</summary>
    private void SetOff()
    {
        armed = false;
        detonates = false;

        if (BallTypeManager.Instance != null)
            BallTypeManager.Instance.TriggerArmedContact(body);
    }

    /// <summary>Self Score: both balls get this callback, so each scores half of the points.</summary>
    private static void ScoreBallCollision()
    {
        float points = SkillTreeManager.Value(SkillEffect.SelfScore);
        if (points > 0f && ScoreManager.Instance != null)
            ScoreManager.Instance.AddFractionalScore(points * 0.5f, true);
    }
}
