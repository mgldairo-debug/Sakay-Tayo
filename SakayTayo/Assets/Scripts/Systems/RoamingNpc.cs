using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// A visual-only background NPC for Passengers_Miguel. It roams random points within its map
    /// bounds and deliberately has no Passenger, Destination, Collider2D, or pickup behavior.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoamingNpc : MonoBehaviour
    {
        [Header("Sidewalk route")]
        [Tooltip("Optional. Leave empty: the closest SidewalkRoute within Route Search Range is used automatically.")]
        public SidewalkRoute sidewalkRoute;
        [Tooltip("How far away (world units) an NPC looks for a sidewalk route when none is assigned.")]
        [Min(0f)] public float routeSearchRange = 30f;

        [Header("Map roaming area")]
        public Vector2 mapMin = new Vector2(-18f, -14f);
        public Vector2 mapMax = new Vector2(18f, 14f);
        [Tooltip("Keeps each newly selected target from being a tiny, unnoticeable move.")]
        [Min(0f)] public float minimumTravelDistance = 4f;

        [Header("Movement")]
        [Min(0f)] public float moveSpeed = 1.15f;
        [Tooltip("Pause duration after reaching a random map target.")]
        public Vector2 pauseDurationRange = new Vector2(0.75f, 2.25f);
        [Min(0.01f)] public float arrivalDistance = 0.08f;

        [Header("Debug")]
        public bool drawTargetGizmo;

        private Vector2 targetPosition;
        private bool hasTarget;
        private float nextMoveTime;
        private float routeDistance;
        private float routeTargetDistance;


        [Header("Facing")]
        [Tooltip("Extra rotation (degrees) if the sprite's default facing is not 'up'. Up = 0, Left = 90, Down = 180, Right = 270.")]
        public float spriteFacingOffset = 0f;

        private void FaceDirection(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.000001f) return;

            float angle;
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
                angle = direction.x > 0f ? -90f : 90f;   // right : left
            else
                angle = direction.y > 0f ? 0f : 180f;    // up : down

            transform.rotation = Quaternion.Euler(0f, 0f, angle + spriteFacingOffset);
        }

        private void Awake()
        {
            if (!Passenger.IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }

            nextMoveTime = Time.time + Random.Range(0f, MaximumPause());
            if (sidewalkRoute == null) sidewalkRoute = SidewalkRoute.FindNearest(transform.position, routeSearchRange);
            if (sidewalkRoute != null) routeDistance = sidewalkRoute.ClosestDistanceAlong(transform.position);
        }

        /// <summary>
        /// Called by RoamingNpcSpawner each time this NPC is taken from the pool. Puts the NPC at the
        /// given distance along the route and resets its walking state.
        /// </summary>
        public void Begin(SidewalkRoute route, float distanceAlongRoute)
        {
            // No route given: use the closest one in range to where this NPC is now.
            if (route == null) route = SidewalkRoute.FindNearest(transform.position, routeSearchRange);
            sidewalkRoute = route;
            hasTarget = false;
            nextMoveTime = Time.time + Random.Range(0f, MaximumPause());

            if (route == null) return;

            routeDistance = Mathf.Clamp(distanceAlongRoute, 0f, route.Length);
            routeTargetDistance = routeDistance;
            Vector2 start = route.PointAt(routeDistance);
            transform.position = new Vector3(start.x, start.y, transform.position.z);
        }

        private void Update()
        {
            if (Time.time < nextMoveTime) return;

            // Routes can be created after Awake (runtime setup), so keep looking until one is in range.
            if (sidewalkRoute == null)
            {
                sidewalkRoute = SidewalkRoute.FindNearest(transform.position, routeSearchRange);
                if (sidewalkRoute != null) routeDistance = sidewalkRoute.ClosestDistanceAlong(transform.position);
            }

            if (sidewalkRoute != null && sidewalkRoute.Length > 0.01f)
            {
                UpdateSidewalkRoute();
                return;
            }

            // A missing route must never let an ambient NPC resume the old free-roaming
            // behaviour, since that can take it across the roadway. It remains in its
            // designer-placed location until a sidewalk route is assigned.
            hasTarget = false;
        }

        private void OnValidate()
        {
            mapMax.x = Mathf.Max(mapMin.x, mapMax.x);
            mapMax.y = Mathf.Max(mapMin.y, mapMax.y);
            minimumTravelDistance = Mathf.Max(0f, minimumTravelDistance);
            moveSpeed = Mathf.Max(0f, moveSpeed);
            pauseDurationRange.x = Mathf.Max(0f, pauseDurationRange.x);
            pauseDurationRange.y = Mathf.Max(pauseDurationRange.x, pauseDurationRange.y);
            arrivalDistance = Mathf.Max(0.01f, arrivalDistance);
        }

        private void ChooseNextTarget()
        {
            Vector2 currentPosition = transform.position;
            float minimumDistanceSqr = Mathf.Max(0f, minimumTravelDistance);
            minimumDistanceSqr *= minimumDistanceSqr;
            Vector2 candidate = currentPosition;

            // A bounded attempt count guarantees an NPC does not stall forever in a small map
            // area or if the configured minimum distance exceeds the available map space.
            for (int attempt = 0; attempt < 6; attempt++)
            {
                candidate = new Vector2(
                    Random.Range(mapMin.x, mapMax.x),
                    Random.Range(mapMin.y, mapMax.y));
                if ((candidate - currentPosition).sqrMagnitude >= minimumDistanceSqr) break;
            }

            targetPosition = candidate;
            hasTarget = true;
        }

        private void UpdateSidewalkRoute()
        {
            if (!hasTarget)
            {
                routeTargetDistance = Random.Range(0f, sidewalkRoute.Length);
                hasTarget = true;
                return;
            }

            float step = Mathf.Max(0f, moveSpeed) * Time.deltaTime;
            routeDistance = Mathf.MoveTowards(routeDistance, routeTargetDistance, step);
            Vector2 nextPosition = sidewalkRoute.PointAt(routeDistance);

            // Face the way we are actually moving along the route.
            FaceDirection(nextPosition - (Vector2)transform.position);

            transform.position = new Vector3(nextPosition.x, nextPosition.y, transform.position.z);

            if (Mathf.Abs(routeDistance - routeTargetDistance) <= Mathf.Max(0.01f, arrivalDistance))
            {
                hasTarget = false;
                nextMoveTime = Time.time + Random.Range(MinimumPause(), MaximumPause());
            }
        }

        private bool ReachedTarget()
        {
            float threshold = Mathf.Max(0.01f, arrivalDistance);
            return ((Vector2)transform.position - targetPosition).sqrMagnitude <= threshold * threshold;
        }

        private float MinimumPause()
        {
            return Mathf.Max(0f, pauseDurationRange.x);
        }

        private float MaximumPause()
        {
            return Mathf.Max(MinimumPause(), pauseDurationRange.y);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.82f, 0.82f, 0.82f, 0.35f);
            Vector2 center = (mapMin + mapMax) * 0.5f;
            Vector2 size = mapMax - mapMin;
            Gizmos.DrawWireCube(center, size);

            if (!drawTargetGizmo || !hasTarget) return;
            Gizmos.color = new Color(0.85f, 0.85f, 0.85f, 0.8f);
            Gizmos.DrawLine(transform.position, targetPosition);
            Gizmos.DrawWireSphere(targetPosition, Mathf.Max(0.01f, arrivalDistance));
        }
    }
}