using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using SakayTayo.Save;
using SakayTayo.Story;
using SakayTayo.Vehicle;

namespace SakayTayo.UI
{
    /// <summary>
    /// One switchboard for every debug panel, so the game screen can be clean for players and the
    /// presentation, and each algorithm panel can still be shown on demand.
    ///
    ///  - A small "DEV" button (and the F2 key) opens a menu with one checkbox per debug panel:
    ///    Driving/upgrades (DBG), Passenger service (pool, A* route), Chapter debug, Save demo (Talaan).
    ///  - The checkboxes below "When the scene starts" decide what is visible at start. All off = clean.
    ///  - Story tools in the same menu: restart day, next day, jump to a chapter, reset story, new game.
    ///
    /// Put ONE on any always-active object (e.g. the GameMode object). Nothing else needs changing:
    /// it finds DrivingDebugHUD, ChapterDebugHUD and SaveDemoHUD by itself and switches them on/off.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    [DisallowMultipleComponent]
    public class DevOverlay : MonoBehaviour
    {
        public enum Anchor { TopCenter, TopLeft, TopRight, MiddleLeft, MiddleRight, BottomCenter }

        [Header("When the scene starts (all off = clean screen)")]
        [SerializeField] private bool drivingDebug;
        [SerializeField] private bool passengerService;
        [SerializeField] private bool chapterDebug;
        [SerializeField] private bool saveDemo;
        [SerializeField] private bool extraDebug;

        [Header("Extra debug things (benchmark canvases, test buttons...)")]
        [SerializeField] private GameObject[] extraDebugObjects = new GameObject[0];
        [SerializeField] private Behaviour[] extraDebugComponents = new Behaviour[0];

        [Header("DEV button")]
        [Tooltip("Untick to hide the DEV button completely (F2 still opens the menu on a keyboard).")]
        [SerializeField] private bool showDevButton = true;
        [SerializeField] private Anchor buttonAnchor = Anchor.TopCenter;
        [Tooltip("Size of the DEV button and menu. 1 = same size as the other debug panels.")]
        [Range(0.6f, 2.5f)] [SerializeField] private float size = 1f;
        [Range(0.1f, 1f)] [SerializeField] private float buttonOpacity = 0.45f;

        private readonly List<Behaviour> drivingHuds = new List<Behaviour>();
        private readonly List<Behaviour> chapterHuds = new List<Behaviour>();
        private readonly List<Behaviour> saveHuds = new List<Behaviour>();

        private ChapterProgression progression;
        private StoryRideDirector director;
        private GameSaveController saveController;
        private bool menuOpen;
        private float newGameArmedUntil = -1f;
        private string toolMessage = "";

        public static DevOverlay Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            // Before any PassengerHUD draws its first frame.
            HudFlags.ShowPassengerServicePanel = passengerService;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            Collect(drivingHuds, FindObjectsByType<DrivingDebugHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            Collect(chapterHuds, FindObjectsByType<ChapterDebugHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            Collect(saveHuds, FindObjectsByType<SaveDemoHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            progression = FindFirstObjectByType<ChapterProgression>();
            director = FindFirstObjectByType<StoryRideDirector>();
            saveController = FindFirstObjectByType<GameSaveController>();
            ApplyAll();
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame) menuOpen = !menuOpen;
#else
            if (Input.GetKeyDown(KeyCode.F2)) menuOpen = !menuOpen;
#endif
        }

        // ---------------------------------------------------------------- Switching

        public void SetAllDebug(bool visible)
        {
            drivingDebug = passengerService = chapterDebug = saveDemo = visible;
            extraDebug = visible && HasExtras;
            ApplyAll();
        }

        private bool HasExtras => (extraDebugObjects != null && extraDebugObjects.Length > 0) ||
                                  (extraDebugComponents != null && extraDebugComponents.Length > 0);

        private void ApplyAll()
        {
            SetEnabled(drivingHuds, drivingDebug);
            SetEnabled(chapterHuds, chapterDebug);
            SetEnabled(saveHuds, saveDemo);
            HudFlags.ShowPassengerServicePanel = passengerService;

            if (extraDebugObjects != null)
                foreach (GameObject go in extraDebugObjects)
                    if (go != null) go.SetActive(extraDebug);
            if (extraDebugComponents != null)
                foreach (Behaviour b in extraDebugComponents)
                    if (b != null) b.enabled = extraDebug;
        }

        private static void Collect<T>(List<Behaviour> list, T[] found) where T : Behaviour
        {
            list.Clear();
            if (found == null) return;
            foreach (T item in found) if (item != null) list.Add(item);
        }

        private static void SetEnabled(List<Behaviour> list, bool on)
        {
            foreach (Behaviour b in list)
                if (b != null) b.enabled = on;
        }

        // ---------------------------------------------------------------- Drawing

        private void OnGUI()
        {
            float scale = Mathf.Max(0.5f, Screen.height / 720f) * size;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            Rect safe = UiShow.SafeAreaGui(scale);
            const float buttonW = 56f, buttonH = 24f;
            Rect button = Place(safe, buttonAnchor, buttonW, buttonH);

            if (showDevButton)
            {
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, menuOpen ? 1f : buttonOpacity);
                if (GUI.Button(button, menuOpen ? "DEV x" : "DEV")) menuOpen = !menuOpen;
                GUI.color = old;
            }

            if (menuOpen) DrawMenu(safe, button);

            GUI.matrix = previous;
        }

        private void DrawMenu(Rect safe, Rect button)
        {
            const float width = 300f;
            const float row = 26f;
            bool story = director != null && director.isActiveAndEnabled && progression != null;
            int chapterCount = story ? progression.ChapterCount : 0;
            int rows = 7 + (HasExtras ? 1 : 0) + (story ? 5 : 1) + (string.IsNullOrEmpty(toolMessage) ? 0 : 1);
            float height = rows * row + 16f;

            float x = Mathf.Clamp(button.center.x - width * 0.5f, safe.x, safe.xMax - width);
            bool below = button.y < safe.center.y;
            float y = below ? button.yMax + 4f : button.y - height - 4f;
            Rect box = new Rect(x, Mathf.Clamp(y, safe.y, safe.yMax - height), width, height);
            GUI.Box(box, "Developer (F2)");

            float cx = box.x + 10f;
            float cw = width - 20f;
            float cy = box.y + 24f;

            drivingDebug = GUI.Toggle(new Rect(cx, cy, cw, row), drivingDebug, " Driving + upgrades (DBG)"); cy += row;
            passengerService = GUI.Toggle(new Rect(cx, cy, cw, row), passengerService, " Passenger service (pool, A* route)"); cy += row;
            chapterDebug = GUI.Toggle(new Rect(cx, cy, cw, row), chapterDebug, " Chapter debug"); cy += row;
            saveDemo = GUI.Toggle(new Rect(cx, cy, cw, row), saveDemo, " Save demo (Talaan / anti-tamper)"); cy += row;
            if (HasExtras) { extraDebug = GUI.Toggle(new Rect(cx, cy, cw, row), extraDebug, " Extra debug objects"); cy += row; }
            ApplyAll();

            if (GUI.Button(new Rect(cx, cy, cw * 0.5f - 3f, row - 3f), "Show all")) SetAllDebug(true);
            if (GUI.Button(new Rect(cx + cw * 0.5f + 3f, cy, cw * 0.5f - 3f, row - 3f), "Hide all")) SetAllDebug(false);
            cy += row + 4f;

            if (story)
            {
                bool busy = director.IsDialogueRunning;
                GUI.Label(new Rect(cx, cy, cw, row), "Story: " + (progression.GameFinished ? "finished" : director.ShortDayLabel)); cy += row;

                GUI.enabled = !busy;
                if (GUI.Button(new Rect(cx, cy, cw * 0.5f - 3f, row - 3f), "Restart day")) RestartDay();
                if (GUI.Button(new Rect(cx + cw * 0.5f + 3f, cy, cw * 0.5f - 3f, row - 3f), "Next day")) NextDay();
                cy += row;

                int shown = Mathf.Min(chapterCount, 5);
                float chapterW = shown > 0 ? (cw - (shown - 1) * 4f) / shown : cw;
                for (int i = 0; i < shown; i++)
                    if (GUI.Button(new Rect(cx + i * (chapterW + 4f), cy, chapterW, row - 3f), "Ch." + (i + 1))) JumpTo(i, 0, $"Chapter {i + 1}, Day 1.");
                cy += row;

                if (GUI.Button(new Rect(cx, cy, cw * 0.5f - 3f, row - 3f), "Reset story")) ResetStory();
                bool armed = Time.unscaledTime < newGameArmedUntil;
                if (GUI.Button(new Rect(cx + cw * 0.5f + 3f, cy, cw * 0.5f - 3f, row - 3f), armed ? "Tap again: wipe!" : "New game")) NewGame(armed);
                cy += row;
                GUI.enabled = true;
                GUI.Label(new Rect(cx, cy, cw, row), busy ? "(finish the dialogue first)" : "Reset story keeps money + upgrades."); cy += row;
            }
            else
            {
                GUI.Label(new Rect(cx, cy, cw, row), GameModeController.Instance != null && !GameModeController.Instance.IsStory
                    ? "Free Roam: no story tools." : "No story running."); cy += row;
            }

            if (!string.IsNullOrEmpty(toolMessage)) { GUI.Label(new Rect(cx, cy, cw, row), toolMessage); cy += row; }

            if (GUI.Button(new Rect(cx, cy, cw, row - 3f), "Close")) menuOpen = false;

        }

        private static Rect Place(Rect safe, Anchor anchor, float w, float h)
        {
            const float pad = 6f;
            switch (anchor)
            {
                case Anchor.TopLeft: return new Rect(safe.x + pad, safe.y + pad, w, h);
                case Anchor.TopRight: return new Rect(safe.xMax - w - pad, safe.y + pad, w, h);
                case Anchor.MiddleLeft: return new Rect(safe.x + pad, safe.center.y - h * 0.5f, w, h);
                case Anchor.MiddleRight: return new Rect(safe.xMax - w - pad, safe.center.y - h * 0.5f, w, h);
                case Anchor.BottomCenter: return new Rect(safe.center.x - w * 0.5f, safe.yMax - h - pad, w, h);
                default: return new Rect(safe.center.x - w * 0.5f, safe.y + pad, w, h);
            }
        }

        // ---------------------------------------------------------------- Story tools

        private void JumpTo(int chapterIndex, int dayIndex, string message)
        {
            if (progression == null) return;
            director.ForgetPlayedBeats();
            progression.DebugJumpTo(chapterIndex, dayIndex);
            if (saveController != null) saveController.Save();
            toolMessage = message;
        }

        private void RestartDay()
        {
            if (progression == null || progression.GameFinished) return;
            JumpTo(progression.ChapterIndex, progression.DayIndex, "Day restarted.");
        }

        private void NextDay()
        {
            if (progression == null || progression.GameFinished || progression.CurrentChapter == null) return;

            int chapter = progression.ChapterIndex;
            int day = progression.DayIndex;
            // After a passed day ChapterProgression already points at the next day; otherwise step once.
            bool alreadyAdvanced = !progression.DayActive &&
                                   (director.SummaryKind == DaySummaryKind.DayPassed || director.SummaryKind == DaySummaryKind.ChapterComplete);
            if (!alreadyAdvanced) day++;

            ChapterData current = progression.CurrentChapter;
            int daysInChapter = current.days != null ? current.days.Length : 1;
            if (day >= daysInChapter)
            {
                chapter++;
                day = 0;
            }
            if (chapter >= progression.ChapterCount)
            {
                toolMessage = "Already on the last day.";
                return;
            }
            JumpTo(chapter, day, $"Chapter {chapter + 1}, Day {day + 1}.");
        }

        private void ResetStory()
        {
            if (progression == null) return;
            director.ForgetPlayedBeats();
            progression.ResetAll();
            if (saveController != null) saveController.Save();
            toolMessage = "Story reset to Chapter 1, Day 1 (Pangako 50).";
        }

        private void NewGame(bool confirmed)
        {
            if (!confirmed)
            {
                newGameArmedUntil = Time.unscaledTime + 3f;
                toolMessage = "New game deletes money and upgrades too.";
                return;
            }

            newGameArmedUntil = -1f;
            director.ForgetPlayedBeats();
            if (saveController != null) saveController.NewGame();
            else if (progression != null) progression.ResetAll();
            toolMessage = "New game: save deleted.";
        }
    }
}
