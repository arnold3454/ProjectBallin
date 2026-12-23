using UnityEngine;

/// <summary>
/// The Booster ball's arrow. While the ball is in play a small arrow circles it, and the
/// ability key fires the ball the way the arrow points. The Ball prefab carries this switched
/// off, with the arrow as a child; BallTypeManager switches it on once Booster is chosen and
/// owns the key and the cooldown.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class BoosterBallArrow : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color ReadyColor = new Color(1f, 0.6f, 0.1f, 1f);
    private static readonly Color RechargingColor = new Color(1f, 0.6f, 0.1f, 0.3f);

    [Tooltip("The arrow under this ball. Its renderer starts off and is shown only while the ball is in play.")]
    [SerializeField] private MeshRenderer arrowRenderer;

    private Rigidbody body;
    private Collider ballCollider;
    private Transform arrow;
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

        if (arrowRenderer == null)
        {
            Debug.LogError("BoosterBallArrow needs its arrow renderer assigned.", this);
            return;
        }

        arrow = arrowRenderer.transform;
        arrowRenderer.enabled = false;
    }

    private void OnDisable()
    {
        if (arrowRenderer != null)
            arrowRenderer.enabled = false;
    }

    private void LateUpdate()
    {
        if (arrow == null)
            return;

        // A ball parked on the plunger is kinematic: no arrow until it is launched.
        bool inPlay = !body.isKinematic;
        if (arrowRenderer.enabled != inPlay)
            arrowRenderer.enabled = inPlay;

        if (!inPlay)
            return;

        angle = Mathf.Repeat(angle + BallTypeManager.BoosterArrowSpinSpeed * Time.deltaTime, 360f);

        // The arrow is a child of the spinning ball, so its world rotation is set every frame and
        // its scale is undone from the ball's: the arrow mesh is measured in ball radii.
        float radius = ballCollider != null ? ballCollider.bounds.extents.x : 0.5f * transform.lossyScale.x;
        arrow.SetPositionAndRotation(transform.position, Quaternion.LookRotation(Direction, Vector3.up));
        arrow.localScale = Vector3.one * (radius / Mathf.Max(transform.lossyScale.x, 0.0001f));

        properties.SetColor(ColorId, BallTypeManager.BoostReady ? ReadyColor : RechargingColor);
        arrowRenderer.SetPropertyBlock(properties);
    }

    /// <summary>Fires the ball along the arrow at least this fast. Returns false if the ball isn't in play or isn't a Booster.</summary>
    public bool Boost(float speed)
    {
        if (!enabled || body.isKinematic)
            return false;

        Vector3 velocity = body.linearVelocity;
        float currentSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;
        body.linearVelocity = Direction * Mathf.Max(speed, currentSpeed) + Vector3.up * velocity.y;
        return true;
    }
}
