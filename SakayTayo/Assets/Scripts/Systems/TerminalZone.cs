using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
 
namespace SakayTayo.Passengers
{
    /// <summary>
    /// A terminal queue. PassengerSpawner owns creation and calls this component to reserve and
    /// release explicit queue slots; terminal passengers never leave on their own.
    /// </summary>
    [DisallowMultipleComponent]
    public class TerminalZone : MonoBehaviour
    {
        [Header("Spawning")]
        [Tooltip("Whether PassengerSpawner may create queue passengers at this terminal. Disable this until all queue slots are placed on a pedestrian-safe area.")]
        public bool allowPassengerSpawn = true;

        [Header("Queue")]
        [Tooltip("Physical waiting positions, in the order passengers should fill them.")]
        public Transform[] queueSlots;
        [Min(1)] public int maxQueue = 3;
 
        [Header("Refill")]
        [Min(0.01f)] public float refillInterval = 3f;
        [Tooltip("The terminal may refill only while the tricycle is within this radius.")]
        [Min(0f)] public float refillRange = 18f;
 
        private readonly Dictionary<Passenger, Transform> occupants = new Dictionary<Passenger, Transform>();
        private float nextRefillTime;
 
        public int QueueCount
        {
            get
            {
                CleanupMissingPassengers();
                return occupants.Count;
            }
        }
 
        public int QueueCapacity => Mathf.Min(Mathf.Max(0, maxQueue), queueSlots == null ? 0 : queueSlots.Length);
        public bool HasFreeSlot => TryGetFreeSlot(out _);
 
        private void Awake()
        {
            if (!IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }
 
            nextRefillTime = 0f;
        }
 
        /// <summary>Whether this terminal is close enough to the tricycle to refill.</summary>
        public bool IsTricycleNearby(Vector2 tricyclePosition)
        {
            float range = Mathf.Max(0f, refillRange);
            return ((Vector2)transform.position - tricyclePosition).sqrMagnitude <= range * range;
        }
 
        /// <summary>True when a single queue passenger may be added at the given time.</summary>
        public bool CanRefill(float currentTime)
        {
            return HasFreeSlot && currentTime >= nextRefillTime;
        }
 
        public void MarkRefilled(float currentTime)
        {
            nextRefillTime = currentTime + Mathf.Max(0.01f, refillInterval);
        }
 
        public bool TryGetFreeSlot(out Transform slot)
        {
            CleanupMissingPassengers();
            slot = null;
            int capacity = QueueCapacity;
            if (capacity <= 0) return false;
 
            for (int i = 0; i < capacity; i++)
            {
                Transform candidate = queueSlots[i];
                if (candidate == null || IsSlotOccupied(candidate)) continue;
 
                slot = candidate;
                return true;
            }
 
            return false;
        }
 
        /// <summary>Assigns a spawned passenger to a currently free slot.</summary>
        public bool TryAssignPassenger(Passenger passenger, out Transform slot)
        {
            slot = null;
            if (passenger == null || occupants.ContainsKey(passenger)) return false;
            if (!TryGetFreeSlot(out slot)) return false;
 
            occupants.Add(passenger, slot);
            return true;
        }
 
        /// <summary>Frees a queue slot after pickup or distance culling.</summary>
        public void ReleasePassenger(Passenger passenger)
        {
            if (passenger != null) occupants.Remove(passenger);
        }
 
        public Transform GetSlot(Passenger passenger)
        {
            if (passenger != null && occupants.TryGetValue(passenger, out Transform slot)) return slot;
            return null;
        }
 
        private bool IsSlotOccupied(Transform slot)
        {
            foreach (KeyValuePair<Passenger, Transform> pair in occupants)
            {
                if (pair.Value == slot) return true;
            }
 
            return false;
        }
 
        private void CleanupMissingPassengers()
        {
            if (occupants.Count == 0) return;
 
            List<Passenger> missing = null;
            foreach (KeyValuePair<Passenger, Transform> pair in occupants)
            {
                if (pair.Key != null && pair.Key.State != PassengerState.Inactive) continue;
                if (missing == null) missing = new List<Passenger>();
                missing.Add(pair.Key);
            }
 
            if (missing == null) return;
            for (int i = 0; i < missing.Count; i++) occupants.Remove(missing[i]);
        }
 
        private static bool IsPassengersMiguelScene
        {
            get
            {
                Scene activeScene = SceneManager.GetActiveScene();
                return Passenger.IsPassengersMiguelScene;
            }
        }
 
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.9f, 0.55f, 0.12f, 0.75f);
            Gizmos.DrawWireSphere(transform.position, Mathf.Max(0f, refillRange));
 
            if (queueSlots == null) return;
            for (int i = 0; i < Mathf.Min(maxQueue, queueSlots.Length); i++)
            {
                Transform slot = queueSlots[i];
                if (slot == null) continue;
                Gizmos.DrawWireCube(slot.position, Vector3.one * 0.45f);
            }
        }
    }
}
