using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// North-up follow camera (like the original GTA): it never rotates, looks slightly ahead of the
    /// direction of travel, and zooms out a little as the trike speeds up.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TopDownCameraFollow : MonoBehaviour
    {
        [SerializeField] private TricycleController target;

        [Header("Follow")]
        [SerializeField] private float followSmoothTime = 0.15f;
        [Tooltip("Seconds of travel to look ahead.")]
        [SerializeField] private float lookAheadSeconds = 0.4f;
        [SerializeField] private float lookAheadMaxDistance = 4f;

        [Header("Zoom (orthographic size)")]
        [SerializeField] private float minSize = 7f;
        [SerializeField] private float maxSize = 10f;
        [SerializeField] private float zoomSmoothTime = 0.5f;

        private Camera cam;
        private Vector3 followVelocity;
        private float zoomVelocity;

        public void SetTarget(TricycleController newTarget)
        {
            target = newTarget;
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
        }

        private void Start()
        {
            FindTarget();
            if (target != null)
            {
                transform.position = DesiredPosition();
                cam.orthographicSize = minSize * target.WorldScale;
            }
        }

        /// <summary>
        /// A prefab cannot keep a reference to an object in a scene, so when the camera is dropped into a
        /// new scene the target is empty. Look for the tricycle instead of requiring it to be assigned.
        /// </summary>
        private void FindTarget()
        {
            if (target == null) target = FindFirstObjectByType<TricycleController>();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                FindTarget();
                if (target == null) return;
            }

            float scale = target.WorldScale;

            transform.position = Vector3.SmoothDamp(transform.position, DesiredPosition(),
                ref followVelocity, followSmoothTime);

            float desiredSize = Mathf.Lerp(minSize, maxSize, target.Speed01) * scale;
            cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, desiredSize,
                ref zoomVelocity, zoomSmoothTime);
        }

        private Vector3 DesiredPosition()
        {
            Vector2 ahead = Vector2.ClampMagnitude(target.Velocity * lookAheadSeconds, lookAheadMaxDistance * target.WorldScale);
            Vector3 targetPos = target.transform.position;
            return new Vector3(targetPos.x + ahead.x, targetPos.y + ahead.y, transform.position.z);
        }
    }
}