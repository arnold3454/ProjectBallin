using UnityEngine;

/// <summary>
/// A shard of glass from Shatter Shrapnel (skill tree). It flies off until it hits something
/// and breaks there. Hitting an obstacle or enemy earns a share of the score a ball would
/// earn for that hit.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BallPieceProjectile : MonoBehaviour
{
    [Tooltip("Share of a ball hit's score the shard earns. 0.25 = 25%.")]
    [SerializeField, Range(0f, 1f)] private float scoreFraction = 0.25f;

    [Tooltip("Seconds before a shard that hasn't hit anything breaks up on its own.")]
    [SerializeField, Min(0.1f)] private float lifetime = 6f;

    private Rigidbody body;
    private Vector3 flightVelocity;
    private bool hasHit;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.useGravity = false;
        body.constraints |= RigidbodyConstraints.FreezePositionY;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    private void Start()
    {
        Destroy(gameObject, lifetime);
    }

    private void FixedUpdate()
    {
        flightVelocity = body.linearVelocity;
    }

    private void OnCollisionEnter(Collision collision)
    {
        // A ball that wasn't there when the shard was launched: pass through it too.
        if (collision.collider.CompareTag("Ball"))
        {
            foreach (Collider own in GetComponents<Collider>())
                Physics.IgnoreCollision(own, collision.collider);

            // Carry on as before the bump.
            if (flightVelocity != Vector3.zero)
                body.linearVelocity = flightVelocity;
            return;
        }

        SkillTarget.TryGet(collision.collider, out SkillTarget target);
        Break(target);
    }

    private void OnTriggerEnter(Collider other)
    {
        // Bumpers are hit through their trigger. Any other trigger is a zone on the table,
        // not something solid, so the shard flies on through it.
        if (SkillTarget.TryGet(other, out SkillTarget target))
            Break(target);
    }

    /// <summary>Breaks the shard on whatever it hit, scoring if that was an obstacle or enemy.</summary>
    private void Break(SkillTarget target)
    {
        if (hasHit)
            return;

        hasHit = true;

        if (target.IsValid)
            target.Hit(0f, scoreFraction, true);

        Destroy(gameObject);
    }
}
