using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Afterimage (skill tree): a ghost that trails the ball a moment behind and strikes again
/// whatever the ball struck, for a share of the hit's damage and score. The Ball prefab carries
/// the ghost as a child, hidden until the Afterimage node is owned.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BallAfterimage : MonoBehaviour
{
    [Tooltip("The ghost under this ball. Its renderer starts off and is shown only while the ball is in play.")]
    [SerializeField] private MeshRenderer ghostRenderer;
    [Tooltip("Seconds the ghost runs behind the ball, and the wait before it strikes.")]
    [SerializeField, Min(0.05f)] private float delay = 0.25f;

    private readonly Queue<KeyValuePair<float, Vector3>> trail = new Queue<KeyValuePair<float, Vector3>>();
    private Rigidbody body;
    private Transform ghost;
    private Vector3 ghostPosition;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        if (ghostRenderer == null)
        {
            Debug.LogError("BallAfterimage needs its ghost renderer assigned.", this);
            return;
        }

        ghost = ghostRenderer.transform;
        ghostRenderer.enabled = false;
    }

    private void LateUpdate()
    {
        if (ghost == null)
            return;

        // A ball parked on the plunger is kinematic: no afterimage until it is launched.
        bool show = !body.isKinematic && SkillTreeManager.Has(SkillEffect.Afterimage);
        if (ghostRenderer.enabled != show)
        {
            ghostRenderer.enabled = show;
            trail.Clear();
            ghostPosition = transform.position;
        }

        if (!show)
            return;

        float now = Time.time;
        trail.Enqueue(new KeyValuePair<float, Vector3>(now, transform.position));
        while (trail.Count > 0 && trail.Peek().Key <= now - delay)
            ghostPosition = trail.Dequeue().Value;

        // The ghost is a child of the spinning ball, so its world position is set every frame.
        ghost.position = ghostPosition;
    }

    /// <summary>Strikes the target again once the ghost reaches it.</summary>
    public void QueueStrike(SkillTarget target)
    {
        if (isActiveAndEnabled && SkillTreeManager.Has(SkillEffect.Afterimage))
            StartCoroutine(Strike(target));
    }

    private IEnumerator Strike(SkillTarget target)
    {
        yield return new WaitForSeconds(delay);

        float share = SkillTreeManager.Value(SkillEffect.Afterimage);
        if (share > 0f && target.IsValid)
            target.Hit(share, share, true);
    }
}
