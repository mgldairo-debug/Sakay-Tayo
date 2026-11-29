using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers
{
    /// Precomputes straight-line pickup-to-destination distances and fares. Road-route length is
    /// deliberately not used for payment, so a fare lookup remains O(1) during spawning.
    [DisallowMultipleComponent]
    public class FareMatrix : MonoBehaviour
    {
        [Header("Matrix inputs")]
        [Tooltip("Hail spots plus terminal transforms make up the pickup-point rows.")]
        public Transform[] pickupPoints;
        public TerminalZone[] terminalZones;
        public Destination[] destinations;

        [Header("Fare formula")]
        public int baseFare = 10;
        public float farePerUnit = 2f;
        public int minFare = 10;

        [Header("Debug")]
        public bool logBuildSummary;
>
        private readonly List<Transform> resolvedPickupPoints = new List<Transform>();
        private readonly List<Destination> resolvedDestinations = new List<Destination>();
        private readonly Dictionary<Transform, int> pickupIndices = new Dictionary<Transform, int>();
        private readonly Dictionary<Destination, int> destinationIndices = new Dictionary<Destination, int>();
        private float[,] distances;
        private int[,] fares;

        public bool IsBuilt { get; private set; }
        public IReadOnlyList<Transform> PickupPoints => resolvedPickupPoints;
        public IReadOnlyList<Destination> Destinations => resolvedDestinations;

        private void Awake()
        {
            if (!IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }
        }

        private void Start()
        {
            Build();
        }

        private void OnValidate()
        {
            IsBuilt = false;
        }

        /// Allows PassengerSpawner or setup code to synchronize the matrix
        public void Configure(Transform[] configuredPickupPoints, TerminalZone[] configuredTerminals,
            Destination[] configuredDestinations)
        {
            pickupPoints = configuredPickupPoints;
            terminalZones = configuredTerminals;
            destinations = configuredDestinations;
            IsBuilt = false;
        }

        [ContextMenu("Build Fare Matrix")]
        public void Build()
        {
            if (!IsPassengersMiguelScene) return;

            resolvedPickupPoints.Clear();
            resolvedDestinations.Clear();
            pickupIndices.Clear();
            destinationIndices.Clear();

            AddPickupPoints(pickupPoints);
            if (terminalZones != null)
            {
                for (int i = 0; i < terminalZones.Length; i++)
                {
                    TerminalZone terminal = terminalZones[i];
                    if (terminal != null) AddPickupPoint(terminal.transform);
                }
            }

            if (destinations != null)
            {
                for (int i = 0; i < destinations.Length; i++)
                {
                    Destination destination = destinations[i];
                    if (destination == null || destinationIndices.ContainsKey(destination)) continue;
                    destinationIndices.Add(destination, resolvedDestinations.Count);
                    resolvedDestinations.Add(destination);
                }
            }

            distances = new float[resolvedPickupPoints.Count, resolvedDestinations.Count];
            fares = new int[resolvedPickupPoints.Count, resolvedDestinations.Count];
            for (int pickupIndex = 0; pickupIndex < resolvedPickupPoints.Count; pickupIndex++)
            {
                Transform pickup = resolvedPickupPoints[pickupIndex];
                for (int destinationIndex = 0; destinationIndex < resolvedDestinations.Count; destinationIndex++)
                {
                    Destination destination = resolvedDestinations[destinationIndex];
                    float distance = Vector2.Distance(pickup.position, destination.transform.position);
                    distances[pickupIndex, destinationIndex] = distance;
                    fares[pickupIndex, destinationIndex] = Mathf.Max(
                        minFare,
                        Mathf.RoundToInt(baseFare + distance * farePerUnit));
                }
            }

            IsBuilt = true;
            if (logBuildSummary)
                Debug.Log($"FareMatrix built {resolvedPickupPoints.Count} x {resolvedDestinations.Count} straight-line fare entries.", this);
        }

        public bool TryGetFare(Transform pickupPoint, Destination destination, out int fare)
        {
            EnsureBuilt();
            fare = 0;
            if (pickupPoint == null || destination == null) return false;
            if (!pickupIndices.TryGetValue(pickupPoint, out int pickupIndex)) return false;
            if (!destinationIndices.TryGetValue(destination, out int destinationIndex)) return false;

            fare = fares[pickupIndex, destinationIndex];
            return true;
        }

        public bool TryGetDistance(Transform pickupPoint, Destination destination, out float distance)
        {
            EnsureBuilt();
            distance = 0f;
            if (pickupPoint == null || destination == null) return false;
            if (!pickupIndices.TryGetValue(pickupPoint, out int pickupIndex)) return false;
            if (!destinationIndices.TryGetValue(destination, out int destinationIndex)) return false;

            distance = distances[pickupIndex, destinationIndex];
            return true;
        }

        private void EnsureBuilt()
        {
            if (!IsBuilt) Build();
        }

        private void AddPickupPoints(Transform[] candidates)
        {
            if (candidates == null) return;
            for (int i = 0; i < candidates.Length; i++) AddPickupPoint(candidates[i]);
        }

        private void AddPickupPoint(Transform pickup)
        {
            if (pickup == null || pickupIndices.ContainsKey(pickup)) return;
            pickupIndices.Add(pickup, resolvedPickupPoints.Count);
            resolvedPickupPoints.Add(pickup);
        }

        private static bool IsPassengersMiguelScene
        {
            get 
            {
                return Passenger.IsPassengersMiguelScene;
            }
        }
    }
}
