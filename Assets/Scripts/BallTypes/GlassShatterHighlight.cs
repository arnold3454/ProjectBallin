using UnityEngine;

/// <summary>
/// Rings the ball the Glass ball's shatter would break if the ability key were pressed now:
/// the fastest ball in play. The ring moves to another ball as soon as that one becomes the
/// fastest, and hides while no ball is in play or no shatter is left. It sits in the scene
/// under the GameManager, switched off; BallTypeManager switches it on once Glass is owned.
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
public sealed class GlassShatterHighlight : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color RingColor = new Color(0.85f, 0.97f, 1f, 1f);

    private const float PulseSpeed = 6f;
    private const float PulseScale = 0.12f;
    private const float MinAlpha = 0.55f;

    private MeshRenderer ringRenderer;
    private MaterialPropertyBlock properties;
    private Rigidbody target;
    private Collider targetCollider;

    private void Awake()
    {
        ringRenderer = GetComponent<MeshRenderer>();
        properties = new MaterialPropertyBlock();
        ringRenderer.enabled = false;
    }

    private void OnDisable()
    {
        if (ringRenderer != null)
            ringRenderer.enabled = false;
    }

    private void LateUpdate()
    {
        Rigidbody fastest = BallTypeManager.IsSelecting || !BallTypeManager.ShatterReady ? null : BallTypeManager.FindFastestBallInPlay();
        bool show = fastest != null;
        if (ringRenderer.enabled != show)
            ringRenderer.enabled = show;

        if (!show)
            return;

        if (fastest != target)
        {
            target = fastest;
            targetCollider = fastest.GetComponent<Collider>();
        }

        // The ring mesh is measured in ball radii; undo the parent's scale so it fits any ball.
        float radius = targetCollider != null ? targetCollider.bounds.extents.x : 0.5f * target.transform.lossyScale.x;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * PulseSpeed);
        float parentScale = transform.parent != null ? Mathf.Max(transform.parent.lossyScale.x, 0.0001f) : 1f;

        transform.SetPositionAndRotation(target.position, Quaternion.identity);
        transform.localScale = Vector3.one * (radius * (1f + PulseScale * pulse) / parentScale);

        Color color = RingColor;
        color.a = Mathf.Lerp(MinAlpha, 1f, pulse);
        properties.SetColor(ColorId, color);
        ringRenderer.SetPropertyBlock(properties);
    }
}
