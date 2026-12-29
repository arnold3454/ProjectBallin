using TMPro;
using UnityEngine;

/// <summary>
/// The panel beside the skill tree that describes the node under the pointer: what it does,
/// its rank, what the next rank gives, and what it costs. Sits under Canvas/SkillTree.
/// </summary>
public sealed class SkillTreeDetailPanel : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI kindText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private TextMeshProUGUI rankText;
    [SerializeField] private TextMeshProUGUI valuesText;
    [SerializeField] private TextMeshProUGUI statusText;
    [SerializeField] private string emptyTitle = "Skill Tree";
    [SerializeField, TextArea] private string emptyDescription = "Point at a node to see what it does. Click it to spend a token on its next rank.";

    public void Show(string title, string kind, string description, string rank, string values, string status)
    {
        Set(titleText, title);
        Set(kindText, kind);
        Set(descriptionText, description);
        Set(rankText, rank);
        Set(valuesText, values);
        Set(statusText, status);
    }

    public void Clear()
    {
        Show(emptyTitle, string.Empty, emptyDescription, string.Empty, string.Empty, string.Empty);
    }

    private static void Set(TextMeshProUGUI label, string text)
    {
        if (label != null)
            label.text = text;
    }
}
