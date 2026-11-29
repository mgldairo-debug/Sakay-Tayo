using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using SakayTayo.Passengers;
using SakayTayo.Save;
using SakayTayo.Vehicle;

namespace SakayTayo.Story
{
    public enum StoryRideState
    {
        /// <summary>Later in the day; the character is not out yet.</summary>
        Locked,
        /// <summary>The character is standing at their spot, waiting for Del.</summary>
        Waiting,
        /// <summary>In the tricycle.</summary>
        Riding,
        /// <summary>Dropped off and paid (or already done in the loaded save).</summary>
        Delivered,
        /// <summary>Set up wrong (no character, unknown destination, no NPC). Shown on screen, skipped.</summary>
        Broken
    }

    /// <summary>One of today's story rides at runtime. Also stored in PassengerRideData.Tag while aboard.</summary>
    public sealed class StoryRideTicket
    {
        public string Id;
        public int Index;
        public StoryRide Ride;
        public StoryCharacter Character;
        public StoryRideState State;
        public Destination Destination;
        public StoryPassenger Npc;
        public Vector3 PickupPosition;
        public int Fare;
        public int Tip;
        /// <summary>This character's Nth ride in the chapter (0-based), for automatic conversation picking.</summary>
        public int Occurrence;
        public PassengerRideData Rider;
        public string Problem;

        public string Name => Character != null ? Character.displayName : "(no character)";
        public string DestinationName => Destination != null ? Destination.displayName : (Ride != null ? Ride.destination : "?");
    }

    public enum DaySummaryKind { None, DayPassed, DayFailed, ChapterComplete, StoryComplete }

    /// <summary>Everything a day-recap screen needs, captured the moment the day ends.</summary>
    public sealed class StoryDayRecap
    {
        public DaySummaryKind Kind;
        public string ChapterName = "";
        public string DayLabel = "";
        public int Earned;
        public int Goal;
        public int Passengers;
        public int MinPassengers;
        public int Tips;
        public readonly List<string> Gifts = new List<string>();
        public float TimeUsedSeconds;
        public float TimeLimitSeconds;
        public bool OutOfTime;
        public int PangakoChange;
        public int Pangako;
        public bool Passed => Kind == DaySummaryKind.DayPassed || Kind == DaySummaryKind.ChapterComplete || Kind == DaySummaryKind.StoryComplete;
    }

    /// <summary>
    /// [Story] Runs Story mode's scripted passengers on top of the existing passenger system.
    ///
    ///  - On every day start (ChapterProgression.DayStarted) it reads that day's StoryRides from the
    ///    ChapterData asset and gets the story characters ready. They stand idle at their spots.
    ///  - Pressing E near a waiting character (slow, with a free seat) boards them through
    ///    TricyclePassengerHandler, so route guidance, collision penalties and drop-off are the same
    ///    code as random passengers. Their pickup conversation plays in the DialogueBox.
    ///  - On drop-off it pays the fare (+ tip) through ChapterProgression.RegisterStoryFare (wallet and
    ///    day goal, never twice), plays the drop-off conversation and brings out the next character.
    ///  - When every ride of the day is delivered it ends the day and fills <see cref="Recap"/> for
    ///    the recap screen (DayRecapUI, or StoryHUD's fallback panel).
    ///  - A day whose rides are not all set up correctly NEVER ends by itself: the problem is shown on
    ///    screen (SetupProblems) instead of failing the player.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryRideDirector : MonoBehaviour, IPickupProvider
    {
        [Header("References (leave empty to find automatically)")]
        [SerializeField] private ChapterProgression progression;
        [SerializeField] private TricyclePassengerHandler handler;
        [SerializeField] private GameSaveController saveController;
        [Tooltip("Only read for its fare formula (base fare, per unit, minimum) when a ride's fare is 0.")]
        [SerializeField] private FareMatrix fareMatrix;
        [Tooltip("Optional. Used only for a character that has no StoryPassenger placed in the scene; " +
                 "it is spawned at the ride's Pickup Spot.")]
        [SerializeField] private StoryPassenger npcPrefab;

        [Header("Rides")]
        [Tooltip("How many story rides may be in progress at once (waiting + aboard). 1 = strictly one after " +
                 "another: the next character appears only after the previous one is dropped off. Raise it " +
                 "(up to the tricycle capacity) to let the player carry several at once.")]
        [SerializeField, Min(1)] private int maxActiveRides = 1;
        [Tooltip("How close the tricycle must be to a waiting character to pick them up. 0 = the handler's Hail Range.")]
        [SerializeField, Min(0f)] private float pickupRange = 0f;

        [Header("Flow")]
        [Tooltip("Play the day's opening story beats (Liza at home, Bossing Dado...) when a day starts fresh.")]
        [SerializeField] private bool playOpeningBeats = true;
        [Tooltip("End the day (and check its goal) as soon as every story ride of the day has been delivered.")]
        [SerializeField] private bool endDayWhenAllRidesDone = true;
        [Tooltip("Freeze driving while the end-of-day recap is on screen.")]
        [SerializeField] private bool lockDrivingDuringRecap = true;
        [Tooltip("Write the Talaan after every story drop-off and at the end of each day.")]
        [SerializeField] private bool saveAfterProgress = true;
        [Tooltip("Print the day's rides, fares and which conversations they will use to the Console.")]
        [SerializeField] private bool logDaySetup = true;

        private struct PendingDialogue
        {
            public StoryCharacter character;
            public string label;
            public DialogueMoment moment;
            public int chapter;
            public int occurrence;
            public Action done;
        }

        private readonly List<StoryRideTicket> tickets = new List<StoryRideTicket>();
        private readonly Dictionary<StoryCharacter, StoryPassenger> npcByCharacter = new Dictionary<StoryCharacter, StoryPassenger>();
        private readonly Queue<PendingDialogue> pendingDialogues = new Queue<PendingDialogue>();
        private readonly List<string> setupProblems = new List<string>();
        private readonly List<string> giftsToday = new List<string>();

        private TricycleInput driveInput;
        private TricycleController tricycleController;
        private Destination[] sceneDestinations;
        private Coroutine dialogueRoutine;
        private bool npcRegistryBuilt;
        private bool dayDirty;
        private bool saveRequested;
        private bool completionCheckRequested;
        private bool subscribed;
        private bool warnedNoDialogueBox;
        private bool dialogueLock;
        private bool locksApplied;
        private string lastBeatDayKey;
        private int tipsToday;
        private float elapsedToday;

        // Copied at day start: after EndDay the progression already points at the next day.
        private string dayLabel = "";
        private string shortDayLabel = "";
        private string chapterName = "";
        private int dayGoal;
        private int dayMinPassengers;
        private float dayTimeLimit;

        // ---------------------------------------------------------------- Public read-outs (HUDs)

        public IReadOnlyList<StoryRideTicket> Tickets => tickets;
        public StoryRideTicket CurrentCandidate { get; private set; }
        public ChapterProgression Progression => progression;
        public TricyclePassengerHandler Handler => handler;
        public bool IsDialogueRunning => dialogueRoutine != null;
        public float PickupRange => pickupRange > 0f ? pickupRange : (handler != null ? Mathf.Max(0.5f, handler.hailRange) : 8f);
        public float WorldScale => tricycleController != null ? tricycleController.WorldScale : 1f;
        /// <summary>"Chapter 1: Talo - Day 1/1"</summary>
        public string DayLabel => dayLabel;
        /// <summary>"Ch.1 Talo - Day 1/1"</summary>
        public string ShortDayLabel => shortDayLabel;
        public int DayGoal => dayGoal;
        public int DayMinPassengers => dayMinPassengers;
        public bool DayHasTimer => dayTimeLimit > 0f;

        /// <summary>
        /// Things wrong with today's ride data (unknown destination, missing NPC, too few rides for the
        /// goal...). While this is not empty the day never ends by itself; the HUD shows the first one.
        /// </summary>
        public IReadOnlyList<string> SetupProblems => setupProblems;
        public bool HasSetupProblems => setupProblems.Count > 0;
        public string SetupProblemSummary =>
            setupProblems.Count == 0 ? "" :
            setupProblems.Count == 1 ? "Setup problem: " + setupProblems[0] :
            $"Setup problem: {setupProblems[0]} (+{setupProblems.Count - 1} more, see Console)";

        public DaySummaryKind SummaryKind { get; private set; }
        public string SummaryTitle { get; private set; } = "";
        public string SummaryBody { get; private set; } = "";
        /// <summary>Numbers of the day that just ended (null before the first day ends).</summary>
        public StoryDayRecap Recap { get; private set; }
        public bool CanContinueAfterSummary =>
            SummaryKind != DaySummaryKind.None && SummaryKind != DaySummaryKind.StoryComplete &&
            progression != null && !progression.DayActive && !progression.GameFinished;

        /// <summary>The first ticket riding, else the first waiting, for the "Next:" objective line.</summary>
        public StoryRideTicket CurrentObjective
        {
            get
            {
                for (int i = 0; i < tickets.Count; i++)
                    if (tickets[i].State == StoryRideState.Riding) return tickets[i];
                for (int i = 0; i < tickets.Count; i++)
                    if (tickets[i].State == StoryRideState.Waiting) return tickets[i];
                return null;
            }
        }

        /// <summary>"Pick up Aling Nena" / "Bring Aling Nena to Market" / "All rides done!" ...</summary>
        public string ObjectiveText
        {
            get
            {
                if (progression == null) return "";
                if (progression.GameFinished) return "Story complete!";
                if (!progression.DayActive) return SummaryKind == DaySummaryKind.None ? "" : "Day over";

                StoryRideTicket objective = CurrentObjective;
                if (objective == null)
                {
                    if (tickets.Count == 0) return "No story passengers today";
                    return HasSetupProblems ? "Fix the ride setup (see warning)" : "All rides done!";
                }
                return objective.State == StoryRideState.Riding
                    ? $"Bring {objective.Name} to {objective.DestinationName}"
                    : $"Pick up {objective.Name}";
            }
        }

        /// <summary>"P30 / P150" (or "" when the day has no money goal).</summary>
        public string MoneyProgressText(string currency = "P") =>
            progression == null || dayGoal <= 0 ? "" : $"{currency}{progression.EarnedToday} / {currency}{dayGoal}";

        /// <summary>"1/3"</summary>
        public string PassengerProgressText => progression == null ? "" : $"{progression.PassengersToday}/{dayMinPassengers}";

        /// <summary>"4:05" left on the day's timer, or "" when the day has no timer.</summary>
        public string TimeLeftText
        {
            get
            {
                if (progression == null || !DayHasTimer || !progression.DayActive) return "";
                return FormatTime(progression.SecondsLeft);
            }
        }

        public static string FormatTime(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            return $"{Mathf.FloorToInt(seconds / 60f)}:{Mathf.FloorToInt(seconds % 60f):00}";
        }

        // ---------------------------------------------------------------- Unity

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
            // If the day was already running before this was enabled, set it up on the next Update.
            if (progression != null && progression.DayActive) dayDirty = true;
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (dialogueRoutine != null) StopCoroutine(dialogueRoutine); // disabling a component does not stop its coroutines
            dialogueRoutine = null;
            dialogueLock = false;
            ClearDay();
            ClearSummaryState();
            ApplyLocks(forceUnlock: true);
        }

        private void Update()
        {
            if (saveRequested)
            {
                saveRequested = false;
                if (saveAfterProgress && saveController != null) saveController.Save();
            }

            if (dayDirty) BuildDay();
            if (progression != null && progression.DayActive) elapsedToday += Time.deltaTime; // stops while paused
            if (completionCheckRequested)
            {
                completionCheckRequested = false;
                CheckDayComplete();
            }
            UpdateCandidate();
        }

        // ---------------------------------------------------------------- Setup

        private void ResolveReferences()
        {
            if (progression == null) progression = FindFirstObjectByType<ChapterProgression>();
            if (handler == null) handler = FindFirstObjectByType<TricyclePassengerHandler>();
            if (saveController == null) saveController = FindFirstObjectByType<GameSaveController>();
            if (fareMatrix == null) fareMatrix = FindFirstObjectByType<FareMatrix>();
            if (handler != null)
            {
                if (driveInput == null) driveInput = handler.GetComponent<TricycleInput>();
                if (tricycleController == null) tricycleController = handler.GetComponent<TricycleController>();
            }

            if (progression == null)
                Debug.LogError("StoryRideDirector: no ChapterProgression in the scene. Story mode cannot run.", this);
            if (handler == null)
                Debug.LogError("StoryRideDirector: no TricyclePassengerHandler in the scene. Story mode cannot run.", this);
        }

        private void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;

            if (progression != null)
            {
                progression.DayStarted += OnDayStarted;
                progression.DayPassed += OnDayPassed;
                progression.DayFailed += OnDayFailed;
                progression.ChapterCompleted += OnChapterCompleted;
                progression.GameCompleted += OnGameCompleted;
            }

            if (handler != null)
            {
                handler.RiderDelivered += OnRiderDelivered;
                handler.AddPickupProvider(this);
            }
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;

            if (progression != null)
            {
                progression.DayStarted -= OnDayStarted;
                progression.DayPassed -= OnDayPassed;
                progression.DayFailed -= OnDayFailed;
                progression.ChapterCompleted -= OnChapterCompleted;
                progression.GameCompleted -= OnGameCompleted;
            }

            if (handler != null)
            {
                handler.RiderDelivered -= OnRiderDelivered;
                handler.RemovePickupProvider(this);
            }
        }

        private void EnsureNpcRegistry()
        {
            if (npcRegistryBuilt) return;
            npcRegistryBuilt = true;

            Transform tricycle = handler != null ? handler.transform : null;
            StoryPassenger[] placed = FindObjectsByType<StoryPassenger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < placed.Length; i++)
            {
                StoryPassenger npc = placed[i];
                if (npc == null) continue;
                npc.Claim(tricycle);
                npc.Hide();

                if (npc.character == null)
                {
                    Debug.LogWarning($"StoryPassenger '{npc.name}' has no Story Character assigned; it is ignored.", npc);
                    continue;
                }
                if (npcByCharacter.ContainsKey(npc.character))
                {
                    Debug.LogWarning($"Two StoryPassengers use '{npc.character.displayName}'. Only '{npcByCharacter[npc.character].name}' is used.", npc);
                    continue;
                }
                npcByCharacter.Add(npc.character, npc);
            }
        }

        /// <summary>Lets the next (re)started day play its opening beats again (used by DevOverlay's reset/jump buttons).</summary>
        public void ForgetPlayedBeats()
        {
            lastBeatDayKey = null;
        }

        // ---------------------------------------------------------------- Day lifecycle

        private void OnDayStarted(ChapterData chapter, DayPlan day)
        {
            // Can fire twice in the first frame (fresh StartDay, then the save's Apply). Build once, next Update.
            dayDirty = true;
            ClearSummaryState();
            ApplyLocks();
        }

        private void BuildDay()
        {
            dayDirty = false;
            ClearDay();
            setupProblems.Clear();
            giftsToday.Clear();
            tipsToday = 0;
            elapsedToday = 0f;

            if (progression == null || handler == null || !progression.DayActive) return;
            if (!handler.isActiveAndEnabled)
            {
                setupProblems.Add("the passenger system is off in this scene (add the scene to Passenger.AllowedSceneNames)");
                Debug.LogError("StoryRideDirector: the TricyclePassengerHandler is disabled. Its scene must be listed in " +
                               "Passenger.AllowedSceneNames, or no passenger can be picked up.", handler);
                return;
            }

            ChapterData chapter = progression.CurrentChapter;
            DayPlan day = progression.CurrentDay;
            if (chapter == null || day == null) return;

            EnsureNpcRegistry();
            sceneDestinations = FindObjectsByType<Destination>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            int dayIndex = progression.DayIndex;
            int chapterNumber = progression.ChapterIndex + 1;
            int dayCount = chapter.days != null ? chapter.days.Length : 1;
            chapterName = chapter.displayName;
            dayLabel = $"Chapter {chapterNumber}: {chapter.displayName} - Day {dayIndex + 1}/{dayCount}";
            shortDayLabel = $"Ch.{chapterNumber} {chapter.displayName} - Day {dayIndex + 1}/{dayCount}";
            dayGoal = day.goalPesos;
            dayMinPassengers = day.minPassengers;
            dayTimeLimit = day.timeLimitSeconds;
            if (DayHasTimer) elapsedToday = Mathf.Max(0f, dayTimeLimit - progression.SecondsLeft);

            StoryRide[] rides = day.rides ?? new StoryRide[0];
            for (int i = 0; i < rides.Length; i++)
                tickets.Add(CreateTicket(chapter, dayIndex, i, rides[i]));

            CollectSetupProblems(day);
            if (logDaySetup) LogDay(day, chapterNumber);

            // Opening beats: only when the day starts fresh, once per day per session.
            string dayKey = $"{chapter.chapterId}#{dayIndex}";
            bool freshDay = progression.CompletedRideCount == 0 && progression.PassengersToday == 0 && progression.EarnedToday == 0;
            if (playOpeningBeats && freshDay && lastBeatDayKey != dayKey && day.openingBeats != null)
            {
                lastBeatDayKey = dayKey;
                for (int b = 0; b < day.openingBeats.Length; b++)
                {
                    StoryBeat beat = day.openingBeats[b];
                    if (beat == null || beat.character == null) continue;
                    VehicleUpgrade gift = beat.giftUpgrade;
                    QueueConversation(beat.character, beat.conversation, DialogueMoment.Other, chapterNumber,
                        CountEarlierBeatsOf(chapter, beat.character, dayIndex, b),
                        gift != null ? () => GiveStoryGift(gift) : (Action)null);
                }
            }

            RefreshUnlocks();
            CheckDayComplete(); // a loaded save may already have every ride delivered
        }

        private StoryRideTicket CreateTicket(ChapterData chapter, int dayIndex, int rideIndex, StoryRide ride)
        {
            var ticket = new StoryRideTicket
            {
                Id = chapter.GetRideId(dayIndex, rideIndex),
                Index = rideIndex,
                Ride = ride,
                Character = ride != null ? ride.character : null,
                State = StoryRideState.Locked,
                Tip = ride != null ? Mathf.Max(0, ride.tip) : 0
            };

            if (ride == null) return Broken(ticket, "empty ride entry");
            if (ride.character == null) return Broken(ticket, "no Story Character assigned");

            ticket.Destination = ResolveDestination(ride.destination);
            if (ticket.Destination == null)
                return Broken(ticket, $"no Destination called '{ride.destination}'", $"Destinations in this scene: {AvailableDestinationKeys()}");

            StoryPickupSpot spot = StoryPickupSpot.Find(ride.pickupSpot);
            if (!string.IsNullOrWhiteSpace(ride.pickupSpot) && spot == null)
                return Broken(ticket, $"no StoryPickupSpot with id '{ride.pickupSpot}'");

            ticket.Npc = GetOrCreateNpc(ride.character, spot, out string npcProblem);
            if (ticket.Npc == null) return Broken(ticket, npcProblem);

            ticket.PickupPosition = spot != null ? spot.transform.position : ticket.Npc.HomePosition;
            ticket.Fare = ride.fare > 0 ? ride.fare : AutoFare(ticket.PickupPosition, ticket.Destination);
            ticket.Occurrence = chapter.CountEarlierRidesOf(ride.character, dayIndex, rideIndex);

            if (progression.IsRideCompleted(ticket.Id)) ticket.State = StoryRideState.Delivered;
            return ticket;
        }

        private StoryRideTicket Broken(StoryRideTicket ticket, string problem, string consoleDetail = null)
        {
            ticket.State = StoryRideState.Broken;
            ticket.Problem = problem;
            Debug.LogError($"[Story] Ride {ticket.Index + 1} ({ticket.Id}, {ticket.Name}) is skipped: {problem}." +
                           (string.IsNullOrEmpty(consoleDetail) ? "" : " " + consoleDetail + "."), this);
            return ticket;
        }

        /// <summary>Anything that would make today unwinnable through no fault of the player.</summary>
        private void CollectSetupProblems(DayPlan day)
        {
            int playable = 0;
            int totalFare = 0;
            for (int i = 0; i < tickets.Count; i++)
            {
                StoryRideTicket t = tickets[i];
                if (t.State == StoryRideState.Broken)
                {
                    setupProblems.Add($"ride {t.Index + 1} ({t.Name}): {t.Problem}");
                    continue;
                }
                playable++;
                totalFare += t.Fare + t.Tip;
            }

            if (RandomPassengersHelp) return; // random fares can make up passengers and money

            if (tickets.Count > 0 && playable < day.minPassengers)
                setupProblems.Add($"day needs {day.minPassengers} passengers but only {playable} story ride(s) work");
            if (playable > 0 && totalFare < day.goalPesos)
                setupProblems.Add($"story fares add up to P{totalFare}, below the P{day.goalPesos} goal");
        }

        private static bool RandomPassengersHelp =>
            GameModeController.Instance != null && GameModeController.Instance.RandomPassengersInStory;

        /// <summary>Removes today's story riders from the tricycle, hides every story NPC, forgets the tickets.</summary>
        private void ClearDay()
        {
            if (handler != null) handler.RemoveRiders(rider => rider.Tag is StoryRideTicket);

            for (int i = 0; i < tickets.Count; i++)
                if (tickets[i].Npc != null) tickets[i].Npc.Hide();

            tickets.Clear();
            CurrentCandidate = null;
            pendingDialogues.Clear();
        }

        /// <summary>Brings out the next characters in story order, up to maxActiveRides at once.</summary>
        private void RefreshUnlocks()
        {
            int active = 0;
            for (int i = 0; i < tickets.Count; i++)
                if (tickets[i].State == StoryRideState.Waiting || tickets[i].State == StoryRideState.Riding) active++;

            for (int i = 0; i < tickets.Count && active < Mathf.Max(1, maxActiveRides); i++)
            {
                StoryRideTicket ticket = tickets[i];
                if (ticket.State != StoryRideState.Locked) continue;
                if (IsCharacterBusy(ticket.Character)) continue; // one NPC per character: their next ride waits

                ticket.State = StoryRideState.Waiting;
                ticket.Npc.ShowWaiting(ticket.PickupPosition);
                active++;
            }
        }

        private bool IsCharacterBusy(StoryCharacter character)
        {
            for (int i = 0; i < tickets.Count; i++)
            {
                StoryRideTicket other = tickets[i];
                if (other.Character == character &&
                    (other.State == StoryRideState.Waiting || other.State == StoryRideState.Riding)) return true;
            }
            return false;
        }

        private bool AllRidesDone
        {
            get
            {
                int playable = 0;
                for (int i = 0; i < tickets.Count; i++)
                {
                    if (tickets[i].State == StoryRideState.Broken) continue;
                    playable++;
                    if (tickets[i].State != StoryRideState.Delivered) return false;
                }
                return playable > 0;
            }
        }

        private void CheckDayComplete()
        {
            if (!endDayWhenAllRidesDone || progression == null || !progression.DayActive) return;
            if (!AllRidesDone || pendingDialogues.Count > 0) return;
            if (DialogueBox.Instance != null && DialogueBox.Instance.IsOpen) return;

            // Never fail the player for a data problem: the HUD shows the problem instead. Use the
            // timer, or DevOverlay > Next day, to move on.
            if (HasSetupProblems) return;

            // With random passengers on, keep the day open until their fares reach the goal.
            if (RandomPassengersHelp && !progression.GoalMet) return;

            progression.EndDay(); // raises DayPassed / DayFailed / ChapterCompleted below
        }

        private void OnDayPassed(ChapterData chapter)
        {
            EndOfDay(DaySummaryKind.DayPassed, "Day complete!",
                $"{dayLabel}\nEarned P{progression.EarnedToday}{GoalSuffix()}, {progression.PassengersToday}/{dayMinPassengers} passengers.");
        }

        private void OnDayFailed(ChapterData chapter)
        {
            bool outOfTime = DayHasTimer && progression.SecondsLeft <= 0.01f;
            EndOfDay(DaySummaryKind.DayFailed, outOfTime ? "Time's up!" : "Goal missed",
                $"{dayLabel}\nEarned P{progression.EarnedToday}{GoalSuffix()}, {progression.PassengersToday}/{dayMinPassengers} passengers.\n" +
                $"The day repeats. Pangako -{ChapterProgression.PangakoMissPenalty}.");
        }

        private void OnChapterCompleted(ChapterData chapter)
        {
            EndOfDay(DaySummaryKind.ChapterComplete, $"Chapter complete: {chapter.displayName}",
                $"Earned P{progression.EarnedToday} today. Pangako {progression.Pangako}/{ChapterProgression.PangakoMax}.");
        }

        private void OnGameCompleted()
        {
            EndOfDay(DaySummaryKind.StoryComplete, "End of the story (so far)",
                "Every chapter in ChapterProgression is done. Free Roam is still open.");
        }

        private string GoalSuffix() => dayGoal > 0 ? $" of P{dayGoal}" : "";

        private void EndOfDay(DaySummaryKind kind, string title, string body)
        {
            // Chapter complete fires before Game complete: keep the first numbers, update the kind.
            bool alreadyCaptured = Recap != null && SummaryKind != DaySummaryKind.None;
            if (!alreadyCaptured)
            {
                var recap = new StoryDayRecap
                {
                    ChapterName = chapterName,
                    DayLabel = dayLabel,
                    Earned = progression.EarnedToday,
                    Goal = dayGoal,
                    Passengers = progression.PassengersToday,
                    MinPassengers = dayMinPassengers,
                    Tips = tipsToday,
                    TimeLimitSeconds = dayTimeLimit,
                    TimeUsedSeconds = DayHasTimer ? Mathf.Max(0f, dayTimeLimit - progression.SecondsLeft) : elapsedToday,
                    OutOfTime = DayHasTimer && progression.SecondsLeft <= 0.01f,
                    PangakoChange = kind == DaySummaryKind.DayFailed ? -ChapterProgression.PangakoMissPenalty : 0,
                    Pangako = progression.Pangako
                };
                recap.Gifts.AddRange(giftsToday);
                Recap = recap;
            }
            Recap.Kind = kind;

            SummaryKind = kind;
            SummaryTitle = title;
            SummaryBody = body;
            ClearDay();
            ApplyLocks();
            // Saved next frame: during ChapterCompleted the chapter index has not advanced yet.
            saveRequested = true;
        }

        /// <summary>"Next day" / "Try again" / "Continue" button of any recap screen.</summary>
        public void ContinueAfterSummary()
        {
            bool canStart = CanContinueAfterSummary;
            ClearSummary();
            if (canStart) progression.StartDay();
        }

        /// <summary>Closes the recap without starting anything (e.g. after the last chapter).</summary>
        public void ClearSummary()
        {
            ClearSummaryState();
            ApplyLocks();
        }

        private void ClearSummaryState()
        {
            SummaryKind = DaySummaryKind.None;
            SummaryTitle = "";
            SummaryBody = "";
        }

        // ---------------------------------------------------------------- Pickup

        private void UpdateCandidate()
        {
            CurrentCandidate = null;
            if (handler == null || tickets.Count == 0) return;

            Vector2 tricycle = handler.transform.position;
            float range = PickupRange;
            float bestSqr = range * range;
            for (int i = 0; i < tickets.Count; i++)
            {
                StoryRideTicket ticket = tickets[i];
                if (ticket.State != StoryRideState.Waiting || ticket.Npc == null) continue;
                float distanceSqr = ((Vector2)ticket.Npc.transform.position - tricycle).sqrMagnitude;
                if (distanceSqr > bestSqr) continue;
                bestSqr = distanceSqr;
                CurrentCandidate = ticket;
            }
        }

        /// <summary>Why the nearby story character cannot board right now, or empty.</summary>
        public string GetPickupBlocker()
        {
            if (handler == null) return "No tricycle.";
            return handler.GetBoardingBlocker();
        }

        /// <summary>A HUD "Sakay" button. Same rules as pressing E.</summary>
        public bool TryPickupFromButton()
        {
            if (handler == null || handler.InteractionLocked || Time.timeScale <= 0f) return false;
            return TryPickup(handler);
        }

        /// <summary>IPickupProvider: called by the tricycle handler when E is pressed (after drop-off).</summary>
        public bool TryPickup(TricyclePassengerHandler caller)
        {
            if (!isActiveAndEnabled || IsDialogueRunning || caller != handler) return false;

            UpdateCandidate();
            StoryRideTicket ticket = CurrentCandidate;
            if (ticket == null) return false;

            string blocker = handler.GetBoardingBlocker();
            if (!string.IsNullOrEmpty(blocker))
            {
                handler.SetInteractionMessage(blocker);
                return true; // consume the press: do not grab a random passenger instead
            }

            PassengerRideData rider = PassengerRideData.CreateScripted(
                ticket.Destination, ticket.Fare, ticket.Npc.transform, ticket.Name, ticket);
            if (!handler.TryAddScriptedRider(rider, out string reason))
            {
                handler.SetInteractionMessage(reason);
                return true;
            }

            ticket.Rider = rider;
            ticket.State = StoryRideState.Riding;
            ticket.Npc.Hide();
            CurrentCandidate = null;

            QueueConversation(ticket.Character, ticket.Ride.pickupConversation, DialogueMoment.Pickup,
                progression.ChapterIndex + 1, ticket.Occurrence, null);
            RefreshUnlocks();
            return true;
        }

        // ---------------------------------------------------------------- Drop-off

        private void OnRiderDelivered(PassengerRideData rider, int paidFare)
        {
            if (rider == null || !(rider.Tag is StoryRideTicket ticket) || !tickets.Contains(ticket))
            {
                // A random passenger (Story mode with random passengers on). GameModeController pays it;
                // check next frame whether that finished the day.
                completionCheckRequested = true;
                return;
            }

            ticket.State = StoryRideState.Delivered;
            ticket.Rider = null;

            bool paid = progression != null && progression.RegisterStoryFare(ticket.Id, paidFare, ticket.Tip);
            if (!paid)
                Debug.LogWarning($"[Story] {ticket.Name}'s fare was not counted (day not running, or ride '{ticket.Id}' was already paid).", this);
            else if (ticket.Tip > 0)
            {
                tipsToday += ticket.Tip;
                handler.SetInteractionMessage($"Dropped off {ticket.Name} at {ticket.DestinationName}. +P{paidFare} fare, +P{ticket.Tip} tip!");
            }

            if (paid) saveRequested = true;

            QueueConversation(ticket.Character, ticket.Ride.dropoffConversation, DialogueMoment.Dropoff,
                progression != null ? progression.ChapterIndex + 1 : StoryProgress.Chapter, ticket.Occurrence,
                () =>
                {
                    RefreshUnlocks();
                    CheckDayComplete();
                });
        }

        // ---------------------------------------------------------------- Dialogue

        private void QueueConversation(StoryCharacter character, string label, DialogueMoment moment,
            int chapter, int occurrence, Action done)
        {
            pendingDialogues.Enqueue(new PendingDialogue
            {
                character = character,
                label = label,
                moment = moment,
                chapter = chapter,
                occurrence = occurrence,
                done = done
            });

            dialogueLock = true; // lock right away: no driving off or pressing E before the box opens
            ApplyLocks();
            if (dialogueRoutine == null && isActiveAndEnabled) dialogueRoutine = StartCoroutine(RunDialogues());
        }

        private IEnumerator RunDialogues()
        {
            yield return null;

            while (pendingDialogues.Count > 0)
            {
                PendingDialogue item = pendingDialogues.Dequeue();
                Conversation conversation = ResolveConversation(item.character, item.label, item.moment, item.chapter, item.occurrence);
                DialogueBox box = DialogueBox.Instance;

                if (box == null)
                {
                    if (!warnedNoDialogueBox)
                    {
                        warnedNoDialogueBox = true;
                        Debug.LogWarning("[Story] No DialogueBox in the scene: story conversations are skipped.", this);
                    }
                }
                else if (conversation != null && conversation.lines != null && conversation.lines.Length > 0)
                {
                    while (box != null && box.IsOpen) yield return null; // someone else's dialogue first

                    if (box != null)
                    {
                        bool finished = false;
                        box.Show(item.character, conversation.lines, () => finished = true);
                        // Coroutines keep running while the DialogueBox sets timeScale to 0.
                        while (!finished && box != null && box.IsOpen) yield return null;
                    }
                }

                if (pendingDialogues.Count == 0)
                {
                    dialogueLock = false;
                    ApplyLocks();
                }
                item.done?.Invoke();
            }

            dialogueLock = false;
            ApplyLocks();
            dialogueRoutine = null;
        }

        /// <summary>
        /// Label if given; otherwise this character's Nth conversation for this moment marked with
        /// exactly this chapter; otherwise the newest one for this chapter or earlier.
        /// </summary>
        private Conversation ResolveConversation(StoryCharacter character, string label, DialogueMoment moment,
            int chapter, int occurrence)
        {
            if (character == null) return null;

            if (!string.IsNullOrWhiteSpace(label))
            {
                Conversation byLabel = character.GetByLabel(label);
                if (byLabel != null) return byLabel;
                Debug.LogWarning($"[Story] {character.displayName} has no conversation labelled '{label}'. Using the automatic pick.", character);
            }

            Conversation exact = character.GetNthForChapter(moment, chapter, occurrence);
            if (exact != null) return exact;

            Conversation fallback = character.Get(moment, chapter);
            if (fallback == null)
                Debug.LogWarning($"[Story] {character.displayName} has no {moment} conversation for chapter {chapter}.", character);
            return fallback;
        }

        /// <summary>Driving and E are locked while a dialogue runs, and (optionally) while the recap is up.</summary>
        private void ApplyLocks(bool forceUnlock = false)
        {
            bool locked = !forceUnlock &&
                          (dialogueLock || (lockDrivingDuringRecap && SummaryKind != DaySummaryKind.None));
            if (!locked && !locksApplied) return; // never unlock something another system locked
            locksApplied = locked;
            if (handler != null) handler.InteractionLocked = locked;
            if (driveInput != null) driveInput.SetLocked(locked);
        }

        // ---------------------------------------------------------------- Gifts

        /// <summary>Story gifts (Family Photo, Jepoy's Tune-Up) go through the UpgradeShop, the only door for upgrades.</summary>
        private void GiveStoryGift(VehicleUpgrade gift)
        {
            UpgradeShop shop = FindFirstObjectByType<UpgradeShop>();
            if (shop == null)
            {
                Debug.LogWarning($"[Story] No UpgradeShop in the scene; story gift '{gift.displayName}' was not given.", this);
                return;
            }
            if (shop.GrantStoryUpgrade(gift))
            {
                giftsToday.Add(gift.displayName);
                if (handler != null) handler.SetInteractionMessage($"Story gift received: {gift.displayName}!");
            }
        }

        // ---------------------------------------------------------------- Lookups

        private StoryPassenger GetOrCreateNpc(StoryCharacter character, StoryPickupSpot spot, out string problem)
        {
            problem = null;
            if (npcByCharacter.TryGetValue(character, out StoryPassenger placed) && placed != null) return placed;

            if (npcPrefab == null)
            {
                problem = $"no StoryPassenger NPC for '{character.displayName}' in the scene";
                return null;
            }
            if (spot == null)
            {
                problem = $"no StoryPassenger NPC for '{character.displayName}' in the scene (to spawn one, the ride needs a Pickup Spot)";
                return null;
            }

            StoryPassenger spawned = Instantiate(npcPrefab, spot.transform.position, Quaternion.identity, transform);
            spawned.name = "Story_" + character.displayName;
            spawned.character = character;
            spawned.ApplyWorldSprite(character.worldSprite);
            spawned.Claim(handler != null ? handler.transform : null);
            spawned.Hide();
            npcByCharacter[character] = spawned;
            return spawned;
        }

        private Destination ResolveDestination(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || sceneDestinations == null) return null;
            string wanted = NormalizeKey(key);
            if (wanted.Length == 0) return null;

            // 1) Exact object name or display name.
            for (int i = 0; i < sceneDestinations.Length; i++)
            {
                Destination destination = sceneDestinations[i];
                if (destination == null) continue;
                if (NormalizeKey(destination.name) == wanted || NormalizeKey(destination.displayName) == wanted)
                    return destination;
            }

            // 2) Exactly one destination whose name or display name CONTAINS the key
            //    ("Church" -> display name "St. James Church").
            Destination only = null;
            int matches = 0;
            for (int i = 0; i < sceneDestinations.Length; i++)
            {
                Destination destination = sceneDestinations[i];
                if (destination == null) continue;
                if (NormalizeKey(destination.name).Contains(wanted) || NormalizeKey(destination.displayName).Contains(wanted))
                {
                    only = destination;
                    matches++;
                }
            }
            if (matches == 1)
            {
                Debug.LogWarning($"[Story] Destination '{key}' matched '{only.name}' ({only.displayName}) by partial name.", only);
                return only;
            }
            return null;
        }

        private string AvailableDestinationKeys()
        {
            if (sceneDestinations == null || sceneDestinations.Length == 0) return "no Destinations";
            var names = new List<string>();
            for (int i = 0; i < sceneDestinations.Length; i++)
                if (sceneDestinations[i] != null) names.Add(NormalizeKey(sceneDestinations[i].name));
            return string.Join(", ", names);
        }

        /// <summary>"Destination_PoliceStation", "Police Station" and "police_station" all become "policestation".</summary>
        public static string NormalizeKey(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            foreach (char c in value)
                if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
            string key = builder.ToString();
            return key.StartsWith("destination") && key.Length > "destination".Length
                ? key.Substring("destination".Length)
                : key;
        }

        /// <summary>Same formula as FareMatrix (straight-line distance), so story and random fares agree.</summary>
        private int AutoFare(Vector3 pickup, Destination destination)
        {
            float distance = Vector2.Distance(pickup, destination.transform.position);
            if (fareMatrix != null)
                return Mathf.Max(fareMatrix.minFare, Mathf.RoundToInt(fareMatrix.baseFare + distance * fareMatrix.farePerUnit));
            return Mathf.Max(10, Mathf.RoundToInt(10 + distance * 2f));
        }

        private static int CountEarlierBeatsOf(ChapterData chapter, StoryCharacter character, int dayIndex, int beatIndex)
        {
            int count = 0;
            if (chapter.days == null) return 0;
            for (int d = 0; d <= dayIndex && d < chapter.days.Length; d++)
            {
                StoryBeat[] beats = chapter.days[d] != null ? chapter.days[d].openingBeats : null;
                if (beats == null) continue;
                int end = d == dayIndex ? Mathf.Min(beatIndex, beats.Length) : beats.Length;
                for (int b = 0; b < end; b++)
                    if (beats[b] != null && beats[b].character == character) count++;
            }
            return count;
        }

        private void LogDay(DayPlan day, int chapterNumber)
        {
            var log = new StringBuilder();
            int totalFare = 0;
            log.AppendLine($"[Story] {dayLabel}: {tickets.Count} ride(s), goal P{day.goalPesos}, min passengers {day.minPassengers}.");

            for (int i = 0; i < tickets.Count; i++)
            {
                StoryRideTicket t = tickets[i];
                if (t.State == StoryRideState.Broken)
                {
                    log.AppendLine($"  {i + 1}. {t.Name}: SKIPPED ({t.Problem})");
                    continue;
                }

                totalFare += t.Fare + t.Tip;
                Conversation pickup = ResolveConversation(t.Character, t.Ride.pickupConversation, DialogueMoment.Pickup, chapterNumber, t.Occurrence);
                Conversation drop = ResolveConversation(t.Character, t.Ride.dropoffConversation, DialogueMoment.Dropoff, chapterNumber, t.Occurrence);
                log.AppendLine($"  {i + 1}. {t.Name} -> {t.DestinationName}  fare P{t.Fare}{(t.Tip > 0 ? $" + tip P{t.Tip}" : "")}" +
                               $"  [pickup: {LabelOf(pickup)} | drop-off: {LabelOf(drop)}]" +
                               $"{(t.State == StoryRideState.Delivered ? "  (already done)" : "")}");
            }

            log.Append($"  Total if driven cleanly: P{totalFare}.");
            Debug.Log(log.ToString(), this);

            for (int i = 0; i < setupProblems.Count; i++)
                Debug.LogWarning($"[Story] {dayLabel} setup problem: {setupProblems[i]}. The day will not end by itself until this is fixed.", this);
        }

        private static string LabelOf(Conversation conversation)
        {
            if (conversation == null) return "NONE";
            return string.IsNullOrWhiteSpace(conversation.label) ? $"(unlabelled, from ch.{conversation.fromChapter})" : $"'{conversation.label}'";
        }
    }
}
