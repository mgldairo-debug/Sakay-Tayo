using UnityEngine;
 
namespace SakayTayo.Passengers
{
    /// <summary>
    /// Add this to a hail-spot object. Hail passengers spawned here wander only inside this
    /// box, so you can lay it along a sidewalk. Rotate the object to match the sidewalk angle.
    /// If a hail spot has no HailSpot component, passengers fall back to the old circle wander.
    /// </summary>
    [DisallowMultipleComponent]
    public class HailSpot : MonoBehaviour
    {
        [Tooltip("Sidewalk route used by passengers waiting at this hail spot. When assigned, passengers stay on this route instead of wandering through the road.")]
        public SidewalkRoute sidewalkRoute;

        [Tooltip("Whether this location is currently safe to spawn passengers. Disable markers whose adjacent sidewalk has not been authored yet.")]
        public bool allowPassengerSpawn = true;

        [Tooltip("Requires the assigned route to be explicitly marked passenger-safe. Enable this on maps that contain decorative or legacy SidewalkRoute components.")]
        public bool requirePassengerSafeRoute;

        [Tooltip("Half of the walkable box size in world units (before rotation). Make Y small for a thin sidewalk.")]
        public Vector2 halfExtents = new Vector2(2f, 0.5f);
 
        private void OnValidate()
        {
            halfExtents.x = Mathf.Max(0f, halfExtents.x);
            halfExtents.y = Mathf.Max(0f, halfExtents.y);
        }
 
        /// <summary>A random world point inside the (rotated) walkable box.</summary>
        public Vector2 RandomPoint()
        {
            if (sidewalkRoute != null && sidewalkRoute.Length > 0f)
                return sidewalkRoute.PointAt(Random.Range(0f, sidewalkRoute.Length));

            Vector3 local = new Vector3(
                Random.Range(-halfExtents.x, halfExtents.x),
                Random.Range(-halfExtents.y, halfExtents.y),
                0f);
            Vector3 offset = transform.rotation * local;
            return new Vector2(transform.position.x + offset.x, transform.position.y + offset.y);
        }
 
        private void OnDrawGizmos()
        {
            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(halfExtents.x * 2f, halfExtents.y * 2f, 0.01f));
            Gizmos.matrix = previous;
        }

        /// <summary>
        /// Picks a random point on this spot's sidewalk route that lies within `radius` of `center`.
        /// Returns false if there is no route or no part of it is close enough, so nothing spawns.
        /// </summary>
        public bool TryGetSpawnPoint(Vector2 center, float radius, out Vector2 point)
        {
            point = default;
            // Fail closed: a route must be explicitly marked as passenger-safe. This prevents
            // decorative or legacy SidewalkRoute components from placing a hail passenger in a
            // vehicle lane when a hail spot is wired to the wrong route.
            if (sidewalkRoute == null
                || (requirePassengerSafeRoute && !sidewalkRoute.allowPassengerSpawns)
                || sidewalkRoute.Length <= 0.01f)
                return false;

            float length = sidewalkRoute.Length;
            float radiusSqr = radius * radius;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 candidate = sidewalkRoute.PointAt(Random.Range(0f, length));
                if ((candidate - center).sqrMagnitude > radiusSqr) continue;
                point = candidate;
                return true;
            }
            return false;
        }

    }
}
