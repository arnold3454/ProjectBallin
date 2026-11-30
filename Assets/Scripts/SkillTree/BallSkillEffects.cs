using UnityEngine;

/// <summary>Impact effects granted to balls by purchased skill-tree nodes.</summary>
public sealed class BallSkillEffects : MonoBehaviour
{
    // A Glass ball only shatters on a real hit while it's in play: a solid collision (not a trigger zone such as a
    // bumper hitbox or score zone), against something other than the surface it rolls on, and not on its way up the
    // launch lane. Every contact used to roll the chance, so roughly ten touches between the plunger and the table
    // made a Glass ball vanish on about 40% of launches.

    // Seconds after the plunger releases the ball during which it can't shatter. A slow launch that rattles around
    // the curved channel at the top of the lane can take about 3.6 seconds to reach the table.
    private const float LaunchGraceSeconds = 4f;

    // Contacts whose normal is closer to vertical than this are the table surface, not a hit.
    private const float SurfaceNormalY = 0.5f;

    private Rigidbody body;
    private float shatterAllowedAfter;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    /// <summary>Called by the launcher as it fires the ball, so it can't shatter on its way up the lane.</summary>
    public void StartLaunchGrace()
    {
        shatterAllowedAfter = Time.time + LaunchGraceSeconds;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (IsShatteringHit(collision))
        {
            Destroy(gameObject);
            return;
        }

        ApplyDamageOverTime(collision.collider);
    }

    private void OnTriggerEnter(Collider other)
    {
        ApplyDamageOverTime(other);
    }

    private bool IsShatteringHit(Collision collision)
    {
        if (!SkillTreeManager.GlassUnlocked)
            return false;

        if (body != null && body.isKinematic)
            return false;

        if (Time.time < shatterAllowedAfter)
            return false;

        if (collision.contactCount > 0 && Mathf.Abs(collision.GetContact(0).normal.y) > SurfaceNormalY)
            return false;

        return Random.value < SkillTreeManager.GlassShatterChance;
    }

    private static void ApplyDamageOverTime(Collider target)
    {
        if (!SkillTreeManager.DotUnlocked)
            return;

        Enemy enemy = target.GetComponentInParent<Enemy>();
        if (enemy != null)
        {
            SkillTreeManager.Instance.ApplyDamageOverTime(enemy);
            return;
        }

        Boss boss = target.GetComponentInParent<Boss>();
        if (boss != null)
            SkillTreeManager.Instance.ApplyDamageOverTime(boss);
    }
}
