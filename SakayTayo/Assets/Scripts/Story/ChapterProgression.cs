using System;
using System.Collections.Generic;
using UnityEngine;
using SakayTayo.Save;

namespace SakayTayo.Story
{
    /// <summary>
    /// The gate between chapters. Tracks the current chapter/day, today's earnings and the Pangako meter.
    /// A day only counts when the goal is met; missing it repeats the day (money kept, Pangako drops).
    /// Fares must be reported through RegisterFare so the goal and the wallet never disagree.
    /// Free Roam does not touch this component.
    /// </summary>
    [DisallowMultipleComponent]
    public class ChapterProgression : MonoBehaviour
    {
        [SerializeField] private ChapterData[] chapters;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private bool autoStartDay = true;

        public int ChapterIndex { get; private set; }
        public int DayIndex { get; private set; }
        public int EarnedToday { get; private set; }
        public int PassengersToday { get; private set; }
        public float SecondsLeft { get; private set; }
        public int Pangako { get; private set; } = 50;   // 0-100, the family photo
        public bool DayActive { get; private set; }
        public bool GameFinished { get; private set; }

        public const int PangakoMax = 100;
        public const int PangakoMissPenalty = 5;

        public event Action<ChapterData, DayPlan> DayStarted;
        public event Action<ChapterData> DayPassed;
        public event Action<ChapterData> DayFailed;
        public event Action<ChapterData> ChapterCompleted;
        public event Action GameCompleted;

        public ChapterData CurrentChapter => chapters != null && ChapterIndex < chapters.Length ? chapters[ChapterIndex] : null;
        public DayPlan CurrentDay
        {
            get
            {
                var c = CurrentChapter;
                return c != null && c.days != null && DayIndex < c.days.Length ? c.days[DayIndex] : null;
            }
        }
        public bool UpgradesUnlocked => CurrentChapter != null && CurrentChapter.upgradesUnlocked;
        public bool GoalMet => CurrentDay != null && EarnedToday >= CurrentDay.goalPesos && PassengersToday >= CurrentDay.minPassengers;

        // [Story] IDs of today's scripted rides that were already delivered and paid. Saved in the
        // Talaan, so quitting mid-day and loading never replays (or double-pays) a story ride.
        private readonly HashSet<string> completedRides = new HashSet<string>();
        public int CompletedRideCount => completedRides.Count;
        public bool IsRideCompleted(string rideId) => !string.IsNullOrEmpty(rideId) && completedRides.Contains(rideId);

        private void Awake()
        {
            if (wallet == null) wallet = GetComponent<PlayerWallet>();
            if (wallet == null) wallet = FindFirstObjectByType<PlayerWallet>(); // [Story] wallet may live on another object
        }

        private void Start()
        {
            if (autoStartDay && !DayActive && !GameFinished) StartDay();
        }

        private void Update()
        {
            if (!DayActive || CurrentDay == null || CurrentDay.timeLimitSeconds <= 0f) return;
            SecondsLeft -= Time.deltaTime;
            if (SecondsLeft <= 0f) EndDay();
        }

        public void StartDay()
        {
            var day = CurrentDay;
            if (day == null) return;
            EarnedToday = 0;
            PassengersToday = 0;
            SecondsLeft = day.timeLimitSeconds;
            completedRides.Clear();                 // [Story] a (re)started day replays all its rides
            StoryProgress.Chapter = ChapterIndex + 1; // [Story] dialogue lookup uses 1-based chapters
            DayActive = true;
            DayStarted?.Invoke(CurrentChapter, day);
        }

        /// <summary>Call when a passenger is delivered. Pays the wallet AND counts toward the goal.</summary>
        public void RegisterFare(int fare, int tip)
        {
            if (!DayActive) return;
            int total = Mathf.Max(0, fare) + Mathf.Max(0, tip);
            if (wallet != null) wallet.Earn(total);
            else Debug.LogWarning($"{name}: ChapterProgression has no PlayerWallet; P{total} counted for the goal but not added to money.", this);
            EarnedToday += total;
            PassengersToday++;
        }

        /// <summary>
        /// [Story] Pays a scripted story ride. Refuses (returns false, pays nothing) if the day is not
        /// running, the ID is not one of today's rides, or that ride was already paid.
        /// </summary>
        public bool RegisterStoryFare(string rideId, int fare, int tip)
        {
            if (!DayActive || string.IsNullOrEmpty(rideId)) return false;
            if (CurrentChapter == null || !CurrentChapter.HasRideId(DayIndex, rideId)) return false;
            if (!completedRides.Add(rideId)) return false; // already paid: never pay twice

            RegisterFare(fare, tip);
            return true;
        }

        /// <summary>Back to a brand new game: Chapter 1, Day 1, full reset of today's progress and Pangako.</summary>
        public void ResetAll()
        {
            ChapterIndex = 0;
            DayIndex = 0;
            EarnedToday = 0;
            PassengersToday = 0;
            SecondsLeft = 0f;
            Pangako = 50;
            GameFinished = false;
            DayActive = false;
            StartDay();
        }

        public void AdjustPangako(int delta)
        {
            Pangako = Mathf.Clamp(Pangako + delta, 0, PangakoMax);
        }

        /// <summary>[Story] Number of chapters in the list (for DevOverlay's chapter buttons).</summary>
        public int ChapterCount => chapters != null ? chapters.Length : 0;

        /// <summary>
        /// [Story] Developer / presenter shortcut: start this chapter and day right now. Today's progress is
        /// dropped (no Pangako penalty, money kept). Used by DevOverlay's Restart / Next day / Ch.N buttons.
        /// </summary>
        public void DebugJumpTo(int chapterIndex, int dayIndex)
        {
            if (chapters == null || chapters.Length == 0) return;

            ChapterIndex = Mathf.Clamp(chapterIndex, 0, chapters.Length - 1);
            ChapterData chapter = CurrentChapter;
            int lastDay = chapter != null && chapter.days != null ? Mathf.Max(0, chapter.days.Length - 1) : 0;
            DayIndex = Mathf.Clamp(dayIndex, 0, lastDay);
            GameFinished = false;
            DayActive = false;
            StartDay();
        }

        /// <summary>Ends the day (timer ran out, or the player chose to go home) and checks the goal.</summary>
        public void EndDay()
        {
            if (!DayActive) return;
            DayActive = false;
            ChapterData chapter = CurrentChapter;

            if (!GoalMet)
            {
                AdjustPangako(-PangakoMissPenalty);
                DayFailed?.Invoke(chapter);   // same day will be replayed
                return;
            }

            DayIndex++;
            if (DayIndex < chapter.days.Length)
            {
                DayPassed?.Invoke(chapter);
                return;
            }

            ChapterCompleted?.Invoke(chapter);
            ChapterIndex++;
            DayIndex = 0;
            if (ChapterIndex >= chapters.Length)
            {
                GameFinished = true;
                GameCompleted?.Invoke();
            }
        }

        // ---------------------------------------------------------------- Save support

        public void Capture(PlayerSaveData data)
        {
            data.chapterIndex = ChapterIndex;
            data.dayIndex = DayIndex;
            data.pangako = Pangako;

            // [Story] Between days (after EndDay, before StartDay) the indices already point at the NEXT
            // day (or the same day again after a miss), but EarnedToday etc. still hold the old day.
            // Save that day as "not started yet" so loading does not begin it with yesterday's earnings.
            if (DayActive)
            {
                data.earnedToday = EarnedToday;
                data.passengersToday = PassengersToday;
                data.secondsLeft = SecondsLeft;
                data.storyRidesDoneToday = new List<string>(completedRides);
            }
            else
            {
                data.earnedToday = 0;
                data.passengersToday = 0;
                data.secondsLeft = CurrentDay != null ? CurrentDay.timeLimitSeconds : 0f;
                data.storyRidesDoneToday = new List<string>();
            }
        }

        /// <summary>Restores state, clamping everything (never trust the file).</summary>
        public void Apply(PlayerSaveData data)
        {
            int maxChapter = chapters != null ? chapters.Length : 0;
            ChapterIndex = Mathf.Clamp(data.chapterIndex, 0, maxChapter);
            GameFinished = ChapterIndex >= maxChapter && maxChapter > 0;

            var chapter = CurrentChapter;
            int maxDay = chapter != null ? chapter.days.Length - 1 : 0;
            DayIndex = Mathf.Clamp(data.dayIndex, 0, Mathf.Max(0, maxDay));

            EarnedToday = Mathf.Max(0, data.earnedToday);
            PassengersToday = Mathf.Max(0, data.passengersToday);
            Pangako = Mathf.Clamp(data.pangako, 0, PangakoMax);

            var day = CurrentDay;
            SecondsLeft = day != null ? Mathf.Clamp(data.secondsLeft, 0f, day.timeLimitSeconds) : 0f;

            // [Story] Restore today's finished story rides. Only IDs that really belong to today's
            // rides are accepted (input validation: a hand-edited or stale list is filtered, not trusted).
            completedRides.Clear();
            if (data.storyRidesDoneToday != null && chapter != null)
            {
                foreach (string rideId in data.storyRidesDoneToday)
                    if (chapter.HasRideId(DayIndex, rideId)) completedRides.Add(rideId);
            }
            // Delivered rides are also counted passengers, so the count can never be lower.
            PassengersToday = Mathf.Max(PassengersToday, completedRides.Count);
            StoryProgress.Chapter = Mathf.Min(ChapterIndex, Mathf.Max(0, maxChapter - 1)) + 1;

            DayActive = day != null && !GameFinished;
            if (DayActive) DayStarted?.Invoke(chapter, day);
        }
    }
}
