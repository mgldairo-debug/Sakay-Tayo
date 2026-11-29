using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Lightweight presentation for a world-space drop-off marker. Put this on the marker
    /// prefab's root (ideally a parent that is not animated by the sprite's Animator).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DropOffMarkerPulse : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float bobHeight = 0.18f;
        [SerializeField, Min(0f)] private float bobFrequency = 1.4f;
        [SerializeField, Min(0f)] private float pulseAmount = 0.08f;
        [SerializeField, Min(0f)] private float pulseFrequency = 1.4f;

        private Vector3 anchorWorldPosition;
        private Vector3 baseLocalScale;
        private bool hasAnchor;

        private void OnEnable()
        {
            baseLocalScale = transform.localScale;
        }

        private void OnDisable()
        {
            // Return pooled instances in their authored scale instead of preserving the last pulse.
            transform.localScale = baseLocalScale;
        }

        /// <summary>Called by <see cref="DropOffMarkerSystem"/> whenever the destination position is refreshed.</summary>
        public void SetAnchorWorldPosition(Vector3 value)
        {
            anchorWorldPosition = value;
            hasAnchor = true;
        }

        private void LateUpdate()
        {
            float time = Time.time;
            float bob = Mathf.Sin(time * bobFrequency * Mathf.PI * 2f) * bobHeight;
            float pulse = 1f + Mathf.Sin(time * pulseFrequency * Mathf.PI * 2f) * pulseAmount;

            if (hasAnchor) transform.position = anchorWorldPosition + Vector3.up * bob;
            transform.localScale = baseLocalScale * pulse;
        }
    }
}
