using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class WindmillRotation : MonoBehaviour
{
    [SerializeField] private float degreesPerSecond = 90f;

    private Rigidbody body;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        // No interpolation: with it, the rigidbody's pose was written back over the transform every frame, which
        // undid the BoardGenerator moving and scaling the chunk right after spawning it. The rotor stayed where the
        // chunk was first spawned, in one layout right across the launch lane. Physics runs at 200 Hz here, so the
        // spin stays smooth without it.
        body.interpolation = RigidbodyInterpolation.None;
    }

    private void FixedUpdate()
    {
        if (degreesPerSecond == 0f)
            return;

        // Spin from the transform's pose rather than the rigidbody's, so the rotor follows its windmill wherever
        // the chunk is placed.
        Quaternion rotationStep = Quaternion.AngleAxis(
            degreesPerSecond * Time.fixedDeltaTime,
            Vector3.up);
        body.MovePosition(transform.position);
        body.MoveRotation(transform.rotation * rotationStep);
    }
}
