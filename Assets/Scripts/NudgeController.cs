using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;
using UnityEngine.UI;

public class NudgeController : MonoBehaviour
{
    public static NudgeController Instance { get; private set; }

    [Header("Nudge Settings")]
    [SerializeField] private float shakeDuration = 0.2f;
    [SerializeField] private float shakeInterval = 0.04f;
    [SerializeField] private float horizontalForce = 3f;

    [Header("Camera Feedback")]
    [SerializeField] private Transform cameraToShake;
    [SerializeField] private float cameraShakeDuration = 0.15f;
    [SerializeField] private float cameraShakeStrength = 0.08f;

    [Header("Tilt Settings")]
    [SerializeField] private float tiltPerNudge = 1f;
    [SerializeField] private float tiltThreshold = 3f;
    [SerializeField] private float tiltDecayPerSecond = 0.5f;
    [SerializeField] private float flipperLockDuration = 3f;
    [SerializeField] private Image tiltMeter;
    [SerializeField] private Image[] additionalTiltMeters;

    [Header("Audio")]
    [Tooltip("Played each time the table is nudged.")]
    [SerializeField] private AudioClip nudgeSound;
    [SerializeField, Range(0f, 1f)] private float nudgeVolume = 1f;
    [Tooltip("Random pitch variation so rapid nudges don't sound identical. 0 = always the same pitch.")]
    [SerializeField, Range(0f, 0.5f)] private float pitchVariation = 0.05f;
    [Tooltip("Played when the tilt meter fills, and again whenever the player tries to nudge while the table is locked.")]
    [SerializeField] private AudioClip tiltSound;
    [SerializeField, Range(0f, 1f)] private float tiltVolume = 1f;
    [Tooltip("Minimum time between tilt sounds so mashing shift doesn't stack them.")]
    [SerializeField] private float tiltSoundCooldown = 0.25f;

    private float currentTilt;
    private bool isTilted;

    // Upgrades (UpgradeManager): Nudge Stamina adds nudges before the tilt, Nudge Strength
    // shoves harder but builds more tilt per nudge. The skill tree's nodes are percentages:
    // stamina widens the tilt meter and strength shoves harder at no extra cost.
    private float MaxTilt => (tiltThreshold + tiltPerNudge *
        (UpgradeManager.Instance != null ? UpgradeManager.Instance.NudgeStaminaBonus : 0)) *
        SkillTreeManager.NudgeStaminaMultiplier;
    private float TiltPerNudge => tiltPerNudge *
        (UpgradeManager.Instance != null ? UpgradeManager.Instance.NudgeCostMultiplier : 1f);
    private float StrengthMultiplier =>
        (UpgradeManager.Instance != null ? UpgradeManager.Instance.NudgeStrengthMultiplier : 1f) *
        SkillTreeManager.NudgeStrengthMultiplier;
    private float lastTiltSoundTime = -999f;
    private Vector3 cameraRestLocalPosition;
    private Coroutine cameraShakeRoutine;
    private AudioSource audioSource;

    void Update()
    {
        if (!isTilted)
        {
            if (currentTilt > 0f)
            {
                currentTilt = Mathf.Max(0f, currentTilt - tiltDecayPerSecond * Time.deltaTime);
                UpdateTiltMeter();
            }
        }

        if (Keyboard.current == null || BallTypeManager.IsSelecting)
            return;

        if (Time.timeScale <= 0f || SkillTreeManager.IsSkillTreeOpen)
            return;

        if (UpgradeManager.Instance != null && UpgradeManager.Instance.IsChoosing)
            return;

        if (MinigamePortal.IsMinigameOpen)
            return;

        if (Keyboard.current.leftShiftKey.wasPressedThisFrame)
            Nudge(1f);
        else if (Keyboard.current.rightShiftKey.wasPressedThisFrame)
            Nudge(-1f);
    }

    /// <summary>
    /// Nudges the table exactly as a shift key press does: +1 is left shift (balls pushed right),
    /// -1 is right shift. Builds tilt like a real nudge and locks the flippers past the threshold.
    /// While the table is tilted, the nudge is blocked and the tilt sound plays instead.
    /// Used by the Bouncer enemy to force a nudge on contact.
    /// </summary>
    public void Nudge(float direction)
    {
        if (direction == 0f)
            return;

        // Meter is full and the table is locked: play the "denied" sound and do nothing else
        if (isTilted)
        {
            PlayTiltSound();
            return;
        }

        direction = Mathf.Sign(direction);
        currentTilt += TiltPerNudge;
        UpdateTiltMeter();

        // The final nudge plays the tilt sound (from TiltFlippers) instead of the normal nudge sound.
        if (currentTilt >= MaxTilt)
            StartCoroutine(TiltFlippers());
        else
            PlayNudgeSound();

        StartCoroutine(ShakeBalls(direction));
        StartCameraShake();

        // Kinetic Transfer (skill tree): a nudge shortens a recharging Burst.
        if (BallTypeManager.Instance != null)
            BallTypeManager.Instance.OnNudged();
    }

    /// <summary>
    /// Potential Recovery (skill tree): gives back a share of the full tilt meter. Does nothing
    /// while the table is tilted; the lock runs its course.
    /// </summary>
    public void RecoverStamina(float fraction)
    {
        if (isTilted || fraction <= 0f || currentTilt <= 0f)
            return;

        currentTilt = Mathf.Max(0f, currentTilt - MaxTilt * fraction);
        UpdateTiltMeter();
    }

    /// <summary>Nudges left or right at random, as if the player had hit one of the shift keys.</summary>
    public void NudgeRandom()
    {
        Nudge(Random.value < 0.5f ? 1f : -1f);
    }

    /// <summary>Re-reads the nudge upgrades, so the tilt meter shows the new stamina.</summary>
    public void RefreshUpgrades()
    {
        UpdateTiltMeter();
    }

    private void PlayNudgeSound()
    {
        if (nudgeSound == null || audioSource == null)
            return;

        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(nudgeSound, nudgeVolume);
    }

    private void PlayTiltSound()
    {
        if (tiltSound == null || audioSource == null)
            return;

        if (Time.time - lastTiltSoundTime < tiltSoundCooldown)
            return;
        lastTiltSoundTime = Time.time;

        audioSource.pitch = 1f;
        audioSource.PlayOneShot(tiltSound, tiltVolume);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Awake()
    {
        Instance = this;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D sound

        if (cameraToShake == null && Camera.main != null)
            cameraToShake = Camera.main.transform;

        if (cameraToShake != null)
            cameraRestLocalPosition = cameraToShake.localPosition;

        ConfigureTiltMeter(tiltMeter);

        if (additionalTiltMeters != null)
        {
            foreach (Image meter in additionalTiltMeters)
                ConfigureTiltMeter(meter);
        }

        UpdateTiltMeter();
    }

    private IEnumerator ShakeBalls(float direction)
    {
        float elapsed = 0f;

        while (elapsed < shakeDuration)
        {
            foreach (GameObject ball in GameObject.FindGameObjectsWithTag("Ball"))
            {
                Rigidbody ballBody = ball.GetComponent<Rigidbody>();
                if (ballBody != null)
                {
                    float shakeForce = ShakeSettingsManager.Instance != null
                        ? ShakeSettingsManager.Instance.ShakeForce
                        : horizontalForce;
                    float xForce = shakeForce * StrengthMultiplier * direction;
                    ballBody.AddForce(Vector3.right * xForce, ForceMode.Impulse);
                }
            }

            yield return new WaitForSeconds(shakeInterval);
            elapsed += shakeInterval;
        }
    }

    private void StartCameraShake()
    {
        if (cameraToShake == null)
            return;

        if (cameraShakeRoutine != null)
        {
            StopCoroutine(cameraShakeRoutine);
            cameraToShake.localPosition = cameraRestLocalPosition;
        }

        cameraShakeRoutine = StartCoroutine(ShakeCamera());
    }

    private IEnumerator ShakeCamera()
    {
        float elapsed = 0f;

        while (elapsed < cameraShakeDuration)
        {
            float strength = cameraShakeStrength;
            Vector2 offset = Random.insideUnitCircle * strength;
            cameraToShake.localPosition = cameraRestLocalPosition + new Vector3(offset.x, offset.y, 0f);

            elapsed += Time.deltaTime;
            yield return null;
        }

        cameraToShake.localPosition = cameraRestLocalPosition;
        cameraShakeRoutine = null;
    }

    private IEnumerator TiltFlippers()
    {
        isTilted = true;
        currentTilt = MaxTilt;
        UpdateTiltMeter();
        PlayTiltSound();

        foreach (FlipperControls flipper in FindObjectsByType<FlipperControls>(FindObjectsInactive.Include))
            flipper.SetTiltLocked(true);

        yield return new WaitForSeconds(flipperLockDuration);

        foreach (FlipperControls flipper in FindObjectsByType<FlipperControls>(FindObjectsInactive.Include))
            flipper.SetTiltLocked(false);

        currentTilt = 0f;
        isTilted = false;
        UpdateTiltMeter();
    }

    private void UpdateTiltMeter()
    {
        float maxTilt = MaxTilt;
        float fill = maxTilt > 0f ? Mathf.Clamp01(currentTilt / maxTilt) : 0f;

        if (tiltMeter != null)
            tiltMeter.fillAmount = fill;

        if (additionalTiltMeters != null)
        {
            foreach (Image meter in additionalTiltMeters)
            {
                if (meter != null)
                    meter.fillAmount = fill;
            }
        }
    }

    private static void ConfigureTiltMeter(Image meter)
    {
        if (meter == null)
            return;

        meter.type = Image.Type.Filled;
        meter.fillMethod = Image.FillMethod.Vertical;
        meter.fillOrigin = (int)Image.OriginVertical.Bottom;
    }
}