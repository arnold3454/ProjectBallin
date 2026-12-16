using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public sealed class BallPieceProjectile : MonoBehaviour
{
    private bool hasHit;

    private void Awake()
    {
        Rigidbody body = GetComponent<Rigidbody>();
        body.useGravity = false;
        body.constraints |= RigidbodyConstraints.FreezePositionY;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    private void OnCollisionEnter(Collision collision)
    {
        Hit(collision.collider);
    }

    private void OnTriggerEnter(Collider other)
    {
        Hit(other);
    }

    private void Hit(Collider target)
    {
        if (hasHit)
            return;

        hasHit = true;

        Enemy enemy = target.GetComponentInParent<Enemy>();
        if (enemy != null)
        {
            enemy.ApplySkillDamage(1f);
        }
        else
        {
            Boss boss = target.GetComponentInParent<Boss>();
            if (boss != null)
            {
                boss.ApplySkillDamage(1f);
            }
            else
            {
                // Bumpers only react to the Ball tag, so a piece reports its hit itself.
                Bouncer bumper = target.GetComponentInParent<Bouncer>();
                if (bumper != null)
                    bumper.RegisterPieceHit();
            }
        }

        Destroy(gameObject);
    }
}
