using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// A waypoint on the passenger-service road graph. Put these at road intersections and bends.
    /// Links are undirected: RoadGraph also mirrors every listed link while building its adjacency.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoadNode : MonoBehaviour
    {
        [Tooltip("Road nodes directly reachable from this one. Links are treated as bidirectional.")]
        public List<RoadNode> neighbors = new List<RoadNode>();

        /// <summary>
        /// Adds an undirected road connection without requiring the designer to edit both nodes.
        /// Safe to call from editor utilities and setup code.
        /// </summary>
        public void AddBidirectionalNeighbor(RoadNode other)
        {
            if (other == null || other == this) return;

            if (neighbors == null) neighbors = new List<RoadNode>();
            if (!neighbors.Contains(other)) neighbors.Add(other);

            if (other.neighbors == null) other.neighbors = new List<RoadNode>();
            if (!other.neighbors.Contains(this)) other.neighbors.Add(this);
        }

        [ContextMenu("Make Listed Links Bidirectional")]
        private void MakeListedLinksBidirectional()
        {
            if (neighbors == null) return;

            // Copy first because AddBidirectionalNeighbor can change another node's list.
            RoadNode[] listedNeighbors = neighbors.ToArray();
            for (int i = 0; i < listedNeighbors.Length; i++)
                AddBidirectionalNeighbor(listedNeighbors[i]);
        }

        private void OnValidate()
        {
            if (neighbors == null) neighbors = new List<RoadNode>();
            neighbors.RemoveAll(node => node == null || node == this);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.15f, 0.82f, 1f, 0.95f);
            Gizmos.DrawSphere(transform.position, 0.13f);

            if (neighbors == null) return;
            for (int i = 0; i < neighbors.Count; i++)
            {
                RoadNode neighbor = neighbors[i];
                if (neighbor == null) continue;
                Gizmos.DrawLine(transform.position, neighbor.transform.position);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.12f, 1f);
            Gizmos.DrawWireSphere(transform.position, 0.25f);
        }
    }
}
