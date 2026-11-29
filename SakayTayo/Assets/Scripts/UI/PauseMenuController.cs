using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SakayTayo.UI
{
    /// <summary>
    /// Pause button + pause window. Pause freezes the game (Time.timeScale = 0) and shows the
    /// window; Resume hides it and continues; Main Menu un-pauses and loads the menu scene.
    ///
    /// Setup: put this on any active object (e.g. the HUD canvas), then drag in the pause
    /// button, the pause panel (inactive at start), its Resume and Main Menu buttons, and type
    /// the exact name of your main menu scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class PauseMenuController : MonoBehaviour
    {
        [Header("UI references")]
        [Tooltip("The pause icon button that is always on screen.")]
        [SerializeField] private Button pauseButton;
        [Tooltip("The window that pops up when paused. It is hidden automatically at start.")]
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button mainMenuButton;

        [Header("Scene")]
        [Tooltip("Exact scene name of the main menu. It must be added in File > Build Profiles / Build Settings.")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [Header("Options")]
        [Tooltip("Also silence all audio while paused.")]
        [SerializeField] private bool pauseAudio = true;
        [Tooltip("Pressing Escape also toggles pause (handy in the editor).")]
        [SerializeField] private bool escapeTogglesPause = true;

        public bool IsPaused { get; private set; }

        private void Awake()
        {
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(GoToMainMenu);
            if (pausePanel != null) pausePanel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (pauseButton != null) pauseButton.onClick.RemoveListener(Pause);
            if (resumeButton != null) resumeButton.onClick.RemoveListener(Resume);
            if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(GoToMainMenu);

            // Never leave the next scene frozen if this object is destroyed while paused.
            if (IsPaused) ApplyPause(false);
        }

        private void Update()
        {
            if (!escapeTogglesPause) return;

#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
            bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#else
            bool escape = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (!escape) return;
            if (IsPaused) Resume(); else Pause();
        }

        public void Pause()
        {
            if (IsPaused) return;
            ApplyPause(true);
        }

        public void Resume()
        {
            if (!IsPaused) return;
            ApplyPause(false);
        }

        public void GoToMainMenu()
        {
            // Must restore normal time first, otherwise the menu scene would load frozen.
            ApplyPause(false);
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void ApplyPause(bool paused)
        {
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (pauseAudio) AudioListener.pause = paused;
            if (pausePanel != null) pausePanel.SetActive(paused);
            if (pauseButton != null) pauseButton.gameObject.SetActive(!paused);
        }
    }
}