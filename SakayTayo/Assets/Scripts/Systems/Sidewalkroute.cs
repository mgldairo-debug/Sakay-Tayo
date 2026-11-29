using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// A sidewalk path drawn with child objects. The child order in the Hierarchy is the order
    /// of the path points. RoamingNpc walks back and forth along this line, so it never leaves
    /// the sidewalk. Place a point at every corner of the sidewalk.
    /// Every active route registers itself in SidewalkRoute.All, so NPCs can find the routes in
    /// range automatically instead of having one assigned by hand.
    /// </summary>
    [DisallowMultipleComponent]
    public class SidewalkRoute : MonoBehaviour
    {
        /// <summary>Every active sidewalk route in the scene (filled automatically, nothing searches the scene).</summary>
        public static readonly List<SidewalkRoute> All = new List<SidewalkRoute>();

        [Tooltip("Explicitly permits this route to be used for passenger hail spawns. Leave disabled on decorative, road, or legacy routes.")]
        public bool allowPassengerSpawns;

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        /// <summary>
        /// The closest route to a world position, or null if none is within maxDistance.
        /// Distance is measured to the nearest point on the route line.
        /// </summary>
        public static SidewalkRoute FindNearest(Vector2 position, float maxDistance)
        {
            SidewalkRoute best = null;
            float bestSqr = maxDistance * maxDistance;
            for (int i = 0; i < All.Count; i++)
            {
                SidewalkRoute route = All[i];
                if (route == null || route.Length <= 0.01f) continue;
                Vector2 closest = route.PointAt(route.ClosestDistanceAlong(position));
                float sqr = (closest - position).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = route;
            }
            return best;
        }

        /// <summary>Total path length in world units (0 when fewer than two points exist).</summary>
        public float Length
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < transform.childCount - 1; i++)
                {
                    Vector2 a = transform.GetChild(i).position;
                    Vector2 b = transform.GetChild(i + 1).position;
                    total += Vector2.Distance(a, b);
                }

                return total;
            }
        }

        /// <summary>The world position that is the given distance along the path.</summary>
        public Vector2 PointAt(float distance)
        {
            int count = transform.childCount;
            if (count == 0) return transform.position;
            if (count == 1) return transform.GetChild(0).position;

            float remaining = Mathf.Max(0f, distance);
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 a = transform.GetChild(i).position;
                Vector2 b = transform.GetChild(i + 1).position;
                float segment = Vector2.Distance(a, b);

                if (remaining <= segment || i == count - 2)
                {
                    if (segment <= Mathf.Epsilon) return a;
                    return Vector2.Lerp(a, b, Mathf.Clamp01(remaining / segment));
                }

                remaining -= segment;
            }

            return transform.GetChild(count - 1).position;
        }

        /// <summary>Returns the distance along this route nearest to a world position.</summary>
        public float ClosestDistanceAlong(Vector2 position)
        {
            int count = transform.childCount;
            if (count < 2) return 0f;

            float accumulated = 0f;
            float closestDistanceSqr = float.PositiveInfinity;
            float result = 0f;
            for (int index = 0; index < count - 1; index++)
            {
                Vector2 start = transform.GetChild(index).position;
                Vector2 end = transform.GetChild(index + 1).position;
                Vector2 segment = end - start;
                float lengthSqr = segment.sqrMagnitude;
                float t = lengthSqr <= Mathf.Epsilon ? 0f : Mathf.Clamp01(Vector2.Dot(position - start, segment) / lengthSqr);
                Vector2 closest = start + segment * t;
                float distanceSqr = (position - closest).sqrMagnitude;
                if (distanceSqr < closestDistanceSqr)
                {
                    closestDistanceSqr = distanceSqr;
                    result = accumulated + Mathf.Sqrt(lengthSqr) * t;
                }
                accumulated += Mathf.Sqrt(lengthSqr);
            }

            return result;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.35f, 0.95f);
            for (int i = 0; i < transform.childCount; i++)
            {
                Vector3 point = transform.GetChild(i).position;
                Gizmos.DrawWireSphere(point, 0.5f);
                if (i < transform.childCount - 1)
                    Gizmos.DrawLine(point, transform.GetChild(i + 1).position);
            }
        }
    }
}
