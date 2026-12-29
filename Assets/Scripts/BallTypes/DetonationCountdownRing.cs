using UnityEngine;

/// <summary>
/// The ring around a ball the Detonation Ball has armed: it shatters on the next thing it
/// touches. If a fuse is set as well, the ring closes in on the ball and flashes faster as the
/// fuse runs down. The Ball prefab carries it as a child, hidden; BallSkillEffects shows it
/// while the ball is armed.
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
public sealed class DetonationCountdownRing : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private Color color = new Color(1f, 0.45f, 0.15f, 1f);
    [Tooltip("Size of the ring when the fuse is lit, in ball radii. It shrinks to the ball's own size.")]
    [SerializeField, Min(1f)] private float startScale = 2.6f;
    [Tooltip("Flashes per second when the fuse is lit, and just before the ball goes off.")]
    [SerializeField, Min(0f)] private float slowFlashRate = 2f;
    [SerializeField, Min(0f)] private float fastFlashRate = 9f;
    [SerializeField, Range(0f, 1f)] private float minAlpha = 0.35f;

    private MeshRenderer ringRenderer;
    private MaterialPropertyBlock properties;
    private float flashPhase;

    public bool Visible => ringRenderer != null && ringRenderer.enabled;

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

    /// <summary>Draws the ring around the ball for this frame.</summary>
    /// <param name="ballRadius">World radius of the ball.</param>
    /// <param name="fuseLeft">Share of the fuse still to burn: 1 when just armed, 0 as it goes off.</param>
    public void Show(Vector3 ballPosition, float ballRadius, float fuseLeft)
    {
        fuseLeft = Mathf.Clamp01(fuseLeft);

        if (!ringRenderer.enabled)
        {
            ringRenderer.enabled = true;
            flashPhase = 0f;
        }

        flashPhase += Mathf.Lerp(fastFlashRate, slowFlashRate, fuseLeft) * Time.deltaTime;
        float flash = 0.5f + 0.5f * Mathf.Cos(flashPhase * 2f * Mathf.PI);

        // The ring is a child of the spinning ball and its mesh is measured in ball radii, so
        // its world rotation is set every frame and the ball's scale is undone.
        float parentScale = transform.parent != null ? Mathf.Max(transform.parent.lossyScale.x, 0.0001f) : 1f;
        transform.SetPositionAndRotation(ballPosition, Quaternion.identity);
        transform.localScale = Vector3.one * (ballRadius * Mathf.Lerp(1f, startScale, fuseLeft) / parentScale);

        Color shown = color;
        shown.a *= Mathf.Lerp(minAlpha, 1f, flash);
        properties.SetColor(ColorId, shown);
        ringRenderer.SetPropertyBlock(properties);
    }

    public void Hide()
    {
        if (ringRenderer != null && ringRenderer.enabled)
            ringRenderer.enabled = false;
    }
}
