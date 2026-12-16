using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// Lives in a minigame scene and hands play back to the board through the portal that opened
/// the minigame. <see cref="GoBack"/> leaves without beating it (the Go Back button), so a portal
/// can send the player to it again. A minigame calls <see cref="Win"/> when the player beats it,
/// and no portal sends them to it again this run.
/// </summary>
public class MinigameExit : MonoBehaviour
{
    [Tooltip("Board scene to load when this minigame was opened on its own (pressing Play with only this scene open), so there's no portal waiting for it.")]
    [SerializeField] private string fallbackBoardScene = "PortalTest";

    [Tooltip("This scene's own EventSystem, used when the scene is played on its own. Turned off when the board's EventSystem is already running underneath.")]
    [SerializeField] private EventSystem localEventSystem;

    private void Start()
    {
        // Loaded on top of the board, the board's EventSystem already drives every canvas.
        if (localEventSystem != null && EventSystem.current != null && EventSystem.current != localEventSystem)
            localEventSystem.gameObject.SetActive(false);
    }

    /// <summary>
    /// Closes the minigame without beating it and returns to the board. Hooked up to the Go Back
    /// button. The minigame can come up again.
    /// </summary>
    public void GoBack() => Leave(false);

    /// <summary>
    /// The player beat this minigame: closes it and returns to the board. No portal sends them
    /// to it again this run. Call it from the minigame's own win check.
    /// </summary>
    public void Win() => Leave(true);

    private void Leave(bool defeated)
    {
        if (MinigamePortal.ReturnToBoard(defeated))
            return;

        Time.timeScale = 1f;
        SceneManager.LoadScene(fallbackBoardScene);
    }
}
