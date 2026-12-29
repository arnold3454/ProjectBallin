using UnityEngine;

/// <summary>
/// The flash of a Glass ball's shatter: a ring that grows from the ball out to the edge of the
/// blast and fades. It sits in the scene under the GameManager with its renderer off, and
/// BallTypeManager plays it at every shatter.
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
public sealed class GlassShatterBlast : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private Color color = new Color(0.85f, 0.97f, 1f, 1f);
    [Tooltip("Seconds the ring takes to reach the edge of the blast and fade out.")]
    [SerializeField, Min(0.05f)] private float duration = 0.35f;
    [Tooltip("Radius of the ring mesh, so the ring's edge lands on the edge of the blast.")]
    [SerializeField, Min(0.01f)] private float meshRadius = 1.5f;

    private MeshRenderer ringRenderer;
    private MaterialPropertyBlock properties;
    private float radius;
    private float elapsed;
    private bool playing;

    private void Awake()
    {
        ringRenderer = GetComponent<MeshRenderer>();
        properties = new MaterialPropertyBlock();
        ringRenderer.enabled = false;
    }

    /// <summary>Shows the blast at a point on the table, growing out to the given radius.</summary>
    public void Play(Vector3 position, float blastRadius)
    {
        if (ringRenderer == null)
            return;

        transform.SetPositionAndRotation(position, Quaternion.identity);
        radius = blastRadius;
        elapsed = 0f;
        playing = true;
        ringRenderer.enabled = true;
        Apply(0f);
    }

    private void Update()
    {
        if (!playing)
            return;

        elapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(elapsed / duration);
        Apply(progress);

        if (progress >= 1f)
        {
            playing = false;
            ringRenderer.enabled = false;
        }
    }

    private void Apply(float progress)
    {
        // Fast at first, easing into the full radius.
        float eased = 1f - (1f - progress) * (1f - progress);
        float parentScale = transform.parent != null ? Mathf.Max(transform.parent.lossyScale.x, 0.0001f) : 1f;
        transform.localScale = Vector3.one * (Mathf.Max(radius * eased, 0.01f) / (meshRadius * parentScale));

        Color faded = color;
        faded.a = color.a * (1f - progress);
        properties.SetColor(ColorId, faded);
        ringRenderer.SetPropertyBlock(properties);
    }
}
