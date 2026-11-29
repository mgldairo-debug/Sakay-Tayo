using System.Collections.Generic;
using UnityEngine;
using SakayTayo.UI;

namespace SakayTayo.Story
{
    /// <summary>
    /// [Story] Small OnGUI fallback HUD for Story mode. Every part switches itself off as soon as the
    /// matching uGUI piece is in the scene, so you can replace them one by one:
    ///   objective box (top left)        -> StoryObjectiveUI
    ///   "Sakay" button (bottom centre)  -> InteractButtonUI
    ///   end-of-day panel (centre)       -> DayRecapUI
    ///   red setup warning (top centre)  -> StoryObjectiveUI with a Warning Text
    /// Name tags over waiting characters, and edge arrows when they are off screen, stay here.
    /// Everything is read from StoryRideDirector; this script holds no game state.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryHUD : MonoBehaviour
    {
        public enum Corner { TopLeft, TopRight }

        [SerializeField] private StoryRideDirector director;
        [Tooltip("Leave empty to use the main camera.")]
        [SerializeField] private Camera worldCamera;
        [Range(1f, 3f)] [SerializeField] private float uiScale = 1.8f;

        [Header("Parts")]
        [Tooltip("Small objective box. Turns itself off when a StoryObjectiveUI exists.")]
        [SerializeField] private bool showObjectiveBox = true;
        [SerializeField] private Corner objectiveCorner = Corner.TopLeft;
        [Tooltip("Name tag over each waiting story character.")]
        [SerializeField] private bool showNameTags = true;
        [Tooltip("Arrow at the screen edge pointing to a waiting character who is off screen.")]
        [SerializeField] private bool showOffscreenArrows = true;

        private GUIStyle wrapped;
        private GUIStyle rightAligned;

        private void Start()
        {
            if (director == null) director = FindFirstObjectByType<StoryRideDirector>();
        }

        private void OnGUI()
        {
            if (director == null || !director.isActiveAndEnabled) return;
            EnsureStyles();

            float scale = Mathf.Clamp(uiScale, 1f, 3f);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            Rect safe = UiShow.SafeAreaGui(scale);

            bool dialogue = director.IsDialogueRunning;
            bool summary = director.SummaryKind != DaySummaryKind.None;

            if (!dialogue && !summary) DrawMarkers(scale, safe);
            if (showObjectiveBox && !HudFlags.HasObjectivePanel && !summary) DrawObjectiveBox(safe);
            if (director.HasSetupProblems && !HudFlags.HasSetupWarning) DrawSetupWarning(safe);
            if (!dialogue && !summary && !HudFlags.HasInteractButton) DrawPickupButton(safe);
            if (summary && !HudFlags.HasRecapPanel) DrawSummary(safe);

            GUI.matrix = previous;
        }

        private void EnsureStyles()
        {
            if (wrapped != null) return;
            wrapped = new GUIStyle(GUI.skin.label) { wordWrap = true };
            rightAligned = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight };
        }

        // ---------------------------------------------------------------- Objective box

        private void DrawObjectiveBox(Rect safe)
        {
            ChapterProgression progression = director.Progression;
            if (progression == null || (!progression.DayActive && !progression.GameFinished)) return;

            const float width = 270f;
            const float line = 20f;
            float x = objectiveCorner == Corner.TopLeft ? safe.x + 8f : safe.xMax - width - 8f;
            Rect box = new Rect(x, safe.y + 8f, width, line * 3f + 10f);
            GUI.Box(box, GUIContent.none);

            float cx = box.x + 8f, cw = width - 16f, cy = box.y + 4f;
            GUI.Label(new Rect(cx, cy, cw, line), director.ShortDayLabel);
            GUI.Label(new Rect(cx, cy, cw, line), director.TimeLeftText, rightAligned);
            cy += line;
            GUI.Label(new Rect(cx, cy, cw, line), director.ObjectiveText);
            cy += line;

            string money = director.MoneyProgressText();
            string progress = (money.Length > 0 ? money + "    " : "") + "Passengers " + director.PassengerProgressText;
            GUI.Label(new Rect(cx, cy, cw, line), progress);
        }

        private void DrawSetupWarning(Rect safe)
        {
            const float width = 560f;
            Rect box = new Rect(safe.center.x - width * 0.5f, safe.y + 76f, width, 44f);
            Color old = GUI.color;
            GUI.color = new Color(1f, 0.55f, 0.5f, 1f);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + 8f, box.y + 3f, width - 16f, 40f), director.SetupProblemSummary, wrapped);
            GUI.color = old;
        }

        // ---------------------------------------------------------------- Pickup button

        private void DrawPickupButton(Rect safe)
        {
            StoryRideTicket ticket = director.CurrentCandidate;
            if (ticket == null || director.Handler == null || director.Handler.InteractionLocked) return;

            const float width = 380f;
            const float height = 40f;
            float y = safe.yMax - height - 22f;
            // PassengerHUD draws its "Drop off" button on the bottom row; sit above it if it is there.
            if (director.Handler.CurrentDropOffDestination != null) y -= height + 8f;

            Rect r = new Rect(safe.center.x - width * 0.5f, y, width, height);
            string blocker = director.GetPickupBlocker();
            if (!string.IsNullOrEmpty(blocker))
                GUI.Box(r, $"{ticket.Name}: {blocker}");
            else if (GUI.Button(r, $"Sakay: {ticket.Name} -> {ticket.DestinationName}   [E]"))
                director.TryPickupFromButton();
        }

        // ---------------------------------------------------------------- Markers

        private void DrawMarkers(float scale, Rect safe)
        {
            if (!showNameTags && !showOffscreenArrows) return;
            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null || director.Handler == null) return;

            Vector2 tricycle = director.Handler.transform.position;
            IReadOnlyList<StoryRideTicket> tickets = director.Tickets;
            for (int i = 0; i < tickets.Count; i++)
            {
                StoryRideTicket ticket = tickets[i];
                if (ticket.State != StoryRideState.Waiting || ticket.Npc == null) continue;

                Vector3 world = ticket.Npc.transform.position;
                Vector3 screen = cam.WorldToScreenPoint(world);
                Vector2 gui = new Vector2(screen.x / scale, (Screen.height - screen.y) / scale);
                bool behind = screen.z < 0f;
                bool onScreen = !behind && gui.x >= safe.x && gui.x <= safe.xMax && gui.y >= safe.y && gui.y <= safe.yMax;

                if (onScreen)
                {
                    if (showNameTags) GUI.Box(new Rect(gui.x - 60f, gui.y - 50f, 120f, 20f), ticket.Name);
                    continue;
                }
                if (!showOffscreenArrows) continue;

                Vector2 centre = safe.center;
                Vector2 direction = gui - centre;
                if (behind) direction = -direction;
                if (direction.sqrMagnitude < 0.01f) direction = Vector2.up;

                const float boxWidth = 150f;
                const float boxHeight = 22f;
                float halfW = safe.width * 0.5f - boxWidth * 0.5f - 8f;
                float halfH = safe.height * 0.5f - boxHeight * 0.5f - 60f; // keep clear of the top/bottom buttons
                float t = Mathf.Min(halfW / Mathf.Max(0.001f, Mathf.Abs(direction.x)),
                                    Mathf.Max(10f, halfH) / Mathf.Max(0.001f, Mathf.Abs(direction.y)));
                Vector2 edge = centre + direction * t;

                string arrow = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
                    ? (direction.x > 0f ? ">" : "<")
                    : (direction.y > 0f ? "v" : "^");
                float metres = Vector2.Distance(tricycle, world) / Mathf.Max(0.01f, director.WorldScale);
                GUI.Box(new Rect(edge.x - boxWidth * 0.5f, edge.y - boxHeight * 0.5f, boxWidth, boxHeight),
                    $"{arrow} {ticket.Name} {metres:0}m");
            }
        }

        // ---------------------------------------------------------------- End of day (fallback for DayRecapUI)

        private void DrawSummary(Rect safe)
        {
            StoryDayRecap recap = director.Recap;
            const float width = 360f;
            const float line = 22f;
            int lines = recap != null ? 5 : 2;
            float height = 40f + lines * line + 48f;
            Rect box = new Rect(safe.center.x - width * 0.5f, safe.center.y - height * 0.5f, width, height);
            GUI.Box(box, director.SummaryTitle);

            float cx = box.x + 16f, cw = width - 32f, cy = box.y + 30f;
            if (recap != null)
            {
                GUI.Label(new Rect(cx, cy, cw, line), recap.DayLabel); cy += line;
                GUI.Label(new Rect(cx, cy, cw, line), recap.Goal > 0 ? $"Money: P{recap.Earned} / P{recap.Goal}" : $"Money: P{recap.Earned}"); cy += line;
                GUI.Label(new Rect(cx, cy, cw, line), $"Passengers: {recap.Passengers}/{recap.MinPassengers}    Time: {StoryRideDirector.FormatTime(recap.TimeUsedSeconds)}"); cy += line;
                GUI.Label(new Rect(cx, cy, cw, line), "Rewards: " + DayRecapUI.RewardsText(recap, "P", "None")); cy += line;
                GUI.Label(new Rect(cx, cy, cw, line), recap.PangakoChange != 0 ? $"Pangako {recap.PangakoChange} (now {recap.Pangako})" : $"Pangako {recap.Pangako}"); cy += line;
            }
            else
            {
                GUI.Label(new Rect(cx, cy, cw, line * 2f), director.SummaryBody, wrapped); cy += line * 2f;
            }

            string button;
            switch (director.SummaryKind)
            {
                case DaySummaryKind.DayFailed: button = "Try again"; break;
                case DaySummaryKind.ChapterComplete: button = "Next chapter"; break;
                case DaySummaryKind.DayPassed: button = "Next day"; break;
                default: button = "OK"; break;
            }

            if (GUI.Button(new Rect(box.x + (width - 170f) * 0.5f, box.yMax - 42f, 170f, 30f), button))
            {
                if (director.CanContinueAfterSummary) director.ContinueAfterSummary();
                else director.ClearSummary();
            }
        }
    }
}
