using UnityEngine;
using SakayTayo.Save;

namespace SakayTayo.Story
{
    /// <summary>
    /// Test panel for chapters (bottom-centre). Lets you play through the story rules with buttons
    /// instead of real passengers. Delete this script once real deliveries call RegisterFare.
    /// </summary>
    public class ChapterDebugHUD : MonoBehaviour
    {
        [SerializeField] private ChapterProgression progression;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private int testFare = 35;
        [SerializeField] private int testTip = 5;

        private string lastEvent = "";

        private void Awake()
        {
            if (progression == null) progression = GetComponent<ChapterProgression>();
            if (wallet == null) wallet = GetComponent<PlayerWallet>();
        }

        private void OnEnable()
        {
            progression.DayStarted += (c, d) => lastEvent = $"Day started: {c.displayName} - {d.title}";
            progression.DayPassed += c => lastEvent = "DAY PASSED. Press Start next day.";
            progression.DayFailed += c => lastEvent = "GOAL MISSED. Day repeats, Pangako -5.";
            progression.ChapterCompleted += c => lastEvent = $"CHAPTER COMPLETE: {c.displayName}!";
            progression.GameCompleted += () => lastEvent = "GAME COMPLETE.";
        }

        private void OnGUI()
        {
            float w = 420f;
            GUILayout.BeginArea(new Rect((Screen.width - w) / 2f, Screen.height - 330f, w, 320f), GUI.skin.box);

            var ch = progression.CurrentChapter;
            var day = progression.CurrentDay;

            if (progression.GameFinished || ch == null || day == null)
            {
                GUILayout.Label("No active chapter (game finished or chapters list is empty).");
            }
            else
            {
                GUILayout.Label($"CHAPTER {progression.ChapterIndex + 1}: {ch.displayName}   Day {progression.DayIndex + 1}/{ch.days.Length}");
                GUILayout.Label($"Earned today: P{progression.EarnedToday} / P{day.goalPesos}    Passengers: {progression.PassengersToday} / {day.minPassengers}");
                GUILayout.Label($"Time left: {(day.timeLimitSeconds > 0 ? progression.SecondsLeft.ToString("0") + "s" : "no timer")}    Pangako: {progression.Pangako}/100    Upgrades: {(progression.UpgradesUnlocked ? "OPEN" : "LOCKED")}");
                GUILayout.Label($"Goal met: {progression.GoalMet}    Money: P{wallet.Balance}");
            }
            GUILayout.Label(lastEvent);

            if (GUILayout.Button($"Deliver a passenger (fare P{testFare} + tip P{testTip})")) progression.RegisterFare(testFare, testTip);
            if (GUILayout.Button("Go home: END DAY and check goal")) progression.EndDay();
            if (GUILayout.Button("Start next day")) progression.StartDay();
            if (GUILayout.Button("Pangako -10 (temptation test)")) progression.AdjustPangako(-10);

            GUILayout.EndArea();
        }
    }
}
