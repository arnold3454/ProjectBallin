using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The skill token display on the HUD. The ring fills with XP towards the next token, the number
/// is how many tokens are waiting to be spent, and clicking it opens the skill tree.
/// </summary>
public class SkillTreeXpProgress : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private UpgradeManager xpSource;
    [SerializeField] private Image fillImage;
    [SerializeField] private TMP_Text tokensText;
    [Tooltip("How much the display grows while the pointer is over it, to show it can be clicked.")]
    [SerializeField, Min(1f)] private float hoverScale = 1.08f;

    private Vector3 baseScale;
    private bool subscribed;

    private void Awake()
    {
        baseScale = transform.localScale;
    }

    private void OnEnable()
    {
        if (xpSource == null || fillImage == null || tokensText == null)
        {
            Debug.LogError("Assign the XP source, fill image, and text fields.", this);
            return;
        }

        fillImage.gameObject.SetActive(true);
        tokensText.gameObject.SetActive(true);
        xpSource.XpChanged += Refresh;
        SkillTreeManager.TokensChanged += RefreshTokens;
        subscribed = true;
        Refresh(xpSource.CurrentXp, xpSource.XpPerUpgrade);
    }

    private void Start()
    {
        if (subscribed)
            Refresh(xpSource.CurrentXp, xpSource.XpPerUpgrade);
    }

    private void OnDisable()
    {
        transform.localScale = baseScale;

        if (!subscribed)
            return;

        if (xpSource != null)
            xpSource.XpChanged -= Refresh;
        SkillTreeManager.TokensChanged -= RefreshTokens;
        subscribed = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || SkillTreeManager.Instance == null)
            return;

        // The tree covers this display once it is open, so the pointer never gets to leave it.
        if (SkillTreeManager.Instance.TryOpen())
            transform.localScale = baseScale;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        transform.localScale = baseScale * hoverScale;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        transform.localScale = baseScale;
    }

    private void Refresh(int currentXp, int xpRequired)
    {
        xpRequired = Mathf.Max(1, xpRequired);
        currentXp = Mathf.Clamp(currentXp, 0, xpRequired);

        fillImage.fillAmount = (float)currentXp / xpRequired;
        RefreshTokens();
    }

    /// <summary>Shows the tokens left to spend. Without a skill tree it falls back to the XP level.</summary>
    private void RefreshTokens()
    {
        int count = SkillTreeManager.IsSkillTreeActive
            ? SkillTreeManager.Instance.AvailableTokens
            : xpSource.UpgradeLevel;

        tokensText.text = count.ToString();
    }
}
