using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Rings the ball the Glass ball's shatter would break if the ability key were pressed now:
/// the fastest ball in play. The ring moves to another ball as soon as that one becomes the
/// fastest, and hides while no ball is in play. BallTypeManager adds this once Glass is chosen.
/// </summary>
public sealed class GlassShatterHighlight : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color RingColor = new Color(0.85f, 0.97f, 1f, 1f);

    // In units of the ball's radius: a thin band just clear of the ball.
    private const float InnerRadius = 1.2f;
    private const float OuterRadius = 1.5f;
    private const int Segments = 48;
    private const float PulseSpeed = 6f;
    private const float PulseScale = 0.12f;
    private const float MinAlpha = 0.55f;

    private static Mesh ringMesh;

    // Kept outside every ball's hierarchy so it can move between balls, isn't destroyed with
    // the ball it rings, and isn't copied when a ball splits.
    private GameObject ring;
    private MeshRenderer ringRenderer;
    private Material ringMaterial;
    private MaterialPropertyBlock properties;
    private Rigidbody target;
    private Collider targetCollider;

    private void Awake()
    {
        properties = new MaterialPropertyBlock();

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("GlassShatterHighlight could not find the Sprites/Default shader.", this);
            enabled = false;
            return;
        }

        ringMaterial = new Material(shader) { name = "GlassShatterHighlight" };

        ring = new GameObject("Glass Shatter Target");
        ring.AddComponent<MeshFilter>().sharedMesh = GetRingMesh();
        ringRenderer = ring.AddComponent<MeshRenderer>();
        ringRenderer.sharedMaterial = ringMaterial;
        ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
        ringRenderer.receiveShadows = false;
        ring.SetActive(false);
    }

    private void OnDisable()
    {
        if (ring != null)
            ring.SetActive(false);
    }

    private void OnDestroy()
    {
        if (ring != null)
            Destroy(ring);
        if (ringMaterial != null)
            Destroy(ringMaterial);
    }

    private void LateUpdate()
    {
        Rigidbody fastest = BallTypeManager.IsSelecting ? null : BallTypeManager.FindFastestBallInPlay();
        bool show = fastest != null;
        if (ring.activeSelf != show)
            ring.SetActive(show);

        if (!show)
            return;

        if (fastest != target)
        {
            target = fastest;
            targetCollider = fastest.GetComponent<Collider>();
        }

        float radius = targetCollider != null ? targetCollider.bounds.extents.x : 0.5f * target.transform.lossyScale.x;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * PulseSpeed);

        ring.transform.SetPositionAndRotation(target.position, Quaternion.identity);
        ring.transform.localScale = Vector3.one * (radius * (1f + PulseScale * pulse));

        Color color = RingColor;
        color.a = Mathf.Lerp(MinAlpha, 1f, pulse);
        properties.SetColor(ColorId, color);
        ringRenderer.SetPropertyBlock(properties);
    }

    /// <summary>A flat ring on the table around the origin, in units of the ball's radius.</summary>
    private static Mesh GetRingMesh()
    {
        if (ringMesh != null)
            return ringMesh;

        Vector3[] vertices = new Vector3[Segments * 2];
        Color[] colors = new Color[vertices.Length];
        int[] triangles = new int[Segments * 6];

        for (int i = 0; i < Segments; i++)
        {
            float angle = 2f * Mathf.PI * i / Segments;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices[i * 2] = direction * InnerRadius;
            vertices[i * 2 + 1] = direction * OuterRadius;
            colors[i * 2] = Color.white;
            colors[i * 2 + 1] = Color.white;

            int next = (i + 1) % Segments;
            int t = i * 6;
            triangles[t] = i * 2;
            triangles[t + 1] = next * 2;
            triangles[t + 2] = i * 2 + 1;
            triangles[t + 3] = i * 2 + 1;
            triangles[t + 4] = next * 2;
            triangles[t + 5] = next * 2 + 1;
        }

        // Sprites/Default draws both sides, so the winding doesn't matter.
        ringMesh = new Mesh
        {
            name = "GlassShatterRing",
            hideFlags = HideFlags.DontSave,
            vertices = vertices,
            colors = colors,
            triangles = triangles,
        };
        ringMesh.RecalculateNormals();
        ringMesh.RecalculateBounds();
        return ringMesh;
    }
}
