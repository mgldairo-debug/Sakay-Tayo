using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
 
namespace SakayTayo.Passengers
{
    /// Scene-local, distance-driven passenger scheduler. It prewarms a Queue&lt;Passenger&gt; in Awake,
    /// then only checks proximity on a timer; no Instantiate or Destroy occurs during play.
    [DisallowMultipleComponent]
    public class PassengerSpawner : MonoBehaviour
    {
        [Header("References")]
        public Passenger passengerPrefab;
        public Transform tricycle;
        public Camera spawnCamera;
        public Transform[] hailSpots;
        public TerminalZone[] terminalZones;
        public Destination[] destinations;
        public FareMatrix fareMatrix;
        [Tooltip("Optional inactive-object parent used by the prewarmed pool.")]
        public Transform poolParent;
 
        [Header("Distance spawning")]
        [Min(0)] public int maxActive = 6;
        [Min(0)] public int prewarmCount = 6;
        [Min(0f)] public float spawnRadius = 120f;
        [Min(0f)] public float despawnRadius = 130f;
        [Min(0.01f)] public float checkInterval = 0.5f;
        [Min(0f)] public float minTripDistance = 10f;
 
        [Header("Random arrivals")]
        [Tooltip("Delay before the first automatic passenger-arrival roll.")]
        [Min(0f)] public float initialSpawnDelay = 1f;
        [Tooltip("A random delay is chosen after every automatic spawn attempt. This prevents all available spots from filling at once.")]
        public Vector2 automaticSpawnDelayRange = new Vector2(1.5f, 3.5f);
 
        [Header("Debug")]
        public bool logSpawning;
 
 
        [Tooltip("Assign a pickup point for benchmarking.")]
        public Transform benchmarkPickupPoint;
 
        [Min(100)]
        public int benchmarkIterations = 10000;

        [Header("Benchmark CSV export")]
        [Tooltip("Appends one row per destination-algorithm benchmark run under Application.persistentDataPath/SakayTayoBenchmarks.")]
        public bool exportBenchmarkCsv = true;

        [Tooltip("File name written under Application.persistentDataPath/SakayTayoBenchmarks.")]
        public string benchmarkCsvFileName = "destination_benchmark.csv";
 
        private readonly Queue<Passenger> pooledPassengers = new Queue<Passenger>();
        private readonly HashSet<Passenger> pooledSet = new HashSet<Passenger>();
        private readonly List<Passenger> activePassengers = new List<Passenger>();
        private TricyclePassengerHandler handler;
        private float nextCheckTime;
        private float nextAutomaticSpawnTime;
        private bool warnedAboutMissingCamera;
 
        public int ActiveCount => activePassengers.Count;
        public int PooledCount => pooledPassengers.Count;
        public IReadOnlyList<Passenger> ActivePassengers => activePassengers;
 
        private void Awake()
        {
            Debug.Log("[SPAWNER TEST] Awake was called. Scene allowed: " 
                + Passenger.IsPassengersMiguelScene, this);
 
            if (!Passenger.IsPassengersMiguelScene)
            {
                Debug.LogError("[SPAWNER TEST] Spawner disabled because this scene is not allowed.", this);
                enabled = false;
                return;
            }
 
            ResolveReferences();
            PrewarmPool();
            if (fareMatrix != null) fareMatrix.Configure(hailSpots, terminalZones, destinations);
 
            Debug.Log("[SPAWNER TEST] Pool initialized. Prefab: "
                + (passengerPrefab != null)
                + " | Tricycle: " + (tricycle != null)
                + " | Camera: " + (spawnCamera != null)
                + " | Pooled passengers: " + PooledCount, this);
        }
 
        
        private void Update()
        {
            if (!Passenger.IsPassengersMiguelScene) return;
 
        #if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
 
            if (keyboard != null)
            {
                if (keyboard.f1Key.wasPressedThisFrame)
                    TryForceSpawnHailPassenger();
            }
        #endif
 
            if (Time.time < nextCheckTime) return;
 
            nextCheckTime = Time.time + Mathf.Max(0.01f, checkInterval);
            TickProximity();
        }
 
 
        private void OnValidate()
        {
            if (despawnRadius <= spawnRadius)
                despawnRadius = spawnRadius + 0.01f;
 
            automaticSpawnDelayRange.x = Mathf.Max(0.05f, automaticSpawnDelayRange.x);
            automaticSpawnDelayRange.y = Mathf.Max(automaticSpawnDelayRange.x, automaticSpawnDelayRange.y);
        }
 
 
        /// A normal scheduler attempt. It respects radius and camera-view culling and is also
        /// useful from test code or a temporary inspector button.
        public bool TrySpawnPassenger()
        {
            if (!Passenger.IsPassengersMiguelScene) return false;
            ResolveReferences();
            return TrySpawnOne(false);
        }
 
 
        /// F1's explicit test hook. It still requires an in-radius, unused hail spot and a pooled
        /// object, but it skips the automatic-arrival timer so a tester can force a case.
        public bool TryForceSpawnHailPassenger()
        {
            if (!Passenger.IsPassengersMiguelScene) return false;
            ResolveReferences();
            // F1 bypasses only the random arrival timer. It still honours distance and camera
            // culling, so this test hook cannot create a visible on-screen pop-in.
            return TrySpawnHail(false);
        }
 
        /// Returns a culled or accepted physical NPC to the pool without destroying it.
        public void ReturnToPool(Passenger passenger)
        {
            if (passenger == null || passenger.Owner != this) return;
 
            passenger.TerminalZone?.ReleasePassenger(passenger);
            handler?.ForgetPassenger(passenger);
            activePassengers.Remove(passenger);
            passenger.PrepareForPool();
            passenger.gameObject.SetActive(false);
 
            if (pooledSet.Add(passenger)) pooledPassengers.Enqueue(passenger);
            if (logSpawning) Debug.Log($"Passenger returned to pool. Active {ActiveCount}, pooled {PooledCount}.", this);
        }
 
        private void TickProximity()
        {
            ResolveReferences();
 
            if (tricycle == null)
            {
                Debug.LogError("[SPAWNER TEST] STOPPED: Tricycle reference is NULL.", this);
                return;
            }
 
            CleanupActivePassengers();
            UpdateHailStatesAndCull();
 
            Debug.Log("[SPAWNER TEST] TickProximity running."
                + " | Active: " + ActiveCount
                + " | Pooled: " + PooledCount
                + " | Tricycle: " + tricycle.position, this);
 
            if (activePassengers.Count >= Mathf.Max(0, maxActive))
            {
                Debug.LogWarning("[SPAWNER TEST] STOPPED: Maximum active passengers reached.", this);
                return;
            }
 
            if (Time.time < nextAutomaticSpawnTime)
            {
                Debug.Log("[SPAWNER TEST] Waiting for automatic spawn timer.", this);
                return;
            }
 
            bool spawned = TrySpawnOne(false);
 
            Debug.Log("[SPAWNER TEST] Spawn attempt result: " + spawned, this);
 
            ScheduleNextAutomaticSpawn();
        }
 
        private bool TrySpawnOne(bool ignoreCameraView)
        {
            if (passengerPrefab == null || tricycle == null || activePassengers.Count >= Mathf.Max(0, maxActive)) return false;
            if (!ignoreCameraView && !HasSpawnCamera()) return false;
 
            SpawnCandidate selected = default;
            int candidateCount = 0;
 
            if (hailSpots != null)
            {
                for (int i = 0; i < hailSpots.Length; i++)
                {
                    Transform spot = hailSpots[i];
                    if (spot == null) continue;

                    HailSpot hailSpot = spot.GetComponent<HailSpot>();
                    // No HailSpot or no allowPassengerSpawn means no spawn. Prevents road spawns.
                    if (hailSpot == null || !hailSpot.allowPassengerSpawn) continue;
                    if (IsPickupOccupied(spot)) continue;

                    // Spawn point is a real sidewalk point within spawnRadius of the tricycle.
                    if (!hailSpot.TryGetSpawnPoint(tricycle.position, spawnRadius, out Vector2 sidewalkPoint)) continue;

                    // Match traffic: a passenger may be prepared near the player, but only
                    // enters the world outside the current camera view.
                    if (!ignoreCameraView && IsVisibleToSpawnCamera(sidewalkPoint)) continue;

                    ConsiderCandidate(ref selected, ref candidateCount,
                        new SpawnCandidate(PassengerPickupType.Hail, spot, null, spot, sidewalkPoint));
                }
            }
 
            if (terminalZones != null)
            {
                for (int i = 0; i < terminalZones.Length; i++)
                {
                    TerminalZone terminal = terminalZones[i];
                    if (terminal == null || !terminal.allowPassengerSpawn
                        || !terminal.IsTricycleNearby(tricycle.position) || !terminal.CanRefill(Time.time)) continue;
                    if (!terminal.TryGetFreeSlot(out Transform slot) || !IsWithinSpawnRadius(terminal.transform.position)) continue;
                    if (!ignoreCameraView && (IsVisibleToSpawnCamera(terminal.transform.position) || IsVisibleToSpawnCamera(slot.position))) continue;

                    ConsiderCandidate(ref selected, ref candidateCount,
                        new SpawnCandidate(PassengerPickupType.Terminal, terminal.transform, terminal, slot, slot.position));
                }
            }
 
            Debug.Log("[SPAWNER TEST] Eligible spawn candidates: " + candidateCount, this);
 
            if (candidateCount == 0)
            {
                Debug.LogWarning("[SPAWNER TEST] STOPPED: No eligible hail spots or terminal zones.", this);
                return false;
            }
 
            Debug.Log("[SPAWNER TEST] Candidate selected: " + selected.pickupPoint.name, this);
 
            return SpawnCandidatePassenger(selected);
        }

        private bool TrySpawnHail(bool ignoreCameraView)
        {
            if (passengerPrefab == null || tricycle == null || activePassengers.Count >= Mathf.Max(0, maxActive)) return false;

            Transform selected = null;
            Vector2 selectedPoint = default;
            int validCount = 0;

            if (hailSpots != null)
            {
                for (int i = 0; i < hailSpots.Length; i++)
                {
                    Transform spot = hailSpots[i];
                    HailSpot hailSpot = spot != null ? spot.GetComponent<HailSpot>() : null;
                    if (hailSpot == null || !hailSpot.allowPassengerSpawn || IsPickupOccupied(spot)) continue;
                    if (!hailSpot.TryGetSpawnPoint(tricycle.position, spawnRadius, out Vector2 point)) continue;
                    if (!ignoreCameraView && IsVisibleToSpawnCamera(point)) continue;

                    validCount++;
                    if (Random.Range(0, validCount) == 0)
                    {
                        selected = spot;
                        selectedPoint = point;
                    }
                }
            }

            return selected != null && SpawnCandidatePassenger(
                new SpawnCandidate(PassengerPickupType.Hail, selected, null, selected, selectedPoint));
        }

        private bool SpawnCandidatePassenger(SpawnCandidate candidate)
        {
            Debug.Log("[SPAWNER TEST] Attempting passenger creation.", this);
 
            if (!ChooseDestination(candidate.pickupPoint, out Destination destination))
            {
                Debug.LogError("[SPAWNER TEST] STOPPED: No valid destination was selected.", this);
                return false;
            }
 
            Debug.Log("[SPAWNER TEST] Destination selected: " + destination.name, this);
 
            if (fareMatrix == null || !fareMatrix.TryGetFare(candidate.pickupPoint, destination, out int fare))
            {
                Debug.LogWarning("PassengerSpawner needs a FareMatrix entry for every pickup and destination.", this);
                return false;
            }
 
            Passenger passenger = TakeFromPool();
 
            if (passenger == null)
            {
                Debug.LogError("[SPAWNER TEST] STOPPED: Could not get a passenger from the pool.", this);
                return false;
            }
 
            Debug.Log("[SPAWNER TEST] Passenger taken from pool: " + passenger.name, this);
 
            if (candidate.terminal != null && !candidate.terminal.TryAssignPassenger(passenger, out Transform terminalSlot))
            {
                ReturnUnconfiguredPassengerToPool(passenger);
                return false;
            }

            Vector3 position = candidate.terminal == null
                ? candidate.spawnPosition
                : candidate.terminal.GetSlot(passenger).position;

            passenger.Configure(this, destination, fare, candidate.pickupPoint, candidate.pickupType, candidate.terminal, position);
            activePassengers.Add(passenger);
 
            if (candidate.pickupType == PassengerPickupType.Terminal)
                candidate.terminal.MarkRefilled(Time.time);
 
            if (logSpawning)
                Debug.Log($"Spawned {candidate.pickupType} passenger for {destination.displayName} ({fare}). Active {ActiveCount}, pooled {PooledCount}.", this);
            return true;
        }
 
        private void UpdateHailStatesAndCull()
        {
            for (int index = activePassengers.Count - 1; index >= 0; index--)
            {
                Passenger passenger = activePassengers[index];
                if (passenger == null)
                {
                    activePassengers.RemoveAt(index);
                    continue;
                }
 
                if (passenger.IsHailPassenger)
                    passenger.UpdateHailBehavior(IsWithinHailRange(passenger.transform.position));

                if (passenger.State == PassengerState.Approaching) continue;

                float despawnDistance = Mathf.Max(spawnRadius + 0.01f, despawnRadius);
                if (((Vector2)passenger.transform.position - (Vector2)tricycle.position).sqrMagnitude > despawnDistance * despawnDistance)
                    ReturnToPool(passenger);
            }
        }
 
        private void CleanupActivePassengers()
        {
            for (int index = activePassengers.Count - 1; index >= 0; index--)
            {
                Passenger passenger = activePassengers[index];
                if (passenger != null && passenger.gameObject.activeInHierarchy && passenger.State != PassengerState.Inactive) continue;
                activePassengers.RemoveAt(index);
            }
        }
 
        
        // SELECT DESTINATION USING THE CHOSEN ALGORITHM
        private bool ChooseDestination(Transform pickupPoint, out Destination destination)
        {
            destination = null;
 
            if (pickupPoint == null || destinations == null || destinations.Length == 0)
                return false;
 
            destination = ChooseDestinationReservoir(pickupPoint);
 
            return destination != null;
        }
 
 
        // 1. RESERVOIR SAMPLING
        private Destination ChooseDestinationReservoir(Transform pickupPoint)
        {
            Destination selected = null;
            Destination farthest = null;
 
            float farthestDistance = float.NegativeInfinity;
            float minimumDistance = Mathf.Max(0f, minTripDistance);
            int validCount = 0;
 
            for (int i = 0; i < destinations.Length; i++)
            {
                Destination candidate = destinations[i];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = candidate;
                }
 
                if (distance < minimumDistance) continue;
 
                validCount++;
 
                if (Random.Range(0, validCount) == 0)
                {
                    selected = candidate;
                }
            }
 
            // Preserve the original fallback if every destination is too close.
            return selected != null ? selected : farthest;
        }
 
 
        // 2. LIST-BASED RANDOM SELECTION
        private Destination ChooseDestinationList(Transform pickupPoint)
        {
            List<Destination> validDestinations = new List<Destination>();
 
            Destination farthest = null;
            float farthestDistance = float.NegativeInfinity;
            float minimumDistance = Mathf.Max(0f, minTripDistance);
 
            for (int i = 0; i < destinations.Length; i++)
            {
                Destination candidate = destinations[i];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = candidate;
                }
 
                if (distance >= minimumDistance)
                {
                    validDestinations.Add(candidate);
                }
            }
 
            if (validDestinations.Count == 0)
                return farthest;
 
            int randomIndex = Random.Range(0, validDestinations.Count);
 
            return validDestinations[randomIndex];
        }
 
 
        // 3. REJECTION SAMPLING
        private Destination ChooseDestinationRejection(Transform pickupPoint)
        {
            Destination farthest = null;
            float farthestDistance = float.NegativeInfinity;
            float minimumDistance = Mathf.Max(0f, minTripDistance);
 
            int validCount = 0;
 
            // First pass: check whether valid destinations exist.
            for (int i = 0; i < destinations.Length; i++)
            {
                Destination candidate = destinations[i];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = candidate;
                }
 
                if (distance >= minimumDistance)
                {
                    validCount++;
                }
            }
 
            // Prevent an endless rejection loop.
            if (validCount == 0)
                return farthest;
 
            // Second pass: keep randomly selecting until a valid one is found.
            while (true)
            {
                int randomIndex = Random.Range(0, destinations.Length);
 
                Destination candidate = destinations[randomIndex];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance >= minimumDistance)
                {
                    return candidate;
                }
            }
        }
 
 
        // 4. WEIGHTED RANDOM SELECTION (EQUAL WEIGHTS)
        private Destination ChooseDestinationWeighted(Transform pickupPoint)
        {
            Destination farthest = null;
            Destination lastValid = null;
 
            float farthestDistance = float.NegativeInfinity;
            float minimumDistance = Mathf.Max(0f, minTripDistance);
 
            float totalWeight = 0f;
 
            // First pass: calculate the total weight.
            // Every valid destination has an equal weight of 1.
            for (int i = 0; i < destinations.Length; i++)
            {
                Destination candidate = destinations[i];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = candidate;
                }
 
                if (distance < minimumDistance) continue;
 
                totalWeight += 1f;
                lastValid = candidate;
            }
 
            if (totalWeight == 0f)
                return farthest;
 
            // Generate a random value within the total weight.
            float randomValue = Random.Range(0f, totalWeight);
 
            // Second pass: select based on cumulative weights.
            for (int i = 0; i < destinations.Length; i++)
            {
                Destination candidate = destinations[i];
                if (candidate == null) continue;
 
                float distance = Vector2.Distance(
                    pickupPoint.position,
                    candidate.transform.position
                );
 
                if (distance < minimumDistance) continue;
 
                randomValue -= 1f;
 
                if (randomValue < 0f)
                {
                    return candidate;
                }
            }
 
            // Safety fallback for the random range's upper endpoint.
            return lastValid;
        }
 
 
        // DESTINATION ALGORITHM BENCHMARK
        [ContextMenu("Benchmark Destination Algorithms")]
        public void BenchmarkDestinationAlgorithms()
        {
            if (benchmarkPickupPoint == null)
            {
                UnityEngine.Debug.LogError(
                    "Benchmark failed: Assign a Benchmark Pickup Point first."
                );
                return;
            }
 
            if (destinations == null || destinations.Length == 0)
            {
                UnityEngine.Debug.LogError(
                    "Benchmark failed: No destinations are assigned."
                );
                return;
            }
 
            int iterations = Mathf.Max(1, benchmarkIterations);
 
            // Save the game's random state so benchmarking does not affect gameplay.
            Random.State originalRandomState = Random.state;
 
            try
            {
                UnityEngine.Debug.Log(
                    "========== DESTINATION ALGORITHM BENCHMARK =========="
                );
 
                UnityEngine.Debug.Log(
                    "Iterations per algorithm: " + iterations
                );
 
                BenchmarkOneAlgorithm(
                    "Reservoir Sampling",
                    ChooseDestinationReservoir,
                    iterations
                );
 
                BenchmarkOneAlgorithm(
                    "List-Based Random",
                    ChooseDestinationList,
                    iterations
                );
 
                BenchmarkOneAlgorithm(
                    "Rejection Sampling",
                    ChooseDestinationRejection,
                    iterations
                );
 
                BenchmarkOneAlgorithm(
                    "Weighted Random (Equal Weights)",
                    ChooseDestinationWeighted,
                    iterations
                );
 
                UnityEngine.Debug.Log(
                    "========== BENCHMARK COMPLETED =========="
                );
            }
            finally
            {
                // Restore the original random state.
                Random.state = originalRandomState;
            }
        }
 
 
    
        
        
        private void BenchmarkOneAlgorithm(
            string algorithmName,
            System.Func<Transform, Destination> selectionMethod,
            int iterations)
        {
            // Warm-up before measuring.
            Random.InitState(12345);
            selectionMethod(benchmarkPickupPoint);
 
            // Reset random seed for a consistent test.
            Random.InitState(12345);
 
            int successfulSelections = 0;
 
            System.Diagnostics.Stopwatch stopwatch =
                new System.Diagnostics.Stopwatch();

            // Start every algorithm from a freshly collected heap so garbage left by the
            // previous algorithm cannot trigger a collection inside this measurement.
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            int collectionsBefore = System.GC.CollectionCount(0);
            long heapBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();

            // Begin Unity Profiler sample.
            UnityEngine.Profiling.Profiler.BeginSample(algorithmName);

            stopwatch.Start();

            for (int i = 0; i < iterations; i++)
            {
                Destination selected =
                    selectionMethod(benchmarkPickupPoint);

                if (selected != null)
                {
                    successfulSelections++;
                }
            }

            stopwatch.Stop();

            // End Unity Profiler sample.
            UnityEngine.Profiling.Profiler.EndSample();

            // Heap growth is a lower bound on allocation: a collection during the loop frees memory.
            long heapDeltaBytes = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - heapBefore;
            int gcCollections = System.GC.CollectionCount(0) - collectionsBefore;

            double totalTimeMs = stopwatch.Elapsed.TotalMilliseconds;
            double averageTimeMs = totalTimeMs / iterations;
            double averageTimeMicroseconds = averageTimeMs * 1000.0;

            if (exportBenchmarkCsv)
                AppendDestinationBenchmarkCsv(
                    algorithmName,
                    iterations,
                    successfulSelections,
                    totalTimeMs,
                    averageTimeMicroseconds,
                    gcCollections,
                    heapDeltaBytes
                );

            UnityEngine.Debug.Log(
                algorithmName +
                " | Total Time: " + totalTimeMs.ToString("F4") + " ms" +
                " | Average Time: " + averageTimeMicroseconds.ToString("F4") + " µs" +
                " | Successful Selections: " + successfulSelections +
                "/" + iterations +
                " | GC Collections: " + gcCollections +
                " | Heap Growth: " + heapDeltaBytes + " B"
            );
        }

        private void AppendDestinationBenchmarkCsv(
            string algorithmName,
            int iterations,
            int successfulSelections,
            double totalTimeMs,
            double averageTimeMicroseconds,
            int gcCollections,
            long heapDeltaBytes)
        {
            try
            {
                string directory = Path.Combine(Application.persistentDataPath, "SakayTayoBenchmarks");
                Directory.CreateDirectory(directory);
                string fileName = string.IsNullOrWhiteSpace(benchmarkCsvFileName)
                    ? "destination_benchmark.csv"
                    : benchmarkCsvFileName;
                string filePath = Path.Combine(directory, fileName);
                bool writeHeader = !File.Exists(filePath);

                using (StreamWriter writer = new StreamWriter(filePath, true))
                {
                    if (writeHeader)
                    {
                        writer.WriteLine(
                            "timestamp_utc,algorithm,iterations,successful_selections,configured_destinations,min_trip_distance,total_ms,average_us,gc_collections,heap_delta_bytes,unity_version,platform"
                        );
                    }

                    writer.WriteLine(string.Join(",",
                        System.DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                        EscapeBenchmarkCsv(algorithmName),
                        iterations.ToString(CultureInfo.InvariantCulture),
                        successfulSelections.ToString(CultureInfo.InvariantCulture),
                        (destinations == null ? 0 : destinations.Length).ToString(CultureInfo.InvariantCulture),
                        minTripDistance.ToString("R", CultureInfo.InvariantCulture),
                        totalTimeMs.ToString("R", CultureInfo.InvariantCulture),
                        averageTimeMicroseconds.ToString("R", CultureInfo.InvariantCulture),
                        gcCollections.ToString(CultureInfo.InvariantCulture),
                        heapDeltaBytes.ToString(CultureInfo.InvariantCulture),
                        EscapeBenchmarkCsv(Application.unityVersion),
                        EscapeBenchmarkCsv(Application.platform.ToString())
                    ));
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Could not write destination benchmark CSV: " + exception.Message, this);
            }
        }

        private static string EscapeBenchmarkCsv(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }
 
 
        
 
        private Passenger TakeFromPool()
        {
            while (pooledPassengers.Count > 0)
            {
                Passenger passenger = pooledPassengers.Dequeue();
                pooledSet.Remove(passenger);
                if (passenger == null) continue;
 
                passenger.gameObject.SetActive(true);
                return passenger;
            }
 
            // A correctly configured pool is prewarmed to maxActive. Refusing to allocate here is
            // intentional: gameplay has no Instantiate spikes even if inspector values are changed.
            Debug.LogWarning("Passenger pool is exhausted. Raise Prewarm Count before entering play mode.", this);
            return null;
        }
 
        private void ReturnUnconfiguredPassengerToPool(Passenger passenger)
        {
            if (passenger == null) return;
            passenger.PrepareForPool();
            passenger.gameObject.SetActive(false);
            if (pooledSet.Add(passenger)) pooledPassengers.Enqueue(passenger);
        }
 
        private void PrewarmPool()
        {
            if (passengerPrefab == null) return;
 
            int targetCount = Mathf.Max(Mathf.Max(0, maxActive), Mathf.Max(0, prewarmCount));
            for (int index = 0; index < targetCount; index++)
            {
                Passenger passenger = Instantiate(passengerPrefab, poolParent);
                passenger.name = $"Passenger_Pooled_{index + 1}";
                passenger.PrepareForPool();
                passenger.gameObject.SetActive(false);
                pooledPassengers.Enqueue(passenger);
                pooledSet.Add(passenger);
            }
        }
 
        private void ScheduleNextAutomaticSpawn()
        {
            float minimum = Mathf.Max(0.05f, automaticSpawnDelayRange.x);
            float maximum = Mathf.Max(minimum, automaticSpawnDelayRange.y);
            nextAutomaticSpawnTime = Time.time + Random.Range(minimum, maximum);
        }
 
        private void ResolveReferences()
        {
            if (tricycle == null)
            {
                handler = FindFirstObjectByType<TricyclePassengerHandler>();
                if (handler != null) tricycle = handler.transform;
            }
            else if (handler == null)
            {
                handler = tricycle.GetComponent<TricyclePassengerHandler>();
            }
 
            if (spawnCamera == null) spawnCamera = Camera.main;
            if (spawnCamera == null) spawnCamera = FindFirstObjectByType<Camera>();
        }
 
        private bool HasSpawnCamera()
        {
            if (spawnCamera != null) return true;
            if (!warnedAboutMissingCamera)
            {
                warnedAboutMissingCamera = true;
                Debug.LogWarning("PassengerSpawner needs a camera to prevent on-screen spawn pop-in.", this);
            }
 
            return false;
        }
 
        private bool IsWithinSpawnRadius(Vector3 point)
        {
            float radius = Mathf.Max(0f, spawnRadius);
            return ((Vector2)point - (Vector2)tricycle.position).sqrMagnitude <= radius * radius;
        }
 
        private bool IsWithinHailRange(Vector3 point)
        {
            float range = handler != null ? Mathf.Max(0f, handler.hailRange) : 8f;
            return ((Vector2)point - (Vector2)tricycle.position).sqrMagnitude <= range * range;
        }
 
        private bool IsVisibleToSpawnCamera(Vector3 point)
        {
            if (spawnCamera == null) return true;
            Vector3 viewportPoint = spawnCamera.WorldToViewportPoint(point);
            return viewportPoint.z > 0f && viewportPoint.x >= 0f && viewportPoint.x <= 1f &&
                   viewportPoint.y >= 0f && viewportPoint.y <= 1f;
        }
 
        private bool IsPickupOccupied(Transform pickupPoint)
        {
            for (int i = 0; i < activePassengers.Count; i++)
            {
                Passenger passenger = activePassengers[i];
                if (passenger != null && passenger.PickupPoint == pickupPoint) return true;
            }
 
            return false;
        }
 
        private static void ConsiderCandidate(ref SpawnCandidate selected, ref int count, SpawnCandidate candidate)
        {
            count++;
            if (Random.Range(0, count) == 0) selected = candidate;
        }
 
        private void OnDrawGizmosSelected()
        {
            if (tricycle == null) return;
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireSphere(tricycle.position, Mathf.Max(0f, spawnRadius));
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(tricycle.position, Mathf.Max(spawnRadius + 0.01f, despawnRadius));
        }
 
        private readonly struct SpawnCandidate
        {
            public readonly PassengerPickupType pickupType;
            public readonly Transform pickupPoint;
            public readonly TerminalZone terminal;
            public readonly Transform spawnPoint;
            public readonly Vector3 spawnPosition;

            public SpawnCandidate(PassengerPickupType pickupType, Transform pickupPoint, TerminalZone terminal, Transform spawnPoint, Vector3 spawnPosition)
            {
                this.pickupType = pickupType;
                this.pickupPoint = pickupPoint;
                this.terminal = terminal;
                this.spawnPoint = spawnPoint;
                this.spawnPosition = spawnPosition;
            }
        }
    }
}
