using UnityEngine;
using UnityEngine.SceneManagement;
using SakayTayo;
using SakayTayo.Save;

public class MenuManager : MonoBehaviour
{
    [SerializeField] GameObject startCanvas, upgradesCanvas, settingsCanvas, exitCanvas, statsCanvas, loadCanvas;
    [SerializeField] string gameSceneName = "GameScene";
    [SerializeField] GameSaveController saveController;

    void Awake()
    {
        if (saveController == null)
            saveController = FindFirstObjectByType<GameSaveController>();
    }

    void Start() => Show(startCanvas);

    void Show(GameObject c)
    {
        foreach (var x in new[] { startCanvas, upgradesCanvas, settingsCanvas, exitCanvas, statsCanvas, loadCanvas })
            if (x) x.SetActive(x == c);
    }

    // Clicking START on the title screen now opens the New Game / Load Game popup
    public void OnStart() => Show(loadCanvas);

    public void OnNewGame()
    {
        GameSession.Choose(GameMode.Story); // [Story]
        if (saveController != null)
        {
            saveController.NewGame();
            Debug.Log($"[MenuManager] {saveController.LastMessage}");
        }
        SceneManager.LoadScene(gameSceneName);
    }

    public void OnLoadGame()
    {
        GameSession.Choose(GameMode.Story); // [Story]
        if (saveController != null)
        {
            LoadStatus status = saveController.Load();
            Debug.Log($"[MenuManager] {saveController.LastMessage}");

            // Prevent loading if the save file failed tamper/corruption validation
            if (status == LoadStatus.Tampered || status == LoadStatus.Corrupt)
                return;
        }
        SceneManager.LoadScene(gameSceneName);
    }

    /// <summary>
    /// [Story] Free Roam: same map, random passengers, no chapters or day goals. Money and upgrades
    /// come from the save file, and fares earned here are saved too. Story progress is not touched.
    /// Hook this to a "Free Roam" button.
    /// </summary>
    public void OnFreeRoam()
    {
        GameSession.Choose(GameMode.FreeRoam);
        SceneManager.LoadScene(gameSceneName);
    }

    public void OnHome() => Show(startCanvas);
    public void OnUpgrades() => Show(upgradesCanvas);
    public void OnSettings() => Show(settingsCanvas);
    public void OnExit() => Show(exitCanvas);
    public void OnStats() => Show(statsCanvas);

    public void OnExitYes()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
