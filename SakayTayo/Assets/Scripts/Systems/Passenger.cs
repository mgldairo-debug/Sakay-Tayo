using UnityEngine;
using UnityEngine.SceneManagement;
 
namespace SakayTayo.Passengers
{
    /// Runtime state for a physical passenger token or its data-only rider record.
    public enum PassengerState
    {
        Inactive,
        Waiting,
        Hailing,
        Approaching,
        Riding,
        Delivered
    }
 
    public enum PassengerPickupType
    {
        Hail,
        Terminal,
        /// [Story] A scripted story character (Story mode). Never pooled, never random.
        Story
    }

    /// A data-only rider. It deliberately has no GameObject reference, so the physical NPC can
    /// return to the pool as soon as a ride is accepted.
    public sealed class PassengerRideData
    {
        public Destination Destination { get; }
        public int OriginalFare { get; }
        public int Fare { get; private set; }
        public PassengerPickupType PickupType { get; }
        public Transform PickupPoint { get; }
        public PassengerState State { get; private set; }

        /// [Story] Name shown in the HUD ("Aling Nena"). Empty for random riders.
        public string RiderName { get; }
        /// [Story] Whatever system created a scripted rider puts its own record here (the story
        /// director stores its ride ticket) so it can recognise the rider again on drop-off.
        /// Null for random riders.
        public object Tag { get; }
        public bool IsScripted => PickupType == PassengerPickupType.Story;

        private readonly bool logTransitions;
        private readonly string debugName;

        internal PassengerRideData(Destination destination, int fare, PassengerPickupType pickupType,
            Transform pickupPoint, bool logTransitions, string debugName)
            : this(destination, fare, pickupType, pickupPoint, logTransitions, debugName, string.Empty, null)
        {
        }

        private PassengerRideData(Destination destination, int fare, PassengerPickupType pickupType,
            Transform pickupPoint, bool logTransitions, string debugName, string riderName, object tag)
        {
            Destination = destination;
            OriginalFare = fare;
            Fare = fare;
            PickupType = pickupType;
            PickupPoint = pickupPoint;
            State = PassengerState.Riding;
            this.logTransitions = logTransitions;
            this.debugName = debugName;
            RiderName = riderName ?? string.Empty;
            Tag = tag;
        }

        /// [Story] Creates a rider for a scripted story character. It goes through exactly the same
        /// drop-off, fare-penalty and route-guidance code as a random rider.
        public static PassengerRideData CreateScripted(Destination destination, int fare, Transform pickupPoint,
            string riderName, object tag, bool logTransitions = false)
        {
            return new PassengerRideData(destination, Mathf.Max(0, fare), PassengerPickupType.Story, pickupPoint,
                logTransitions, riderName, riderName, tag);
        }

        public int ApplyFarePenalty(int amount)
        {
            if (State != PassengerState.Riding || amount <= 0)
                return 0;
 
            int previousFare = Fare;
            Fare = Mathf.Max(0, Fare - amount);
 
            return previousFare - Fare;
        }
 
        /// Completes the data-only half of the FSM when its fare is paid.
        public void MarkDelivered()
        {
            if (State != PassengerState.Riding) return;
 
            PassengerState previous = State;
            State = PassengerState.Delivered;
            if (logTransitions)
                Debug.Log($"Passenger rider '{debugName}' state: {previous} -> {State}.");
        }
 
        /// Completes Delivered -> Inactive for the data-only record. The associated physical NPC
        /// was already returned to the object pool immediately after pickup.
        public void Retire()
        {
            if (State != PassengerState.Delivered) return;
 
            PassengerState previous = State;
            State = PassengerState.Inactive;
            if (logTransitions)
                Debug.Log($"Passenger rider '{debugName}' state: {previous} -> {State}.");
        }
    }
 
    /// A pooled, physical waiting passenger. Hail passengers roam around their hail point and may
    /// occasionally request a ride when the tricycle is nearby. They never auto-board: accepting
    /// still creates a PassengerRideData and returns this physical object to the pool instantly.
    /// 
    /// FSM transition table:
    /// Inactive -> Waiting                    (pool checkout / spawn)
    /// Waiting -> Hailing                     (rare random hail decision while tricycle is nearby)
    /// Hailing -> Waiting                     (tricycle leaves hail range)
    /// Waiting or Hailing -> Riding           (accepted instantly)
    /// Riding -> Delivered -> Inactive        (data-only rider gets paid, then is discarded)
    ///
    /// The pooled GameObject moves Riding -> Inactive immediately after the data record is made;
    /// PassengerRideData retains the Riding -> Delivered part while the rider is in the tricycle.
    [DisallowMultipleComponent]
    public class Passenger : MonoBehaviour
    {
        public const string RequiredSceneName = "Passengers_Miguel";
 
        /// Scenes allowed to run the passenger system. Add your test scene exact name here.
        /// Every other passenger script (RoadGraph, TerminalZone, FareMatrix, ...) defers to this list.
        /// [Story] "GameScene" added: it is the scene MenuManager loads for Story and Free Roam.
        /// If your main game scene has another name, add it here too.
        public static readonly string[] AllowedSceneNames = { RequiredSceneName, "Map_James", "Map_James 1", "GameScene" };
 
        private static bool IsAllowedSceneName(string sceneName)
        {
            for (int i = 0; i < AllowedSceneNames.Length; i++)
                if (AllowedSceneNames[i] == sceneName) return true;
            return false;
        }

        /// One selectable appearance. A random Look is applied every time this pooled NPC spawns,
        /// so a single prefab can show many different designs.
        [System.Serializable]
        public class Look
        {
            public Sprite sprite;
            [Tooltip("Optional. Use this when the design has its own walking animation.")]
            public RuntimeAnimatorController animator;
            [Tooltip("Check this if this design walks backwards (moonwalks). Same as Flip in the Sprite Renderer.")]
            public bool flipX;
            public bool flipY;
            [Tooltip("Extra rotation (degrees) for this design only, if its sprite faces a different way. Added on top of Sprite Facing Offset.")]
            public float extraFacingOffset;
        }
 
        [Header("Trip (assigned by PassengerSpawner)")]
        public Destination destination;
        public int fare;
 
        [Header("Visuals")]
        [Tooltip("Optional child displayed only while this is a hail passenger in hail range.")]
        [SerializeField] private Transform hailIndicator;

        [Header("Look variety")]
        [Tooltip("A random entry is chosen each time this NPC is taken from the pool. Edit the one prefab, add designs here.")]
        public Look[] looks;

        [Header("Facing")]
        [Tooltip("Extra rotation (degrees) if the sprite's default facing is not 'up'. Up = 0, Left = 90, Down = 180, Right = 270.")]
        public float spriteFacingOffset = 0f;
 
        [Header("Hail roaming")]
        [Tooltip("Hail passengers pick random local destinations within this radius of their hail spot. Terminal passengers do not roam.")]
        [Min(0f)] public float wanderRadius = 1.25f;
        [Min(0f)] public float wanderSpeed = 0.85f;
        [Tooltip("How long a roaming passenger pauses before walking to its next local destination.")]
        public Vector2 wanderPauseRange = new Vector2(0.75f, 2f);
 
        [Header("Approach Behavior")]
        public float approachSpeed = 2f;
        public float approachStoppingDistance = 0.8f;
 
        private Rigidbody2D rb;
        private Transform approachTarget;
        private bool hasReachedApproachTarget;
 
        [Header("Hail requests")]
        [Tooltip("Chance of a waiting hail passenger deciding to flag the nearby tricycle at each decision interval. It never accepts or boards automatically.")]
        [Range(0f, 1f)] public float hailChanceWhenNearby = 0.25f;
        [Tooltip("Random delay between attempts to decide whether to hail while the tricycle is nearby.")]
        public Vector2 hailDecisionIntervalRange = new Vector2(5f, 10f);
        [Tooltip("Minimum delay before a passenger who stopped hailing can decide to hail again after the tricycle leaves.")]
        [Min(0f)] public float hailExitCooldown = 3f;
 
        [Header("Debug")]
        [Tooltip("Logs each legal passenger state transition.")]
        public bool debugTransitions;
 
        private SpriteRenderer spriteRenderer;
        private Animator animator;
        private float currentFacingOffset;
        private Collider2D[] colliders;
        private PassengerSpawner owner;
        private HailSpot hailArea;
        private TerminalZone terminalZone;
        private Transform pickupPoint;
        private PassengerPickupType pickupType;
        private Vector2 wanderOrigin;
        private Vector2 wanderTarget;
        private float nextWanderTargetTime;
        private float nextHailDecisionTime;
        private SidewalkRoute sidewalkRoute;
        private float sidewalkDistance;
        private float sidewalkTargetDistance;
 
        public PassengerState State { get; private set; } = PassengerState.Inactive;
        public PassengerSpawner Owner => owner;
        public TerminalZone TerminalZone => terminalZone;
        public Transform PickupPoint => pickupPoint;
        public PassengerPickupType PickupType => pickupType;
        public bool IsHailPassenger => pickupType == PassengerPickupType.Hail;
        public bool IsTerminalPassenger => pickupType == PassengerPickupType.Terminal;
 
        public static bool IsPassengersMiguelScene
        {
            get
            {
                Scene activeScene = SceneManager.GetActiveScene();
 
                return activeScene.IsValid() && IsAllowedSceneName(activeScene.name);
            }
        }
 
        private void Awake()
        {
            if (!IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }
 
            CacheComponents();
            SetPhysicalVisibility(false);
            SetHailIndicatorVisible(false);
            rb = GetComponent<Rigidbody2D>();
        }
 
        private void OnEnable()
        {
            if (!IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }
 
            if (State == PassengerState.Inactive)
            {
                CacheComponents();
                SetPhysicalVisibility(false);
                SetHailIndicatorVisible(false);
            }
        }
 
        private void Update()
        {
            // Only roadside hails roam. A terminal queue remains deliberately stationary in its
            // explicit slot, and a passenger who is waving stops briefly to signal the player.
            if (!IsHailPassenger || State != PassengerState.Waiting) return;
            UpdateWander();
        }

        private void LateUpdate()
        {
            // The NPC rotates to face its heading; keep the red hail indicator upright above the head.
            if (hailIndicator != null && hailIndicator.gameObject.activeSelf)
                hailIndicator.rotation = Quaternion.identity;
        }
 
        private void OnValidate()
        {
            wanderRadius = Mathf.Max(0f, wanderRadius);
            wanderSpeed = Mathf.Max(0f, wanderSpeed);
            wanderPauseRange.x = Mathf.Max(0f, wanderPauseRange.x);
            wanderPauseRange.y = Mathf.Max(wanderPauseRange.x, wanderPauseRange.y);
            hailDecisionIntervalRange.x = Mathf.Max(0.05f, hailDecisionIntervalRange.x);
            hailDecisionIntervalRange.y = Mathf.Max(hailDecisionIntervalRange.x, hailDecisionIntervalRange.y);
            hailExitCooldown = Mathf.Max(0f, hailExitCooldown);
        }
 
        /// Initializes a checked-out pooled NPC at its visible spawn position.
        public void Configure(PassengerSpawner passengerSpawner, Destination assignedDestination,
            int assignedFare, Transform assignedPickupPoint, PassengerPickupType assignedPickupType,
            TerminalZone assignedTerminal, Vector3 spawnPosition)
        {
            if (!IsPassengersMiguelScene) return;
 
            CacheComponents();
            owner = passengerSpawner;
            destination = assignedDestination;
            fare = assignedFare;
            pickupPoint = assignedPickupPoint;
            pickupType = assignedPickupType;
            terminalZone = assignedTerminal;
            hailArea = assignedPickupType == PassengerPickupType.Hail && assignedPickupPoint != null
                ? assignedPickupPoint.GetComponent<HailSpot>()
                : null;
            sidewalkRoute = hailArea != null ? hailArea.sidewalkRoute : null;
 
            // A hail marker is a service reference, not necessarily a walkable point. Always
            // place the visible passenger on its assigned pedestrian route immediately.
            if (assignedPickupType == PassengerPickupType.Hail && sidewalkRoute != null && sidewalkRoute.Length > 0.01f)
            {
                float sidewalkDistanceAtSpawn = sidewalkRoute.ClosestDistanceAlong(spawnPosition);
                spawnPosition = sidewalkRoute.PointAt(sidewalkDistanceAtSpawn);
            }

            transform.position = spawnPosition;
            ApplyRandomLook();
            transform.rotation = Quaternion.Euler(0f, 0f, currentFacingOffset);
            SetPhysicalVisibility(true);
            SetHailIndicatorVisible(false);
            SetTint(Color.white);
            SetMoving(false);
            TransitionTo(PassengerState.Waiting);
            ResetHailRuntime(spawnPosition);
        }
 
        /// Makes the rare, player-near hail decision. The spawner calls this on its proximity
        /// timer; it can enter Hailing but never changes the passenger into a rider.
        public void UpdateHailBehavior(bool isTricycleNearby)
        {
            if (!IsHailPassenger) return;
 
            if (State == PassengerState.Hailing)
            {
                if (!isTricycleNearby)
                {
                    SetHailing(false);
                    nextHailDecisionTime = Time.time + Mathf.Max(0f, hailExitCooldown);
                }
                return;
            }
 
            if (State != PassengerState.Waiting || !isTricycleNearby || Time.time < nextHailDecisionTime)
                return;
 
            if (Random.value <= Mathf.Clamp01(hailChanceWhenNearby))
            {
                SetHailing(true);
                return;
            }
 
            ScheduleNextHailDecision();
        }
 
        /// Updates the hail-only Waiting/Hailing pair without allocating or moving.
        public void SetHailing(bool shouldHail)
        {
            if (!IsHailPassenger) return;
 
            if (shouldHail && State == PassengerState.Waiting)
            {
                TransitionTo(PassengerState.Hailing);
                SetHailIndicatorVisible(true);
                SetMoving(false);
            }
            else if (!shouldHail && State == PassengerState.Hailing)
            {
                TransitionTo(PassengerState.Waiting);
                SetHailIndicatorVisible(false);
            }
        }
 
        public bool BeginApproach(Transform target)
        {
            if (target == null || State != PassengerState.Hailing)
                return false;
 
            approachTarget = target;
            hasReachedApproachTarget = false;
 
            TransitionTo(PassengerState.Approaching);
 
            if (hailIndicator != null)
                hailIndicator.gameObject.SetActive(false);
 
            return true;
        }
        /// Changes a waiting NPC into a rider immediately; it never walks to the tricycle.
        public bool BeginRide()
        {
            if (State != PassengerState.Approaching &&
                State != PassengerState.Hailing &&
                State != PassengerState.Waiting)
                return false;
 
            TransitionTo(PassengerState.Riding);
 
            approachTarget = null;
            hasReachedApproachTarget = false;
 
            SetPhysicalVisibility(false);
            SetHailIndicatorVisible(false);
 
            return true;
        }
 
        public bool HasReachedApproachTarget
        {
            get { return hasReachedApproachTarget; }
        }
 
        private void FixedUpdate()
        {
            if (State != PassengerState.Approaching)
                return;
 
            if (approachTarget == null)
                return;
 
            Vector2 currentPosition = rb != null ? rb.position : (Vector2)transform.position;
            Vector2 targetPosition = approachTarget.position;
 
            if (Vector2.Distance(currentPosition, targetPosition) <= approachStoppingDistance)
            {
                hasReachedApproachTarget = true;
                SetMoving(false);
                return;
            }
 
            Vector2 nextPosition = Vector2.MoveTowards(
                currentPosition,
                targetPosition,
                approachSpeed * Time.fixedDeltaTime
            );

            // Face the tricycle while walking toward it.
            FaceDirection(targetPosition - currentPosition);
            SetMoving(true);
 
            if (rb != null) rb.MovePosition(nextPosition);
            else transform.position = new Vector3(nextPosition.x, nextPosition.y, transform.position.z);
        }
 
        /// Creates the rider list entry that survives this NPC's immediate pool return.
        public PassengerRideData CreateRideData()
        {
            if (State != PassengerState.Riding) return null;
 
            return new PassengerRideData(destination, fare, pickupType, pickupPoint, debugTransitions, name);
        }
 
        /// Used only if a caller retains a physical passenger through delivery.
        public bool MarkDelivered()
        {
            if (State != PassengerState.Riding) return false;
            TransitionTo(PassengerState.Delivered);
            return true;
        }
 
        /// Clears trip data and restores this object to its inactive pooled state.
        public void PrepareForPool()
        {
            CacheComponents();
            SetHailIndicatorVisible(false);
            SetPhysicalVisibility(false);
 
            if (State != PassengerState.Inactive)
            {
                // The data-only rider retains Riding until it is delivered; the physical token is
                // safe to reuse immediately after acceptance.
                TransitionTo(PassengerState.Inactive, allowImmediatePoolReturn: true);
            }
 
            owner = null;
            terminalZone = null;
            hailArea = null;
            pickupPoint = null;
            destination = null;
            fare = 0;
            wanderOrigin = Vector2.zero;
            wanderTarget = Vector2.zero;
            nextWanderTargetTime = 0f;
            nextHailDecisionTime = 0f;
            sidewalkRoute = null;
            sidewalkDistance = 0f;
            sidewalkTargetDistance = 0f;
            approachTarget = null;
            hasReachedApproachTarget = false;
        }
 
        /// Used by PassengerSpawner so the NPC matches its destination colour.
        public void SetTint(Color tint)
        {
            CacheComponents();
            if (spriteRenderer != null) spriteRenderer.color = tint;
        }
 
        private void CacheComponents()
        {
            if (rb == null)
                rb = GetComponent<Rigidbody2D>();
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (colliders == null || colliders.Length == 0) colliders = GetComponentsInChildren<Collider2D>(true);
            if (hailIndicator == null)
            {
                Transform child = transform.Find("HailIndicator");
                if (child != null) hailIndicator = child;
            }
        }

        /// Picks one of the configured designs so every pooled spawn can look different.
        private void ApplyRandomLook()
        {
            currentFacingOffset = spriteFacingOffset;
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = false;
                spriteRenderer.flipY = false;
            }

            if (looks == null || looks.Length == 0) return;

            Look look = looks[Random.Range(0, looks.Length)];
            if (look == null) return;

            currentFacingOffset = spriteFacingOffset + look.extraFacingOffset;
            if (spriteRenderer != null)
            {
                if (look.sprite != null) spriteRenderer.sprite = look.sprite;
                spriteRenderer.flipX = look.flipX;
                spriteRenderer.flipY = look.flipY;
            }
            if (animator != null && look.animator != null)
                animator.runtimeAnimatorController = look.animator;
        }

        /// Plays the walk animation only while actually moving.
        private void SetMoving(bool moving)
        {
            if (animator != null) animator.speed = moving ? 1f : 0f;
        }

        /// Same 4-way facing logic as RoamingNpc: look where you are heading.
        private void FaceDirection(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.000001f) return;

            float angle;
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
                angle = direction.x > 0f ? -90f : 90f;   // right : left
            else
                angle = direction.y > 0f ? 0f : 180f;    // up : down

            transform.rotation = Quaternion.Euler(0f, 0f, angle + currentFacingOffset);
        }
 
        private void SetPhysicalVisibility(bool visible)
        {
            if (spriteRenderer != null) spriteRenderer.enabled = visible;
            if (colliders == null) return;
 
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider != null) collider.enabled = visible;
            }
        }
 
        private void SetHailIndicatorVisible(bool visible)
        {
            if (hailIndicator != null && hailIndicator.gameObject.activeSelf != visible)
                hailIndicator.gameObject.SetActive(visible);
        }
 
        private void ResetHailRuntime(Vector3 spawnPosition)
        {
            if (!IsHailPassenger) return;
 
            wanderOrigin = spawnPosition;
            wanderTarget = wanderOrigin;
            sidewalkDistance = sidewalkRoute != null ? sidewalkRoute.ClosestDistanceAlong(spawnPosition) : 0f;
            sidewalkTargetDistance = sidewalkDistance;
            nextWanderTargetTime = Time.time;
            ScheduleNextHailDecision();
        }
 
        private void UpdateWander()
        {
            if (Time.time < nextWanderTargetTime)
            {
                SetMoving(false);
                return;
            }

            // Hail passengers only wander when their spot provides a sidewalk route. This avoids
            // the legacy radius fallback, which could put a passenger in vehicle lanes.
            if (sidewalkRoute == null || sidewalkRoute.Length <= 0.01f)
            {
                SetMoving(false);
                return;
            }

            if (Mathf.Abs(sidewalkDistance - sidewalkTargetDistance) <= 0.05f)
            {
                SetMoving(false);
                ChooseNextWanderTarget();
                return;
            }

            sidewalkDistance = Mathf.MoveTowards(sidewalkDistance, sidewalkTargetDistance,
                Mathf.Max(0f, wanderSpeed) * Time.deltaTime);
            Vector2 sidewalkPosition = sidewalkRoute.PointAt(sidewalkDistance);

            // Look where we are walking.
            FaceDirection(sidewalkPosition - (Vector2)transform.position);
            SetMoving(true);
            transform.position = new Vector3(sidewalkPosition.x, sidewalkPosition.y, transform.position.z);
        }
 
        private void ChooseNextWanderTarget()
        {
            if (sidewalkRoute != null && sidewalkRoute.Length > 0.01f)
            {
                sidewalkTargetDistance = Random.Range(0f, sidewalkRoute.Length);
                float routeMinimumPause = Mathf.Max(0f, wanderPauseRange.x);
                float routeMaximumPause = Mathf.Max(routeMinimumPause, wanderPauseRange.y);
                nextWanderTargetTime = Time.time + Random.Range(routeMinimumPause, routeMaximumPause);
                return;
            }

            float radius = Mathf.Max(0f, wanderRadius);
            wanderTarget = hailArea != null
                ? hailArea.RandomPoint()
                : wanderOrigin + Random.insideUnitCircle * radius;
            float minimumPause = Mathf.Max(0f, wanderPauseRange.x);
            float maximumPause = Mathf.Max(minimumPause, wanderPauseRange.y);
            nextWanderTargetTime = Time.time + Random.Range(minimumPause, maximumPause);
        }
 
        private void ScheduleNextHailDecision()
        {
            float minimum = Mathf.Max(0.05f, hailDecisionIntervalRange.x);
            float maximum = Mathf.Max(minimum, hailDecisionIntervalRange.y);
            nextHailDecisionTime = Time.time + Random.Range(minimum, maximum);
        }
 
        private void TransitionTo(PassengerState next, bool allowImmediatePoolReturn = false)
        {
            if (State == next) return;
 
            if (!allowImmediatePoolReturn && !IsLegalTransition(State, next))
            {
                Debug.LogWarning($"Passenger '{name}' ignored illegal state transition {State} -> {next}.", this);
                return;
            }
 
            PassengerState previous = State;
            State = next;
            if (debugTransitions)
                Debug.Log($"Passenger '{name}' state: {previous} -> {State}.", this);
        }
 
        private static bool IsLegalTransition(PassengerState from, PassengerState to)
        {
            // The switch is intentionally explicit so additions to PassengerState require a
            // conscious transition decision rather than silently becoming valid.
            switch (from)
            {
                case PassengerState.Inactive:
                    return to == PassengerState.Waiting;
                case PassengerState.Waiting:
                    return to == PassengerState.Hailing ||
                        to == PassengerState.Approaching ||
                        to == PassengerState.Riding ||
                        to == PassengerState.Inactive;
                case PassengerState.Hailing:
                    return to == PassengerState.Waiting ||
                        to == PassengerState.Approaching ||
                        to == PassengerState.Riding ||
                        to == PassengerState.Inactive;
                case PassengerState.Approaching:
                    return to == PassengerState.Riding ||
                        to == PassengerState.Inactive;
                case PassengerState.Riding:
                    return to == PassengerState.Delivered || to == PassengerState.Inactive;
                case PassengerState.Delivered:
                    return to == PassengerState.Inactive;
                default:
                    return false;
            }
        }
    }
}
