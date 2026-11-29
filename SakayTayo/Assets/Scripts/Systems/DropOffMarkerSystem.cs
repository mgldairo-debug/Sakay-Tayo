using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Owns the world markers for riders currently aboard a tricycle. It deliberately listens to
    /// TricyclePassengerHandler rather than a game-mode-specific system: Free Roam and Story both
    /// put PassengerRideData through that same handler.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DropOffMarkerSystem : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Leave empty when this component is on the same GameObject as the handler.")]
        [SerializeField] private TricyclePassengerHandler handler;
        [Tooltip("The existing world-space drop-off marker prefab. It should contain its SpriteRenderer/Animator.")]
        [SerializeField] private GameObject markerPrefab;
        [Tooltip("Optional parent for active and pooled marker instances.")]
        [SerializeField] private Transform markerParent;

        [Header("Placement")]
        [Tooltip("World-space height above a destination's route stop. This does not alter the X/Y map coordinate.")]
        [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.5f, 0f);
        [Tooltip("Applied to every SpriteRenderer on the marker prefab so it draws above the world and below UI.")]
        [SerializeField] private string sortingLayerName = "Default";
        [SerializeField] private int sortingOrder = 100;

        private sealed class MarkerRecord
        {
            public GameObject instance;
            public DropOffMarkerPulse pulse;
            public Destination destination;
            public Vector3 explicitPosition;
            public bool followsDestination;
        }

        private readonly Dictionary<PassengerRideData, MarkerRecord> active =
            new Dictionary<PassengerRideData, MarkerRecord>();
        private readonly Stack<GameObject> pool = new Stack<GameObject>();
        private bool warnedMissingPrefab;

        private void Awake()
        {
            if (handler == null) handler = GetComponent<TricyclePassengerHandler>();
            if (handler == null) handler = FindFirstObjectByType<TricyclePassengerHandler>();
        }

        private void OnEnable()
        {
            if (handler == null) handler = GetComponent<TricyclePassengerHandler>();
            if (handler == null) handler = FindFirstObjectByType<TricyclePassengerHandler>();
            if (handler == null) return;

            handler.RiderBoarded += OnRiderBoarded;
            handler.RiderDelivered += OnRiderDelivered;
            SyncWithRiders(); // Covers a marker system enabled after a rider boarded.
        }

        private void OnDisable()
        {
            if (handler != null)
            {
                handler.RiderBoarded -= OnRiderBoarded;
                handler.RiderDelivered -= OnRiderDelivered;
            }
            ClearAllMarkers();
        }

        private void LateUpdate()
        {
            SyncWithRiders();
            UpdatePositions();
        }

        private void OnRiderBoarded(PassengerRideData rider)
        {
            if (rider != null && rider.Destination != null)
                ShowMarker(rider, rider.Destination);
        }

        private void OnRiderDelivered(PassengerRideData rider, int paidFare)
        {
            HideMarker(rider);
        }

        /// <summary>
        /// Public mode-neutral API for custom quest code. A Story flow can call this with its
        /// resolved Destination, while Free Roam reaches it automatically from RiderBoarded.
        /// </summary>
        public void ShowMarker(PassengerRideData rider, Destination destination)
        {
            if (rider == null || destination == null) return;

            MarkerRecord record = GetOrCreateRecord(rider);
            record.destination = destination;
            record.followsDestination = true;
            Position(record);
        }

        /// <summary>Mode-neutral alternative for a quest destination expressed directly in world coordinates.</summary>
        public void ShowMarker(PassengerRideData rider, Vector3 worldPosition)
        {
            if (rider == null) return;

            MarkerRecord record = GetOrCreateRecord(rider);
            record.destination = null;
            record.explicitPosition = worldPosition;
            record.followsDestination = false;
            Position(record);
        }

        public void HideMarker(PassengerRideData rider)
        {
            if (rider == null || !active.TryGetValue(rider, out MarkerRecord record)) return;

            active.Remove(rider);
            ReturnToPool(record.instance);
        }

        public void ClearAllMarkers()
        {
            foreach (KeyValuePair<PassengerRideData, MarkerRecord> entry in active)
                ReturnToPool(entry.Value.instance);
            active.Clear();
        }

        private MarkerRecord GetOrCreateRecord(PassengerRideData rider)
        {
            if (active.TryGetValue(rider, out MarkerRecord existing)) return existing;

            var record = new MarkerRecord { instance = TakeFromPool() };
            if (record.instance != null)
                record.pulse = record.instance.GetComponent<DropOffMarkerPulse>();
            active.Add(rider, record);
            return record;
        }

        private GameObject TakeFromPool()
        {
            GameObject marker = null;
            while (pool.Count > 0 && marker == null) marker = pool.Pop();

            if (marker == null)
            {
                if (markerPrefab == null)
                {
                    if (!warnedMissingPrefab)
                    {
                        warnedMissingPrefab = true;
                        Debug.LogError("DropOffMarkerSystem needs a marker prefab assigned.", this);
                    }
                    return null;
                }
                marker = Instantiate(markerPrefab, markerParent);
                marker.name = markerPrefab.name + " (Drop-off Marker)";
                ApplySorting(marker);
            }

            marker.transform.SetParent(markerParent, true);
            marker.SetActive(true);
            return marker;
        }

        private void ReturnToPool(GameObject marker)
        {
            if (marker == null) return;
            marker.SetActive(false);
            marker.transform.SetParent(markerParent, false);
            pool.Push(marker);
        }

        private void SyncWithRiders()
        {
            if (handler == null) return;

            // Add any rider who boarded before this component subscribed.
            IReadOnlyList<PassengerRideData> riders = handler.Riders;
            for (int i = 0; i < riders.Count; i++)
            {
                PassengerRideData rider = riders[i];
                if (rider != null && rider.Destination != null && !active.ContainsKey(rider))
                    ShowMarker(rider, rider.Destination);
            }

            // Remove cancellations/day-end removals, which intentionally do not raise RiderDelivered.
            var stale = ListPool<PassengerRideData>.Get();
            foreach (PassengerRideData rider in active.Keys)
                if (!ContainsReference(riders, rider)) stale.Add(rider);
            for (int i = 0; i < stale.Count; i++) HideMarker(stale[i]);
            ListPool<PassengerRideData>.Release(stale);
        }

        private void UpdatePositions()
        {
            foreach (MarkerRecord record in active.Values) Position(record);
        }

        private void Position(MarkerRecord record)
        {
            if (record == null || record.instance == null) return;
            Vector3 basePosition = record.followsDestination && record.destination != null
                ? (Vector3)record.destination.RouteStopPosition
                : record.explicitPosition;
            Vector3 markerPosition = basePosition + worldOffset;
            if (record.pulse != null) record.pulse.SetAnchorWorldPosition(markerPosition);
            else record.instance.transform.position = markerPosition;
        }

        private void ApplySorting(GameObject marker)
        {
            SpriteRenderer[] renderers = marker.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sortingLayerName = sortingLayerName;
                renderers[i].sortingOrder = sortingOrder;
            }
        }

        private static bool ContainsReference(IReadOnlyList<PassengerRideData> riders, PassengerRideData wanted)
        {
            for (int i = 0; i < riders.Count; i++)
                if (ReferenceEquals(riders[i], wanted)) return true;
            return false;
        }

        // Avoid per-frame garbage when reconciling the active marker dictionary.
        private static class ListPool<T>
        {
            private static readonly Stack<List<T>> items = new Stack<List<T>>();
            public static List<T> Get() => items.Count > 0 ? items.Pop() : new List<T>();
            public static void Release(List<T> item)
            {
                item.Clear();
                items.Push(item);
            }
        }
    }
}
