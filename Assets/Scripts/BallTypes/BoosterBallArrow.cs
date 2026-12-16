using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The Booster ball's arrow. While the ball is in play a small arrow circles it, and the
/// ability key fires the ball the way the arrow points. BallTypeManager adds this to every
/// ball once Booster is chosen and owns the key and the cooldown.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BoosterBallArrow : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color ReadyColor = new Color(1f, 0.6f, 0.1f, 1f);
    private static readonly Color RechargingColor = new Color(1f, 0.6f, 0.1f, 0.3f);

    private static Mesh arrowMesh;

    private Rigidbody body;
    private Collider ballCollider;
    // Kept outside the ball's hierarchy so the ball's spin doesn't turn it, and so a split
    // copy of the ball gets an arrow of its own instead of a copy of this one.
    private GameObject arrow;
    private MeshRenderer arrowRenderer;
    private MaterialPropertyBlock properties;
    private float angle;

    /// <summary>Flat direction the arrow points, on the table.</summary>
    public Vector3 Direction
    {
        get
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians));
        }
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        ballCollider = GetComponent<Collider>();
        properties = new MaterialPropertyBlock();
        angle = Random.Range(0f, 360f);

        arrow = new GameObject(name + " Booster Arrow");
        arrow.AddComponent<MeshFilter>().sharedMesh = GetArrowMesh();
        arrowRenderer = arrow.AddComponent<MeshRenderer>();
        arrowRenderer.sharedMaterial = BallTypeManager.BoosterArrowMaterial;
        arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        arrowRenderer.receiveShadows = false;
        arrow.SetActive(false);
    }

    private void OnDisable()
    {
        if (arrow != null)
            arrow.SetActive(false);
    }

    private void OnDestroy()
    {
        if (arrow != null)
            Destroy(arrow);
    }

    private void LateUpdate()
    {
        // A ball parked on the plunger is kinematic: no arrow until it is launched.
        bool inPlay = !body.isKinematic;
        if (arrow.activeSelf != inPlay)
            arrow.SetActive(inPlay);

        if (!inPlay)
            return;

        angle = Mathf.Repeat(angle + BallTypeManager.BoosterArrowSpinSpeed * Time.deltaTime, 360f);

        float radius = ballCollider != null ? ballCollider.bounds.extents.x : 0.5f * transform.lossyScale.x;
        arrow.transform.SetPositionAndRotation(transform.position, Quaternion.LookRotation(Direction, Vector3.up));
        arrow.transform.localScale = Vector3.one * radius;

        properties.SetColor(ColorId, BallTypeManager.BoostReady ? ReadyColor : RechargingColor);
        arrowRenderer.SetPropertyBlock(properties);
    }

    /// <summary>Fires the ball along the arrow at least this fast. Returns false if the ball isn't in play.</summary>
    public bool Boost(float speed)
    {
        if (body.isKinematic)
            return false;

        Vector3 velocity = body.linearVelocity;
        float currentSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;
        body.linearVelocity = Direction * Mathf.Max(speed, currentSpeed) + Vector3.up * velocity.y;
        return true;
    }

    /// <summary>A flat arrow pointing along +Z, in units of the ball's radius, sitting just outside the ball.</summary>
    private static Mesh GetArrowMesh()
    {
        if (arrowMesh != null)
            return arrowMesh;

        const float shaftHalfWidth = 0.14f;
        const float headHalfWidth = 0.42f;
        const float tail = 1.3f;
        const float headBase = 1.9f;
        const float tip = 2.6f;

        arrowMesh = new Mesh
        {
            name = "BoosterArrow",
            hideFlags = HideFlags.DontSave,
            vertices = new[]
            {
                new Vector3(-shaftHalfWidth, 0f, tail),
                new Vector3(shaftHalfWidth, 0f, tail),
                new Vector3(shaftHalfWidth, 0f, headBase),
                new Vector3(-shaftHalfWidth, 0f, headBase),
                new Vector3(-headHalfWidth, 0f, headBase),
                new Vector3(headHalfWidth, 0f, headBase),
                new Vector3(0f, 0f, tip),
            },
            colors = new[] { Color.white, Color.white, Color.white, Color.white, Color.white, Color.white, Color.white },
            // Clockwise seen from above. Sprites/Default draws both sides anyway.
            triangles = new[] { 0, 3, 2, 0, 2, 1, 4, 6, 5 },
        };
        arrowMesh.RecalculateNormals();
        arrowMesh.RecalculateBounds();
        return arrowMesh;
    }
}
