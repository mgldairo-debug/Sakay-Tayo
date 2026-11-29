using TMPro;
using UnityEngine;
using SakayTayo.Story;

namespace SakayTayo.UI
{
    /// <summary>
    /// Fills YOUR objective panel (e.g. a box under the money counter) with today's story goal.
    /// Every text is optional: assign only the ones your panel has.
    ///
    ///   Day Text         "Ch.1 Talo - Day 1/1"
    ///   Objective Text   "Pick up Aling Nena" / "Bring Aling Nena to Market"
    ///   Money Text       "₱30 / ₱150"   (just "₱30" on a day with no money goal)
    ///   Passengers Text  "1/3"
    ///   Time Text        "4:05" left    (No Timer Text on a day without a timer)
    ///   Progress Text    all of it in one line, if you prefer a single label
    ///
    /// The panel hides itself in Free Roam, between days and while the day recap is open.
    /// While this is in the scene, StoryHUD's grey objective box is not drawn.
    /// Put this script on the HUD canvas (or on the panel itself; both work).
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryObjectiveUI : MonoBehaviour
    {
        [Tooltip("The panel to show/hide. Leave empty if this script sits on the panel.")]
        [SerializeField] private GameObject panel;

        [Header("Texts (all optional)")]
        [SerializeField] private TMP_Text dayText;
        [SerializeField] private TMP_Text objectiveText;
        [SerializeField] private TMP_Text moneyText;
        [SerializeField] private TMP_Text passengersText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text progressText;

        [Header("Setup warning (optional, shows ride data problems in red)")]
        [SerializeField] private GameObject warningRoot;
        [SerializeField] private TMP_Text warningText;

        [Header("Format")]
        [Tooltip("Use 'P' if your font has no peso sign.")]
        [SerializeField] private string currency = "₱";
        [SerializeField] private string noTimerText = "";
        [SerializeField] private bool hideDuringRecap = true;
        [SerializeField, Min(0.02f)] private float refreshSeconds = 0.1f;

        private StoryRideDirector director;
        private float nextRefresh;

        private void OnEnable()
        {
            HudFlags.RegisterObjectivePanel(this, true);
            HudFlags.RegisterSetupWarning(this, warningText != null);
        }

        private void OnDisable()
        {
            HudFlags.RegisterObjectivePanel(this, false);
            HudFlags.RegisterSetupWarning(this, false);
        }

        private void Start()
        {
            director = FindFirstObjectByType<StoryRideDirector>();
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshSeconds;
            Refresh();
        }

        public void Refresh()
        {
            ChapterProgression progression = director != null ? director.Progression : null;
            bool running = director != null && director.isActiveAndEnabled && progression != null &&
                           (progression.DayActive || progression.GameFinished);
            bool show = running && !(hideDuringRecap && director.SummaryKind != DaySummaryKind.None);

            UiShow.Set(this, panel, show);
            UiShow.Set(this, warningRoot, running && director.HasSetupProblems);
            if (running) UiShow.SetText(warningText, director.SetupProblemSummary);
            if (!show) return;

            string money = progression.CurrentDay != null && director.DayGoal > 0
                ? director.MoneyProgressText(currency)
                : $"{currency}{progression.EarnedToday}";
            string passengers = director.PassengerProgressText;
            string time = director.DayHasTimer ? director.TimeLeftText : noTimerText;

            UiShow.SetText(dayText, director.ShortDayLabel);
            UiShow.SetText(objectiveText, director.ObjectiveText);
            UiShow.SetText(moneyText, money);
            UiShow.SetText(passengersText, passengers);
            UiShow.SetText(timeText, time);
            UiShow.SetText(progressText, $"{money}   {passengers} pax" + (time.Length > 0 ? $"   {time}" : ""));
        }
    }
}
