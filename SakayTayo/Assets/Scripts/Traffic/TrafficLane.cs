using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Traffic
{
    /// <summary>
    /// One straight, one-way piece of road that cars drive along. Place it on the road, rotate it so the
    /// arrow points the way traffic flows, and set the length. Cars go straight to the end and wait there
    /// (like stopped at an intersection) so no sprite ever has to turn.
    /// A two-way road = two lanes pointing opposite ways.
    /// </summary>
    public class TrafficLane : MonoBehaviour
    {
        /// <summary>Every active lane in the scene (filled automatically, so nothing searches the scene).</summary>
        public static readonly List<TrafficLane> All = new List<TrafficLane>();

        [SerializeField, Min(1f)] private float length = 30f;

        public float Length => length;
        public Vector2 Direction => transform.up;      // the green arrow
        public Vector2 Start => transform.position;
        public Vector2 End => Start + Direction * length;

        public Vector2 PointAt(float t) => Start + Direction * (length * Mathf.Clamp01(t));

        /// <summary>How far along the lane a world point is (0 = start, length = end).</summary>
        public float Progress(Vector2 worldPoint) => Vector2.Dot(worldPoint - Start, Direction);

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmos()
        {
            Vector3 a = Start;
            Vector3 b = End;
            Gizmos.color = new Color(0.2f, 1f, 0.4f);
            Gizmos.DrawLine(a, b);

            // Arrowhead at the end shows the driving direction.
            Vector3 dir = Direction;
            Vector3 side = new Vector3(-dir.y, dir.x, 0f);
            Gizmos.DrawLine(b, b - dir * 1.2f + side * 0.6f);
            Gizmos.DrawLine(b, b - dir * 1.2f - side * 0.6f);
            Gizmos.DrawWireSphere(a, 0.3f); // start dot
        }
    }
}
