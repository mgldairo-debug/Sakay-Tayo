using UnityEngine;
using SakayTayo.Passengers;
using SakayTayo.Save;
using SakayTayo.Story;

namespace SakayTayo
{
    public enum GameMode
    {
        /// <summary>Chapters, day goals, scripted story characters. No random passengers (by default).</summary>
        Story,
        /// <summary>Drive anywhere, random hail passengers (reservoir-sampled destinations, A* guidance), no goals.</summary>
        FreeRoam
    }

    /// <summary>Carries the chosen mode from the main menu into the game scene.</summary>
    public static class GameSession
    {
        public static GameMode Mode = GameMode.Story;

        /// <summary>
        /// True once a menu picked the mode. When you press Play directly in the game scene it is
        /// false, and the scene's GameModeController uses its "Mode When Played From Editor".
        /// </summary>
        public static bool ModeChosenByMenu;

        public static void Choose(GameMode mode)
        {
            Mode = mode;
            ModeChosenByMenu = true;
        }
    }

    /// <summary>
    /// [Story] One per game scene. Decides Story vs Free Roam before anything else starts and switches
    /// the right systems on or off. Both modes share the same map, tricycle, traffic, roaming NPCs,
    /// passenger handler, wallet and save file.
    ///
    ///                       Story                    Free Roam
    ///   Random passengers   off (optional on)        on
    ///   StoryRideDirector   on                       off
    ///   ChapterProgression  on (days, timer, goals)  off (progress is still loaded and saved untouched)
    ///   Fares go to         day goal + wallet        wallet
    ///
    /// Story riders are paid by the StoryRideDirector; this pays every other rider.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public class GameModeController : MonoBehaviour
    {
        public static GameModeController Instance { get; private set; }

        [Tooltip("Used when you press Play inside this scene. From the main menu, the button pressed decides.")]
        [SerializeField] private GameMode modeWhenPlayedFromEditor = GameMode.Story;

        [Header("Leave empty to find automatically")]
        [SerializeField] private TricyclePassengerHandler handler;
        [SerializeField] private PassengerSpawner randomPassengers;
        [SerializeField] private ChapterProgression progression;
        [SerializeField] private StoryRideDirector storyDirector;
        [SerializeField] private PlayerWallet wallet;

        [Header("Story mode")]
        [Tooltip("Also spawn random hail passengers during Story mode. Their fares count toward the day's goal and passenger count.")]
        [SerializeField] private bool randomPassengersInStory;

        [Header("Extra things that belong to one mode only (HUDs, debug panels...)")]
        [SerializeField] private Behaviour[] storyOnlyComponents = new Behaviour[0];
        [SerializeField] private Behaviour[] freeRoamOnlyComponents = new Behaviour[0];
        [SerializeField] private GameObject[] storyOnlyObjects = new GameObject[0];
        [SerializeField] private GameObject[] freeRoamOnlyObjects = new GameObject[0];

        public GameMode Mode { get; private set; }
        public bool IsStory => Mode == GameMode.Story;
        public bool RandomPassengersInStory => randomPassengersInStory;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("Only one GameModeController should exist in a scene.", this);
                enabled = false;
                return;
            }
            Instance = this;

            Mode = GameSession.ModeChosenByMenu ? GameSession.Mode : modeWhenPlayedFromEditor;
            GameSession.Mode = Mode;

            ResolveReferences();
            ApplyMode();
            Debug.Log($"[GameMode] {Mode}" + (Mode == GameMode.Story && randomPassengersInStory ? " (with random passengers)" : ""), this);
        }

        private void OnEnable()
        {
            if (handler != null) handler.RiderDelivered += OnRiderDelivered;
        }

        private void OnDisable()
        {
            if (handler != null) handler.RiderDelivered -= OnRiderDelivered;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (handler == null) handler = FindFirstObjectByType<TricyclePassengerHandler>();
            if (randomPassengers == null) randomPassengers = FindFirstObjectByType<PassengerSpawner>();
            if (progression == null) progression = FindFirstObjectByType<ChapterProgression>();
            if (storyDirector == null) storyDirector = FindFirstObjectByType<StoryRideDirector>();
            if (wallet == null) wallet = FindFirstObjectByType<PlayerWallet>();
        }

        private void ApplyMode()
        {
            bool story = Mode == GameMode.Story;

            // Disabled before their Start/Update ever run (this script runs first), so Free Roam never
            // starts a day timer and Story never spawns a random passenger.
            if (randomPassengers != null) randomPassengers.enabled = !story || randomPassengersInStory;
            if (progression != null) progression.enabled = story;
            if (storyDirector != null) storyDirector.enabled = story;

            if (story && storyDirector == null)
                Debug.LogError("[GameMode] Story mode, but there is no StoryRideDirector in the scene.", this);

            SetAll(storyOnlyComponents, story);
            SetAll(freeRoamOnlyComponents, !story);
            SetAll(storyOnlyObjects, story);
            SetAll(freeRoamOnlyObjects, !story);
        }

        /// <summary>Pays every rider that is not a story character (story riders are paid by the StoryRideDirector).</summary>
        private void OnRiderDelivered(PassengerRideData rider, int paidFare)
        {
            if (rider == null || rider.IsScripted) return;

            if (Mode == GameMode.Story && progression != null && progression.isActiveAndEnabled && progression.DayActive)
                progression.RegisterFare(paidFare, 0);   // counts toward the day goal AND pays the wallet
            else if (wallet != null && paidFare > 0)
                wallet.Earn(paidFare);
        }

        private static void SetAll(Behaviour[] items, bool on)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null) items[i].enabled = on;
        }

        private static void SetAll(GameObject[] items, bool on)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null) items[i].SetActive(on);
        }
    }
}
