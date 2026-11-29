using System.Collections.Generic;
using UnityEngine;
using SakayTayo.Vehicle;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
 
namespace SakayTayo.Passengers
{
    /// Passenger interaction and route guidance, kept separate from the user's movement controller.
    /// Pickups and drop-offs are instant: passengers become data-only rider records.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public class TricyclePassengerHandler : MonoBehaviour
    {
        [Header("Capacity and fares")]
        [Tooltip("Fare deducted from a passenger each time their collision counter fills up.")]
        [Min(0)] public int farePenaltyPerCollision = 5;
        [Tooltip("How many collisions a single passenger tolerates before their fare is reduced.")]
        [Min(1)] public int collisionsPerPenalty = 3;

        // Each rider has an independent collision counter.
        private readonly Dictionary<PassengerRideData, int> collisionCounts =
            new Dictionary<PassengerRideData, int>();
        // Riders who already received their one-time fare penalty.
        private readonly HashSet<PassengerRideData> penalizedRiders =
            new HashSet<PassengerRideData>();

        private TricycleController vehicleController;
        private Passenger approachingPassenger;
        [Min(0)] public int capacity = 3;
        public int money;
        [Tooltip("Maximum measured world-units-per-second speed allowed for a drop-off.")]
        [Min(0f)] public float maxDropOffSpeed = 0.5f;
 
        [Header("Pickup")]
        [Tooltip("The child trigger used to find nearby passengers. Keep this separate from the body collider.")]
        [SerializeField] private CircleCollider2D pickupTrigger;
        [Tooltip("How close a hail passenger must be before showing its hailing indicator.")]
        [Min(0f)] public float hailRange = 8f;
        [Tooltip("Maximum speed for accepting a roadside hail. Terminal passengers have no speed limit.")]
        [Min(0f)] public float acceptSpeed = 1.25f;
        [Tooltip("A hailed passenger starts walking to the tricycle only when it has effectively stopped nearby.")]
        [Min(0f)] public float autoApproachSpeed = 1.25f;
        [SerializeField] private PassengerSpawner passengerSpawner;
 
        [Header("Route guidance")]
        public Pathfinder pathfinder;
        public LineRenderer routeLine;
        [Min(0.05f)] public float waypointReachedDistance = 0.75f;
        [Tooltip("How far past the road's edge the tricycle can stray before the route is recalculated.")]
        [Min(0.05f)] public float offRouteDistance = 2f;
        [Min(0f)] public float rerouteCooldown = 1.5f;
        [Tooltip("Half a road's width in world units. Driving anywhere within this of the route's centre line " +
                 "(either lane, cutting a corner) still counts as following the route.")]
        [Min(0.01f)] public float roadHalfWidth = 20f;
        [Tooltip("World-space thickness of the road guidance line.")]
        [Min(0.01f)] public float routeLineWidth = 0.16f;
        public bool drawRouteWhenNoLineRenderer = true;

        [Header("Direction arrow")]
        [Tooltip("Shows a compact arrow toward the next road waypoint instead of drawing the full route line.")]
        public bool useDirectionArrow = true;
        [Tooltip("How far ahead of the tricycle the direction arrow begins.")]
        [Min(0f)] public float directionArrowForwardOffset = 3f;
        [Min(0.5f)] public float directionArrowLength = 4f;
        [Min(0.1f)] public float directionArrowHeadLength = 1.15f;
        [Min(0.01f)] public float directionArrowWidth = 0.18f;
        public Color directionArrowColor = new Color(1f, 0.86f, 0.1f, 1f);
        [Tooltip("How far along the route the arrow aims, so it starts turning before a corner. 0 aims at the next waypoint.")]
        [Min(0f)] public float directionArrowLookAhead = 8f;
        [Tooltip("Seconds the arrow takes to settle on a new direction. 0 turns instantly.")]
        [Min(0f)] public float directionArrowTurnSmoothing = 0.15f;

        private readonly HashSet<Passenger> nearbyPassengers = new HashSet<Passenger>();
        private readonly Dictionary<Passenger, int> passengerOverlapCounts = new Dictionary<Passenger, int>();
        private readonly Dictionary<Destination, int> destinationOverlapCounts = new Dictionary<Destination, int>();
        private readonly List<PassengerRideData> riders = new List<PassengerRideData>();
        private readonly List<Vector2> currentRoute = new List<Vector2>();
 
        private Destination currentDestination;
        private Destination routeDestination;
        private Vector2 previousPosition;
        private float measuredSpeed;
        private float nextRerouteTime;
        private int nextWaypointIndex;
        // Where the tricycle was on the road when the route was calculated; the first leg starts here.
        private Vector2 routeOrigin;
        // [Story] A property so every message also records WHEN it was set; the HUD shows it as a
        // short toast instead of a banner that never goes away.
        private string interactionMessage = string.Empty;
        private string lastInteractionMessage
        {
            get => interactionMessage;
            set
            {
                interactionMessage = value ?? string.Empty;
                LastInteractionMessageTime = Time.unscaledTime;
            }
        }
        private LineRenderer directionArrowShaft;
        private LineRenderer directionArrowLeftHead;
        private LineRenderer directionArrowRightHead;
        private Vector2 arrowDirection;
        private bool arrowDirectionValid;

        public int TotalRiderFare
        {
            get
            {
                int total = 0;
 
                for (int i = 0; i < riders.Count; i++)
                {
                    if (riders[i] != null)
                        total += riders[i].Fare;
                }
 
                return total;
            }
        }
        public IReadOnlyList<PassengerRideData> Riders => riders;
        public IReadOnlyList<Vector2> CurrentRoute => currentRoute;
        public int RiderCount => riders.Count;
        public int OccupancyCount => riders.Count;
        public float CurrentSpeed => measuredSpeed;
        public Destination CurrentDestination => currentDestination;
        public Destination RouteDestination => routeDestination;
        public PassengerSpawner PassengerSpawner => passengerSpawner;
        public Passenger CurrentAcceptPassenger => FindClosestAcceptPassenger();
        public bool HasRoute => currentRoute.Count > 0;
        public string LastInteractionMessage => lastInteractionMessage;
        /// <summary>[Story] Unscaled time when the message was last set (for toast-style display).</summary>
        public float LastInteractionMessageTime { get; private set; } = -999f;
 
        public bool HasNextWaypoint => nextWaypointIndex >= 0 && nextWaypointIndex < currentRoute.Count;
        public Vector2 NextWaypoint => HasNextWaypoint ? currentRoute[nextWaypointIndex] : Vector2.zero;

        public Destination CurrentDropOffDestination => FindDropOffDestination();
        public bool TryDropOff() => !InteractionLocked && TryDropOffAtCurrentDestination();

        // ------------------------------------------------------------------ [Story] hooks
        // Everything in this block is additive. Random passengers behave exactly as before.

        /// <summary>Raised after any rider (random or scripted) is in the tricycle.</summary>
        public event System.Action<PassengerRideData> RiderBoarded;

        /// <summary>
        /// Raised after any rider is dropped off, with the fare they actually paid (after collision
        /// penalties). Payment to the PlayerWallet / ChapterProgression is done by listeners
        /// (GameModeController, StoryRideDirector); <see cref="money"/> is still counted here for the debug HUD.
        /// </summary>
        public event System.Action<PassengerRideData, int> RiderDelivered;

        /// <summary>
        /// While true, E / Accept / Drop Off do nothing. Set during dialogue so a key press
        /// cannot pick up or drop off someone behind the dialogue box.
        /// </summary>
        public bool InteractionLocked { get; set; }

        private readonly List<IPickupProvider> pickupProviders = new List<IPickupProvider>();

        public void AddPickupProvider(IPickupProvider provider)
        {
            if (provider != null && !pickupProviders.Contains(provider)) pickupProviders.Add(provider);
        }

        public void RemovePickupProvider(IPickupProvider provider)
        {
            pickupProviders.Remove(provider);
        }

        /// <summary>Shows a line in the same message bar the passenger system already uses.</summary>
        public void SetInteractionMessage(string message)
        {
            lastInteractionMessage = message ?? string.Empty;
        }

        /// <summary>
        /// Why a scripted rider cannot board right now (full, too fast), or empty when boarding is allowed.
        /// Same rules as a roadside hail.
        /// </summary>
        public string GetBoardingBlocker()
        {
            if (RiderCount >= Mathf.Max(0, capacity)) return "The tricycle is full.";
            if (measuredSpeed > Mathf.Max(0f, acceptSpeed)) return $"Slow below {acceptSpeed:0.0} to let them board.";
            return string.Empty;
        }

        /// <summary>
        /// Puts a scripted rider (story character) in the tricycle. No physical NPC walks over; the
        /// caller hides its own NPC. The rider then uses the normal route guidance, collision
        /// penalties and drop-off.
        /// </summary>
        public bool TryAddScriptedRider(PassengerRideData rider, out string blocker)
        {
            blocker = string.Empty;
            if (rider == null || rider.Destination == null)
            {
                blocker = "This ride has no destination.";
                return false;
            }
            if (riders.Contains(rider))
            {
                blocker = "Already riding.";
                return false;
            }
            if (RiderCount >= Mathf.Max(0, capacity))
            {
                blocker = "The tricycle is full.";
                return false;
            }

            riders.Add(rider);
            string who = string.IsNullOrEmpty(rider.RiderName) ? "Passenger" : rider.RiderName;
            lastInteractionMessage = $"{who} boarded! Destination: {DisplayName(rider.Destination)}. Fare: {rider.Fare}.";
            RiderBoarded?.Invoke(rider);
            CalculateRoute(rider.Destination);
            return true;
        }

        /// <summary>
        /// Removes riders without paying them (e.g. story day ended while they were still aboard).
        /// Returns how many were removed. Route guidance moves to the next rider or clears.
        /// </summary>
        public int RemoveRiders(System.Predicate<PassengerRideData> match)
        {
            if (match == null) return 0;

            int removed = 0;
            for (int index = riders.Count - 1; index >= 0; index--)
            {
                PassengerRideData rider = riders[index];
                if (rider == null || !match(rider)) continue;

                riders.RemoveAt(index);
                collisionCounts.Remove(rider);
                penalizedRiders.Remove(rider);
                removed++;
            }

            if (removed > 0) RouteToNextRiderOrClear();
            return removed;
        }

        public float RemainingRouteDistance
        {
            get
            {
                if (!HasNextWaypoint) return 0f;
 
                float distance = Vector2.Distance(transform.position, currentRoute[nextWaypointIndex]);
                for (int index = nextWaypointIndex; index < currentRoute.Count - 1; index++)
                    distance += Vector2.Distance(currentRoute[index], currentRoute[index + 1]);
                return distance;
            }
        }
 
        private void Awake()
        {
            if (!Passenger.IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }
 
            if (pickupTrigger == null) pickupTrigger = FindPickupTrigger();
            if (passengerSpawner == null) passengerSpawner = FindFirstObjectByType<PassengerSpawner>();
            if (pathfinder == null) pathfinder = FindFirstObjectByType<Pathfinder>();
            ConfigureRouteLine();
            if (useDirectionArrow && routeLine != null) routeLine.positionCount = 0;
            EnsureDirectionArrow();
            SetDirectionArrowVisible(false);
            previousPosition = transform.position;
            vehicleController = GetComponent<TricycleController>();
 
            if (vehicleController != null)
                vehicleController.OnCollisionEntered += HandleVehicleCollision;
            else
                Debug.LogWarning("TricycleController not found. Fare penalties disabled.", this);
        }
 
        private void OnDestroy()
        {
            if (vehicleController != null)
                vehicleController.OnCollisionEntered -= HandleVehicleCollision;

            DestroyDirectionArrow();
        }

        private void HandleVehicleCollision()
        {
            if (riders.Count == 0 || farePenaltyPerCollision <= 0)
                return;

            int threshold = Mathf.Max(1, collisionsPerPenalty);
            int totalDeducted = 0;
            int penalizedCount = 0;

            for (int i = 0; i < riders.Count; i++)
            {
                PassengerRideData rider = riders[i];
                if (rider == null || penalizedRiders.Contains(rider))
                    continue; // already penalized once, ignore further collisions

                collisionCounts.TryGetValue(rider, out int count);
                count++;
                collisionCounts[rider] = count;

                if (count < threshold)
                    continue;

                int deducted = rider.ApplyFarePenalty(farePenaltyPerCollision);
                penalizedRiders.Add(rider); // never penalize this rider again
                if (deducted > 0)
                {
                    totalDeducted += deducted;
                    penalizedCount++;
                }
            }

            lastInteractionMessage = totalDeducted > 0
                ? $"Collision! {penalizedCount} passenger(s) lost fare: ₱{totalDeducted} total."
                : "Collision!";

            Debug.Log(lastInteractionMessage, this);
        }

        private void Update()
        {
            CleanupTracking();
            UpdateApproachingPassenger();
            UpdateRouteGuidance();

#if ENABLE_INPUT_SYSTEM
    Keyboard keyboard = Keyboard.current;
    if (keyboard != null && keyboard.eKey.wasPressedThisFrame) TryInteract();
#else
            if (Input.GetKeyDown(KeyCode.E)) TryInteract();
#endif
        }

        private void FixedUpdate()
        {
            // Deliberately based on actual position change, not Rigidbody2D.velocity. This remains
            // compatible with force-, velocity-, and transform-position-based movement controllers.
            Vector2 currentPosition = transform.position;
            measuredSpeed = Vector2.Distance(currentPosition, previousPosition) / Time.fixedDeltaTime;
            previousPosition = currentPosition;
        }
 
        private void OnTriggerEnter2D(Collider2D other)
        {
            Passenger passenger = other.GetComponentInParent<Passenger>();
            if (passenger != null) RegisterPassengerOverlap(passenger);
 
            Destination destination = other.GetComponentInParent<Destination>();
            if (destination != null) RegisterDestinationOverlap(destination);
        }
 
        private void OnTriggerExit2D(Collider2D other)
        {
            Passenger passenger = other.GetComponentInParent<Passenger>();
            if (passenger != null) UnregisterPassengerOverlap(passenger);
 
            Destination destination = other.GetComponentInParent<Destination>();
            if (destination != null) UnregisterDestinationOverlap(destination);
        }
 
        /// Called by the OnGUI button, or internally when E is pr
        public bool TryAcceptCurrentPassenger()
        {
            if (InteractionLocked) return false;
            return TryAcceptPassenger(CurrentAcceptPassenger);
        }
 
        /// Lets PassengerSpawner immediately remove a culled or accepted NPC from tri
        public void ForgetPassenger(Passenger passenger)
        {
            if (passenger == null) return;
            nearbyPassengers.Remove(passenger);
            passengerOverlapCounts.Remove(passenger);
            if (approachingPassenger == passenger) approachingPassenger = null;
        }
 
        public string GetAcceptBlocker(Passenger passenger)
        {
            if (passenger == null) return "Stop near a passenger who is hailing.";
            if (RiderCount >= Mathf.Max(0, capacity)) return "The tricycle is full.";
            if (passenger.IsHailPassenger && measuredSpeed > Mathf.Max(0f, acceptSpeed))
                return $"Slow below {acceptSpeed:0.0} to accept this hail.";
            return string.Empty;
        }
 
        private void TryInteract()
        {
            // [Story] Nothing happens while a dialogue is open or the game is paused.
            if (InteractionLocked || Time.timeScale <= 0f) return;

            // A matching destination consumes E even when too fast, so a failed high-speed drop
            // cannot accidentally accept a passenger in the same trigger volume.
            if (TryDropOffAtCurrentDestination()) return;

            // [Story] Scripted pickups (story characters) get the press before random passengers.
            for (int index = 0; index < pickupProviders.Count; index++)
            {
                IPickupProvider provider = pickupProviders[index];
                if (provider != null && provider.TryPickup(this)) return;
            }

            TryAcceptCurrentPassenger();
        }
 
        private bool TryAcceptPassenger(Passenger passenger)
        {
            if (passenger == null || !IsPassengerCloseEnoughToAccept(passenger))
                return false;
 
            if (approachingPassenger != null)
            {
                lastInteractionMessage = "Another passenger is already approaching.";
                return false;
            }
 
            string blocker = GetAcceptBlocker(passenger);
 
            if (!string.IsNullOrEmpty(blocker))
            {
                lastInteractionMessage = blocker;
                return false;
            }
 
            if (!IsAcceptablePassengerState(passenger))
                return false;
 
            if (pickupTrigger == null)
            {
                lastInteractionMessage = "Pickup Trigger is not assigned.";
                return false;
            }
 
            return BeginPassengerApproach(passenger);
        }

        private bool BeginPassengerApproach(Passenger passenger)
        {
            if (passenger == null || pickupTrigger == null) return false;
            if (!passenger.BeginApproach(pickupTrigger.transform)) return false;

            approachingPassenger = passenger;
            lastInteractionMessage = "Passenger is approaching the tricycle.";
            return true;
        }
 
        private void UpdateApproachingPassenger()
    {
        if (approachingPassenger == null)
            return;
 
        if (approachingPassenger.State != PassengerState.Approaching)
        {
            approachingPassenger = null;
            return;
        }
 
        if (!approachingPassenger.HasReachedApproachTarget)
            return;
 
        CompletePassengerBoarding();
    }
 
    private void CompletePassengerBoarding()
    {
        Passenger passenger = approachingPassenger;
 
        if (passenger == null)
        {
            approachingPassenger = null;
            return;
        }
 
        if (!passenger.BeginRide())
        {
            approachingPassenger = null;
            return;
        }
 
        PassengerRideData rider = passenger.CreateRideData();
 
        if (rider == null)
        {
            approachingPassenger = null;
            return;
        }
 
        PassengerSpawner owner = passenger.Owner != null
            ? passenger.Owner
            : passengerSpawner;
 
        riders.Add(rider);
 
        ForgetPassenger(passenger);
 
        approachingPassenger = null;
 
        if (owner != null)
            owner.ReturnToPool(passenger);
        else
            passenger.gameObject.SetActive(false);
 
        lastInteractionMessage =
            $"Passenger boarded! Destination: {DisplayName(rider.Destination)}. Fare: {rider.Fare}.";

        RiderBoarded?.Invoke(rider); // [Story]
        CalculateRoute(rider.Destination);
    }
 
        private bool TryDropOffAtCurrentDestination()
        {
            Destination dropOffDestination = FindDropOffDestination();
            if (dropOffDestination == null) return false;
 
            for (int index = 0; index < riders.Count; index++)
            {
                PassengerRideData rider = riders[index];
                if (rider == null || rider.Destination != dropOffDestination) continue;
 
                if (measuredSpeed > Mathf.Max(0f, maxDropOffSpeed))
                {
                    lastInteractionMessage = $"Slow below {maxDropOffSpeed:0.0} to drop off at {DisplayName(dropOffDestination)}.";
                    return true;
                }
 
                int paidFare = rider.Fare;
                money += paidFare;
                rider.MarkDelivered();
                collisionCounts.Remove(rider);
                penalizedRiders.Remove(rider);
                rider.Retire();
                riders.RemoveAt(index);
                lastInteractionMessage = $"Dropped off at {DisplayName(dropOffDestination)}. +{paidFare}";

                if (routeDestination == dropOffDestination)
                    RouteToNextRiderOrClear();

                // [Story] Listeners pay the real wallet / chapter goal and play drop-off dialogue.
                RiderDelivered?.Invoke(rider, paidFare);
                return true;
            }
 
            return false;
        }

        private Destination FindDropOffDestination()
        {
            Destination closest = null;
            float closestDistanceSqr = float.PositiveInfinity;
            Vector2 position = transform.position;

            for (int index = 0; index < riders.Count; index++)
            {
                PassengerRideData rider = riders[index];
                Destination destination = rider != null ? rider.Destination : null;
                if (destination == null) continue;

                float radius = Mathf.Max(0.05f, destination.dropOffRadius);
                float distanceSqr = (position - destination.RouteStopPosition).sqrMagnitude;
                if (distanceSqr > radius * radius || distanceSqr >= closestDistanceSqr) continue;

                closest = destination;
                closestDistanceSqr = distanceSqr;
            }

            return closest;
        }
 
        private Passenger FindClosestAcceptPassenger()
        {
            Passenger closest = null;
            float closestDistanceSqr = float.PositiveInfinity;
            Vector2 origin = transform.position;
 
            foreach (Passenger passenger in nearbyPassengers)
            {
                if (!IsAcceptablePassengerState(passenger)) continue;
 
                float distanceSqr = ((Vector2)passenger.transform.position - origin).sqrMagnitude;
                if (distanceSqr >= closestDistanceSqr) continue;
                closestDistanceSqr = distanceSqr;
                closest = passenger;
            }

            // Roadside hails may start their walk from the sidewalk before their collider enters
            // the small boarding trigger. This lets the driver stop beside a caller, press E,
            // and watch the passenger walk to the tricycle rather than requiring a road overlap.
            Passenger[] allPassengers = FindObjectsByType<Passenger>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            float hailRangeSqr = Mathf.Max(0f, hailRange);
            hailRangeSqr *= hailRangeSqr;
            for (int index = 0; index < allPassengers.Length; index++)
            {
                Passenger passenger = allPassengers[index];
                if (passenger == null || !passenger.IsHailPassenger || passenger.State != PassengerState.Hailing)
                    continue;

                float distanceSqr = ((Vector2)passenger.transform.position - origin).sqrMagnitude;
                if (distanceSqr > hailRangeSqr || distanceSqr >= closestDistanceSqr) continue;
                closestDistanceSqr = distanceSqr;
                closest = passenger;
            }
 
            return closest;
        }

        private bool IsPassengerCloseEnoughToAccept(Passenger passenger)
        {
            if (nearbyPassengers.Contains(passenger)) return true;
            if (!passenger.IsHailPassenger || passenger.State != PassengerState.Hailing) return false;

            float range = Mathf.Max(0f, hailRange);
            return ((Vector2)passenger.transform.position - (Vector2)transform.position).sqrMagnitude <= range * range;
        }
 
        private static bool IsAcceptablePassengerState(Passenger passenger)
        {
            if (passenger == null) return false;
            return passenger.IsHailPassenger
                ? passenger.State == PassengerState.Hailing
                : passenger.IsTerminalPassenger && passenger.State == PassengerState.Waiting;
        }
 
        private void RegisterPassengerOverlap(Passenger passenger)
        {
            if (passenger == null || passenger.State == PassengerState.Inactive) return;
            passengerOverlapCounts.TryGetValue(passenger, out int count);
            passengerOverlapCounts[passenger] = count + 1;
            nearbyPassengers.Add(passenger);
        }
 
        private void UnregisterPassengerOverlap(Passenger passenger)
        {
            if (passenger == null || !passengerOverlapCounts.TryGetValue(passenger, out int count)) return;
            if (count <= 1) ForgetPassenger(passenger);
            else passengerOverlapCounts[passenger] = count - 1;
        }
 
        private void RegisterDestinationOverlap(Destination destination)
        {
            if (destination == null) return;
            destinationOverlapCounts.TryGetValue(destination, out int count);
            destinationOverlapCounts[destination] = count + 1;
            currentDestination = destination;
        }
 
        private void UnregisterDestinationOverlap(Destination destination)
        {
            if (destination == null || !destinationOverlapCounts.TryGetValue(destination, out int count)) return;
            if (count <= 1)
            {
                destinationOverlapCounts.Remove(destination);
                if (currentDestination == destination) RefreshCurrentDestination();
            }
            else destinationOverlapCounts[destination] = count - 1;
        }
 
        private void RefreshCurrentDestination()
        {
            currentDestination = null;
            foreach (KeyValuePair<Destination, int> pair in destinationOverlapCounts)
            {
                if (pair.Key == null || pair.Value <= 0) continue;
                currentDestination = pair.Key;
                break;
            }
        }
 
        private void CleanupTracking()
        {
            nearbyPassengers.RemoveWhere(passenger => passenger == null || passenger.State == PassengerState.Inactive);
 
            List<Passenger> invalidKeys = null;
            foreach (KeyValuePair<Passenger, int> pair in passengerOverlapCounts)
            {
                if (pair.Key != null && pair.Key.State != PassengerState.Inactive) continue;
                if (invalidKeys == null) invalidKeys = new List<Passenger>();
                invalidKeys.Add(pair.Key);
            }
            if (invalidKeys != null)
            {
                for (int index = 0; index < invalidKeys.Count; index++) passengerOverlapCounts.Remove(invalidKeys[index]);
            }
        }
 
        private void CalculateRoute(Destination destination)
        {
            routeDestination = destination;
            currentRoute.Clear();
            nextWaypointIndex = 0;
 
            if (destination == null) { DrawRoute(); return; }
            EnsureRouteLine();
            if (pathfinder == null) pathfinder = FindFirstObjectByType<Pathfinder>();
            if (pathfinder == null)
            {
                lastInteractionMessage = "Ride accepted, but no Pathfinder is assigned for route guidance.";
                DrawRoute();
                return;
            }
 
            Vector2 routeStop = destination.RouteStopPosition;
            List<Vector2> path = pathfinder.FindPath(transform.position, routeStop, out _);
            if (path.Count == 0)
            {
                // Map_James 1 has a fixed, authored road network. Falling back to it prevents a
                // transient graph-initialization problem from removing all driver guidance.
                if (!MapJamesOneRuntimeRouteSetup.TryBuildFallbackRoadRoute(transform.position, destination, path))
                {
                    lastInteractionMessage = "Ride accepted, but the road graph has no route to that destination.";
                    DrawRoute();
                    return;
                }
            }

            // Pathfinder intentionally returns graph nodes only. Keep those road nodes, then add
            // the actual destination as the final waypoint; DrawRoute prepends the live tricycle
            // position every frame. This makes the visible line continuous at both ends instead
            // of looking detached whenever the vehicle has moved off its snapped start node.
            // The first leg runs from the tricycle's spot on its road to the first node. Nodes are not
            // dropped here: a lane offset made the tricycle look "past" nodes it had not reached, which
            // skipped corners and aimed the arrow through buildings. UpdateRouteProgress picks the leg.
            Vector2 pos = transform.position;
            routeOrigin = pathfinder.TryGetNearestRoadPoint(pos, out Vector2 onRoad) ? onRoad : pos;

            for (int index = 0; index < path.Count; index++)
                AddRoutePoint(path[index]);
            AddRoutePoint(routeStop);

            nextWaypointIndex = 0;
            UpdateRouteProgress(pos);
            nextRerouteTime = Time.time + Mathf.Max(0f, rerouteCooldown);
            DrawRoute();
        }
 
        private void UpdateRouteGuidance()
        {
            if (currentRoute.Count == 0)
            {
                SetDirectionArrowVisible(false);
                return;
            }

            Vector2 p = transform.position;
            UpdateRouteProgress(p);

            // Off route means off the route's road: farther than half a road from its centre line.
            float offRouteLimit = Mathf.Max(0.01f, roadHalfWidth) + Mathf.Max(0.05f, offRouteDistance);
            if (routeDestination != null && DistanceToRemainingRoute(p) > offRouteLimit &&
                Time.time >= nextRerouteTime)
            {
                CalculateRoute(routeDestination);
            }
 
            // The route's first rendered point follows the tricycle, so it never leaves a stale
            // disconnected segment behind as the player drives.
            DrawRoute();
            DrawDebugRouteIfNeeded();
        }
 
        private void AddRoutePoint(Vector2 point)
        {
            const float duplicateDistanceSqr = 0.0001f;
            if (currentRoute.Count > 0 && (currentRoute[currentRoute.Count - 1] - point).sqrMagnitude <= duplicateDistanceSqr)
                return;
 
            currentRoute.Add(point);
        }
 
        /// Moves to the route leg the tricycle is closest to, looking a few legs ahead. Unlike a
        /// "passed the waypoint" test, this is not fooled by driving in a lane beside the centre line.
        private void UpdateRouteProgress(Vector2 position)
        {
            if (nextWaypointIndex >= currentRoute.Count) return;

            const int legsAhead = 3;
            int lastLeg = Mathf.Min(currentRoute.Count - 1, nextWaypointIndex + legsAhead);
            int closestLeg = nextWaypointIndex;
            float closestDistance = float.PositiveInfinity;
            for (int index = nextWaypointIndex; index <= lastLeg; index++)
            {
                float distance = DistanceToSegment(position, LegStart(index), currentRoute[index]);
                if (distance >= closestDistance - 0.0001f) continue; // a tie stays on the earlier leg
                closestLeg = index;
                closestDistance = distance;
            }
            nextWaypointIndex = closestLeg;

            int stopIndex = currentRoute.Count - 1;
            if (nextWaypointIndex == stopIndex &&
                Vector2.Distance(position, currentRoute[stopIndex]) <= Mathf.Max(0.05f, waypointReachedDistance))
                nextWaypointIndex = currentRoute.Count;
        }

        /// Start of the leg that ends at currentRoute[index].
        private Vector2 LegStart(int index) => index > 0 ? currentRoute[index - 1] : routeOrigin;

        private float DistanceToRemainingRoute(Vector2 position)
        {
            if (currentRoute.Count == 0) return 0f;
            if (nextWaypointIndex >= currentRoute.Count)
                return Vector2.Distance(position, currentRoute[currentRoute.Count - 1]);

            // Includes the leg the tricycle is on, not only the legs after its next waypoint.
            float closest = DistanceToSegment(position, LegStart(nextWaypointIndex), currentRoute[nextWaypointIndex]);
            for (int index = nextWaypointIndex; index < currentRoute.Count - 1; index++)
                closest = Mathf.Min(closest, DistanceToSegment(position, currentRoute[index], currentRoute[index + 1]));
            return closest;
        }
 
        private void RouteToNextRiderOrClear()
        {
            if (riders.Count > 0) CalculateRoute(riders[0].Destination);
            else ClearRoute();
        }
 
        private void ClearRoute()
        {
            currentRoute.Clear();
            routeDestination = null;
            nextWaypointIndex = 0;
            DrawRoute();
        }
 
        private void DrawRoute()
        {
            if (useDirectionArrow)
            {
                if (routeLine != null) routeLine.positionCount = 0;
                UpdateDirectionArrow();
                return;
            }

            SetDirectionArrowVisible(false);
            if (routeLine == null) return;
 
            ConfigureRouteLine();
            if (currentRoute.Count == 0)
            {
                routeLine.positionCount = 0;
                return;
            }
 
            // Point zero deliberately updates every frame. The remaining points are the graph
            // route followed by the real Destination transform, yielding a visually complete
            // tricycle -> road graph -> destination path.
            routeLine.positionCount = currentRoute.Count + 1;
            routeLine.SetPosition(0, transform.position);
            for (int index = 0; index < currentRoute.Count; index++)
                routeLine.SetPosition(index + 1, currentRoute[index]);
        }
 
        private void DrawDebugRouteIfNeeded()
        {
            if (!drawRouteWhenNoLineRenderer || routeLine != null) return;
            Vector2 previous = transform.position;
            for (int index = 0; index < currentRoute.Count; index++)
            {
                Debug.DrawLine(previous, currentRoute[index], Color.yellow);
                previous = currentRoute[index];
            }
        }
 
        private void ConfigureRouteLine()
        {
            if (routeLine == null) return;
 
            routeLine.useWorldSpace = true;
            routeLine.widthMultiplier = Mathf.Max(0.01f, routeLineWidth);
            routeLine.numCornerVertices = 4;
            routeLine.numCapVertices = 4;
            routeLine.enabled = true;
            routeLine.sortingOrder = 50;
            if (routeLine.sharedMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null) routeLine.sharedMaterial = new Material(shader);
            }
            routeLine.startColor = new Color(1f, 0.86f, 0.1f, 1f);
            routeLine.endColor = new Color(0.1f, 0.82f, 1f, 1f);
        }

        private void EnsureRouteLine()
        {
            if (routeLine == null) routeLine = GetComponent<LineRenderer>();
            if (routeLine == null) routeLine = gameObject.AddComponent<LineRenderer>();
            ConfigureRouteLine();
        }

        private void EnsureDirectionArrow()
        {
            if (!useDirectionArrow || directionArrowShaft != null) return;

            Transform existing = transform.Find("RouteDirectionArrow");
            GameObject root = existing != null ? existing.gameObject : new GameObject("RouteDirectionArrow");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;

            directionArrowShaft = CreateArrowPart(root.transform, "Shaft");
            directionArrowLeftHead = CreateArrowPart(root.transform, "HeadLeft");
            directionArrowRightHead = CreateArrowPart(root.transform, "HeadRight");
        }

        private LineRenderer CreateArrowPart(Transform parent, string name)
        {
            Transform part = parent.Find(name);
            GameObject objectPart = part != null ? part.gameObject : new GameObject(name);
            objectPart.transform.SetParent(parent, false);
            LineRenderer line = objectPart.GetComponent<LineRenderer>();
            if (line == null) line = objectPart.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = Mathf.Max(0.01f, directionArrowWidth);
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.sortingOrder = 100;
            line.startColor = directionArrowColor;
            line.endColor = directionArrowColor;
            if (line.sharedMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null) line.sharedMaterial = new Material(shader);
            }
            return line;
        }

        private void UpdateDirectionArrow()
        {
            EnsureDirectionArrow();
            if (!HasNextWaypoint || directionArrowShaft == null)
            {
                SetDirectionArrowVisible(false);
                return;
            }

            Vector2 position = transform.position;
            Vector2 wanted = WantedArrowDirection(position);
            if (wanted.sqrMagnitude <= 0.0001f)
            {
                SetDirectionArrowVisible(false);
                return;
            }

            Vector2 direction = SmoothArrowDirection(wanted.normalized);
            // Shrink only near the final stop, not before every waypoint.
            float length = Mathf.Min(Mathf.Max(0.5f, directionArrowLength), RemainingRouteDistance);
            Vector2 start = (Vector2)transform.position
                + direction * Mathf.Max(0f, directionArrowForwardOffset);
            Vector2 tip = start + direction * length;
            float headLength = Mathf.Min(Mathf.Max(0.1f, directionArrowHeadLength), length * 0.45f);
            Vector2 left = tip + (Vector2)(Quaternion.Euler(0f, 0f, 145f) * direction) * headLength;
            Vector2 right = tip + (Vector2)(Quaternion.Euler(0f, 0f, -145f) * direction) * headLength;

            SetArrowPart(directionArrowShaft, start, tip);
            SetArrowPart(directionArrowLeftHead, tip, left);
            SetArrowPart(directionArrowRightHead, tip, right);
            SetDirectionArrowVisible(true);
        }

        /// The way to drive from here. Near the stop it points straight at the stop. Otherwise it
        /// follows the route from the tricycle's spot on its current leg, so driving in a lane does not
        /// tilt it toward the buildings, and once the tricycle has left the route's road it turns back
        /// toward the route instead of pointing sideways.
        private Vector2 WantedArrowDirection(Vector2 position)
        {
            float roadHalf = Mathf.Max(0.01f, roadHalfWidth);
            Vector2 stop = currentRoute[currentRoute.Count - 1];
            if (Vector2.Distance(position, stop) <= roadHalf) return stop - position;

            Vector2 waypoint = currentRoute[nextWaypointIndex];
            Vector2 onRoute = ClosestPointOnSegment(position, LegStart(nextWaypointIndex), waypoint);
            Vector2 along = (LookAheadPoint(onRoute, directionArrowLookAhead) - onRoute).normalized;
            if (along.sqrMagnitude <= 0.0001f) along = (waypoint - position).normalized;

            float away = Vector2.Distance(position, onRoute);
            float back = Mathf.Clamp01((away - roadHalf * 0.5f) / (roadHalf * 0.5f));
            if (back <= 0f) return along;
            return Vector2.Lerp(along, (onRoute - position).normalized, back);
        }

        /// A point the given distance ahead along the remaining route. Aiming here makes the arrow
        /// turn gradually through a corner instead of snapping when the waypoint is passed.
        private Vector2 LookAheadPoint(Vector2 position, float distance)
        {
            if (distance <= 0f) return currentRoute[nextWaypointIndex];

            Vector2 from = position;
            for (int index = nextWaypointIndex; index < currentRoute.Count; index++)
            {
                Vector2 to = currentRoute[index];
                float segment = Vector2.Distance(from, to);
                if (segment > 0f && segment >= distance) return from + (to - from) * (distance / segment);
                distance -= segment;
                from = to;
            }
            return currentRoute[currentRoute.Count - 1];
        }

        /// Eases the drawn arrow toward the wanted direction; the first frame after it appears snaps.
        private Vector2 SmoothArrowDirection(Vector2 wanted)
        {
            if (!arrowDirectionValid || directionArrowTurnSmoothing <= 0f)
            {
                arrowDirection = wanted;
                arrowDirectionValid = true;
                return arrowDirection;
            }

            float current = Mathf.Atan2(arrowDirection.y, arrowDirection.x) * Mathf.Rad2Deg;
            float target = Mathf.Atan2(wanted.y, wanted.x) * Mathf.Rad2Deg;
            float blend = 1f - Mathf.Exp(-Time.deltaTime / directionArrowTurnSmoothing);
            float angle = Mathf.LerpAngle(current, target, blend) * Mathf.Deg2Rad;
            arrowDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            return arrowDirection;
        }

        private static void SetArrowPart(LineRenderer line, Vector2 start, Vector2 end)
        {
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        private void SetDirectionArrowVisible(bool visible)
        {
            if (!visible) arrowDirectionValid = false;
            if (directionArrowShaft != null) directionArrowShaft.enabled = visible;
            if (directionArrowLeftHead != null) directionArrowLeftHead.enabled = visible;
            if (directionArrowRightHead != null) directionArrowRightHead.enabled = visible;
        }

        private void DestroyDirectionArrow()
        {
            if (directionArrowShaft == null) return;
            Transform root = directionArrowShaft.transform.parent;
            if (root != null) Destroy(root.gameObject);
            directionArrowShaft = null;
            directionArrowLeftHead = null;
            directionArrowRightHead = null;
        }
 
        private CircleCollider2D FindPickupTrigger()
        {
            CircleCollider2D[] circles = GetComponentsInChildren<CircleCollider2D>(true);
            for (int index = 0; index < circles.Length; index++)
            {
                if (circles[index].isTrigger && circles[index].transform != transform)
                    return circles[index];
            }
 
            return null;
        }
 
        private void OnDrawGizmosSelected()
        {
            if (pickupTrigger == null) pickupTrigger = FindPickupTrigger();
 
            Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.9f);
            if (pickupTrigger == null)
            {
                Gizmos.DrawWireSphere(transform.position, 2f);
                return;
            }
 
            Vector3 centre = pickupTrigger.transform.TransformPoint(pickupTrigger.offset);
            Vector3 scale = pickupTrigger.transform.lossyScale;
            float radius = pickupTrigger.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            Gizmos.DrawWireSphere(centre, radius);
        }
 
        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            return Vector2.Distance(point, ClosestPointOnSegment(point, start, end));
        }

        private static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSqr = segment.sqrMagnitude;
            if (lengthSqr <= Mathf.Epsilon) return start;
            float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSqr);
            return start + segment * t;
        }
 
        private static string DisplayName(Destination destination)
        {
            return destination != null ? destination.displayName : "Unknown destination";
        }
    }
}
