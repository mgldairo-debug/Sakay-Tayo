using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SakayTayo.Story;

namespace SakayTayo.UI
{
    /// <summary>
    /// Shows YOUR end-of-day recap canvases (the "HULOG MEETS" / "HULOG FAILED" panels) when a story
    /// day ends, fills in Time / Money / Rewards, and wires their button to Next day / Try again.
    ///
    /// Setup: put this on the canvas that holds both panels (an object that stays active). Drag each
    /// panel into Root, its value texts into Time / Money / Rewards, and its button into Button.
    /// Every text is optional. With no Failed panel assigned, the Passed panel is used for both.
    /// While this is in the scene, StoryHUD's grey end-of-day box is not drawn.
    /// </summary>
    [DisallowMultipleComponent]
    public class DayRecapUI : MonoBehaviour
    {
        [Serializable]
        public class RecapPanel
        {
            [Tooltip("The whole panel (shown/hidden).")]
            public GameObject root;
            [Tooltip("Optional. Only changed if assigned (your art may already have the title).")]
            public TMP_Text title;
            public TMP_Text time;
            public TMP_Text money;
            public TMP_Text rewards;
            [Tooltip("Optional extra value: '3/3'.")]
            public TMP_Text passengers;
            [Tooltip("Optional extra line: day name, Pangako change.")]
            public TMP_Text details;
            public Button button;
            [Tooltip("Optional. Only changed if assigned.")]
            public TMP_Text buttonLabel;
        }

        public enum TimeShows { TimeUsed, TimeLeft }

        [SerializeField] private RecapPanel passedPanel = new RecapPanel();
        [SerializeField] private RecapPanel failedPanel = new RecapPanel();
        [Tooltip("Optional dark overlay behind the panel.")]
        [SerializeField] private GameObject backdrop;

        [Header("Titles (used only if a panel has a Title text)")]
        [SerializeField] private string dayPassedTitle = "DAY COMPLETE";
        [SerializeField] private string chapterTitle = "CHAPTER COMPLETE";
        [SerializeField] private string storyTitle = "STORY COMPLETE";
        [SerializeField] private string failedTitle = "GOAL MISSED";
        [SerializeField] private string timeUpTitle = "TIME'S UP";

        [Header("Button labels (used only if a panel has a Button Label)")]
        [SerializeField] private string nextDayLabel = "NEXT DAY";
        [SerializeField] private string nextChapterLabel = "NEXT CHAPTER";
        [SerializeField] private string retryLabel = "TRY AGAIN";
        [SerializeField] private string okLabel = "OK";

        [Header("Format")]
        [Tooltip("Use 'P' if your font has no peso sign.")]
        [SerializeField] private string currency = "₱";
        [Tooltip("Money shows '₱160 / ₱150' instead of just '₱160'.")]
        [SerializeField] private bool showGoalInMoney = true;
        [SerializeField] private TimeShows timeShows = TimeShows.TimeUsed;
        [SerializeField] private string noRewardsText = "None";

        private StoryRideDirector director;
        private DaySummaryKind shownKind = DaySummaryKind.None;
        private bool listening;

        private void OnEnable()
        {
            HudFlags.RegisterRecapPanel(this, true);
            if (!listening)
            {
                listening = true;
                if (passedPanel.button != null) passedPanel.button.onClick.AddListener(OnButton);
                if (failedPanel.button != null && failedPanel.button != passedPanel.button) failedPanel.button.onClick.AddListener(OnButton);
            }
        }

        private void OnDisable()
        {
            HudFlags.RegisterRecapPanel(this, false);
            if (listening)
            {
                listening = false;
                if (passedPanel.button != null) passedPanel.button.onClick.RemoveListener(OnButton);
                if (failedPanel.button != null && failedPanel.button != passedPanel.button) failedPanel.button.onClick.RemoveListener(OnButton);
            }
        }

        private void Start()
        {
            director = FindFirstObjectByType<StoryRideDirector>();
            HideAll();
        }

        private void Update()
        {
            DaySummaryKind kind = director != null && director.isActiveAndEnabled ? director.SummaryKind : DaySummaryKind.None;
            if (kind == shownKind) return;
            shownKind = kind;

            if (kind == DaySummaryKind.None || director.Recap == null) HideAll();
            else Show(director.Recap);
        }

        private void HideAll()
        {
            UiShow.Set(this, passedPanel.root, false);
            UiShow.Set(this, failedPanel.root, false);
            UiShow.Set(this, backdrop, false);
        }

        private void Show(StoryDayRecap recap)
        {
            bool useFailed = !recap.Passed && failedPanel.root != null;
            RecapPanel panel = useFailed ? failedPanel : passedPanel;
            RecapPanel other = useFailed ? passedPanel : failedPanel;
            if (other.root != panel.root) UiShow.Set(this, other.root, false);
            UiShow.Set(this, backdrop, true);
            UiShow.Set(this, panel.root, true);

            string title;
            string buttonText;
            switch (recap.Kind)
            {
                case DaySummaryKind.DayPassed: title = dayPassedTitle; buttonText = nextDayLabel; break;
                case DaySummaryKind.ChapterComplete: title = chapterTitle; buttonText = nextChapterLabel; break;
                case DaySummaryKind.StoryComplete: title = storyTitle; buttonText = okLabel; break;
                default: title = recap.OutOfTime ? timeUpTitle : failedTitle; buttonText = retryLabel; break;
            }

            float seconds = timeShows == TimeShows.TimeLeft && recap.TimeLimitSeconds > 0f
                ? recap.TimeLimitSeconds - recap.TimeUsedSeconds
                : recap.TimeUsedSeconds;
            string money = showGoalInMoney && recap.Goal > 0
                ? $"{currency}{recap.Earned} / {currency}{recap.Goal}"
                : $"{currency}{recap.Earned}";
            string details = recap.DayLabel +
                             (recap.PangakoChange != 0 ? $"\nPangako {recap.PangakoChange} (now {recap.Pangako})" : "");

            UiShow.SetText(panel.title, title);
            UiShow.SetText(panel.time, StoryRideDirector.FormatTime(seconds));
            UiShow.SetText(panel.money, money);
            UiShow.SetText(panel.rewards, RewardsText(recap, currency, noRewardsText));
            UiShow.SetText(panel.passengers, $"{recap.Passengers}/{recap.MinPassengers}");
            UiShow.SetText(panel.details, details);
            UiShow.SetText(panel.buttonLabel, buttonText);
        }

        private void OnButton()
        {
            if (director == null) return;
            if (director.CanContinueAfterSummary) director.ContinueAfterSummary();
            else director.ClearSummary();
        }

        /// <summary>"Family Photo, Tips ₱5" / "None". Story gifts and tips earned that day.</summary>
        public static string RewardsText(StoryDayRecap recap, string currency, string none)
        {
            if (recap == null) return none;
            var parts = new List<string>(recap.Gifts);
            if (recap.Tips > 0) parts.Add($"Tips {currency}{recap.Tips}");
            return parts.Count > 0 ? string.Join(", ", parts) : none;
        }
    }
}
