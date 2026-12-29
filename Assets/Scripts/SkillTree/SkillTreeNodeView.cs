using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// View for one pre-authored skill-tree node in the scene. The node's colour and shape are set
/// on the object itself; this only writes its texts, dims it while it is locked, and switches
/// on its owned frame once a rank is bought.
/// </summary>
public sealed class SkillTreeNodeView : MonoBehaviour, IPointerEnterHandler, ISelectHandler
{
    [SerializeField] private Button button;
    [SerializeField] private TextMeshProUGUI titleText;
    [Tooltip("Optional. Shows the rank, e.g. 2/5, on nodes with more than one rank.")]
    [SerializeField] private TextMeshProUGUI rankText;
    [Tooltip("Dims the whole node while it can't be reached yet.")]
    [SerializeField] private CanvasGroup canvasGroup;
    [Tooltip("Child object shown once the node has a rank. Starts switched off.")]
    [SerializeField] private GameObject ownedFrame;
    [SerializeField, Range(0f, 1f)] private float lockedAlpha = 0.35f;

    private UnityAction clickHandler;
    private Action hoverHandler;

    /// <param name="onClick">Buys the node's next rank.</param>
    /// <param name="onHover">Shows the node in the details panel.</param>
    public void Bind(Action onClick, Action onHover)
    {
        hoverHandler = onHover;

        if (button == null)
        {
            Debug.LogError($"Skill node view '{name}' is missing its Button reference.", this);
            return;
        }

        if (clickHandler != null)
            button.onClick.RemoveListener(clickHandler);

        clickHandler = onClick == null ? null : new UnityAction(onClick);
        if (clickHandler != null)
            button.onClick.AddListener(clickHandler);
    }

    public void SetState(string title, string rank, bool canPurchase, bool isUnlocked, bool isOwned)
    {
        if (titleText != null)
            titleText.text = title;
        if (rankText != null)
            rankText.text = rank;
        if (button != null)
            button.interactable = canPurchase;
        if (canvasGroup != null)
            canvasGroup.alpha = isUnlocked || isOwned ? 1f : lockedAlpha;
        if (ownedFrame != null && ownedFrame.activeSelf != isOwned)
            ownedFrame.SetActive(isOwned);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hoverHandler?.Invoke();
    }

    public void OnSelect(BaseEventData eventData)
    {
        hoverHandler?.Invoke();
    }

    private void OnDestroy()
    {
        if (button != null && clickHandler != null)
            button.onClick.RemoveListener(clickHandler);
    }
}
