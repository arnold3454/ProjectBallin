using UnityEngine;

/// <summary>
/// An obstacle or enemy a ball skill can hit: an enemy, the boss, or a bumper. Skills hit it
/// with a fraction of a ball hit's damage and score (the Glass shatter, its bleed and shards,
/// and the Afterimage).
/// </summary>
public readonly struct SkillTarget
{
    private readonly Enemy enemy;
    private readonly Boss boss;
    private readonly Bouncer bumper;

    private SkillTarget(Enemy enemy, Boss boss, Bouncer bumper)
    {
        this.enemy = enemy;
        this.boss = boss;
        this.bumper = bumper;
    }

    /// <summary>False once the target has been destroyed.</summary>
    public bool IsValid => enemy != null || boss != null || bumper != null;

    public bool IsBumper => bumper != null;

    /// <summary>The component hit, for telling targets apart.</summary>
    public Object Owner => enemy != null ? enemy : boss != null ? boss : (Object)bumper;

    public static bool TryGet(Collider collider, out SkillTarget target)
    {
        target = default;
        if (collider == null)
            return false;

        Enemy enemy = collider.GetComponentInParent<Enemy>();
        if (enemy != null)
        {
            target = new SkillTarget(enemy, null, null);
            return true;
        }

        Boss boss = collider.GetComponentInParent<Boss>();
        if (boss != null)
        {
            target = new SkillTarget(null, boss, null);
            return true;
        }

        Bouncer bumper = collider.GetComponentInParent<Bouncer>();
        if (bumper != null)
        {
            target = new SkillTarget(null, null, bumper);
            return true;
        }

        return false;
    }

    /// <summary>Hits the target with fractions of a ball hit: 1 is a full hit's damage or score.</summary>
    public void Hit(float damageFraction, float scoreFraction, bool canCrit)
    {
        if (enemy != null)
            enemy.ApplySkillHit(damageFraction, scoreFraction, canCrit);
        else if (boss != null)
            boss.ApplySkillHit(damageFraction, scoreFraction, canCrit);
        else if (bumper != null)
            bumper.RegisterSkillHit(scoreFraction, canCrit);
    }
}
