using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
 
namespace SakayTayo.Passengers
{
    /// Builds a lightweight, undirected adjacency map from RoadNode components.
    /// Edge costs are straight-line world distances between connected nodes.
    [DisallowMultipleComponent]
    public class RoadGraph : MonoBehaviour
    {
        public const string RequiredSceneName = "Passengers_Miguel";
 
        [Header("Nodes")]
        [Tooltip("When enabled, every active RoadNode in the current supported passenger scene is included at startup.")]
        public bool findNodesInScene = true;
 
        [Tooltip("Used only when Find Nodes In Scene is disabled.")]
        public RoadNode[] nodes;
 
        [Header("Debug")]
        public bool logBuildSummary;
 
        private readonly Dictionary<RoadNode, List<RoadEdge>> adjacency =
            new Dictionary<RoadNode, List<RoadEdge>>();
        private readonly List<RoadNode> resolvedNodes = new List<RoadNode>();
 
        public IReadOnlyList<RoadNode> Nodes => resolvedNodes;
        public bool IsBuilt { get; private set; }
        public int UndirectedEdgeCount => IsBuilt ? CountUndirectedEdges() : 0;
 
        /// True only while the intended passenger test scene is a
        public static bool IsPassengersMiguelScene
        {
            get
            {
                Scene activeScene = SceneManager.GetActiveScene();
 
                return Passenger.IsPassengersMiguelScene;
            }
        }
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
            BuildGraph();
        }
 
        /// 
        /// Rebuilds the adjacency map. This is safe to call after generating or editing nodes.
 
        [ContextMenu("Build Road Graph")]
        public void BuildGraph()
        {
            if (!IsPassengersMiguelScene) return;
 
            adjacency.Clear();
            resolvedNodes.Clear();
            IsBuilt = false;
 
            RoadNode[] source = findNodesInScene
                ? Object.FindObjectsByType<RoadNode>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                : nodes;
 
            if (source != null)
            {
                for (int i = 0; i < source.Length; i++)
                    AddNodeIfNeeded(source[i]);
            }
 
            // A listed neighbor is also a valid node. This makes hand-authored partial node
            // arrays resilient, while still keeping the graph undirected.
            for (int index = 0; index < resolvedNodes.Count; index++)
            {
                RoadNode node = resolvedNodes[index];
                if (node == null || node.neighbors == null) continue;
 
                for (int neighborIndex = 0; neighborIndex < node.neighbors.Count; neighborIndex++)
                    AddNodeIfNeeded(node.neighbors[neighborIndex]);
            }
 
            for (int index = 0; index < resolvedNodes.Count; index++)
            {
                RoadNode node = resolvedNodes[index];
                if (node == null || node.neighbors == null) continue;
 
                for (int neighborIndex = 0; neighborIndex < node.neighbors.Count; neighborIndex++)
                {
                    RoadNode neighbor = node.neighbors[neighborIndex];
                    if (neighbor == null || neighbor == node || !adjacency.ContainsKey(neighbor)) continue;
 
                    float cost = Vector2.Distance(node.transform.position, neighbor.transform.position);
                    AddUndirectedEdge(node, neighbor, cost);
                }
            }
 
            IsBuilt = true;
            if (logBuildSummary)
                Debug.Log($"RoadGraph built {resolvedNodes.Count} nodes and {CountUndirectedEdges()} undirected edges.", this);
        }
 
        /// Returns the graph edges leaving a node, or an empty list when un
        public IReadOnlyList<RoadEdge> GetNeighbors(RoadNode node)
        {
            if (node != null && adjacency.TryGetValue(node, out List<RoadEdge> edges)) return edges;
            return System.Array.Empty<RoadEdge>();
        }
 
        /// Finds the closest available graph node using world-space Euclidean dis
        public RoadNode FindNearestNode(Vector2 position)
        {
            if (!IsBuilt) BuildGraph();
 
            RoadNode closest = null;
            float closestDistanceSqr = float.PositiveInfinity;
            for (int i = 0; i < resolvedNodes.Count; i++)
            {
                RoadNode node = resolvedNodes[i];
                if (node == null) continue;
 
                float distanceSqr = ((Vector2)node.transform.position - position).sqrMagnitude;
                if (distanceSqr >= closestDistanceSqr) continue;
 
                closest = node;
                closestDistanceSqr = distanceSqr;
            }
 
            return closest;
        }
 
        private void AddNodeIfNeeded(RoadNode node)
        {
            if (node == null || node.gameObject.scene != gameObject.scene || adjacency.ContainsKey(node)) return;
            adjacency.Add(node, new List<RoadEdge>());
            resolvedNodes.Add(node);
        }
 
        private void AddUndirectedEdge(RoadNode first, RoadNode second, float cost)
        {
            AddDirectedEdge(first, second, cost);
            AddDirectedEdge(second, first, cost);
        }
 
        private void AddDirectedEdge(RoadNode from, RoadNode to, float cost)
        {
            List<RoadEdge> edges = adjacency[from];
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].node != to) continue;
 
                // Keep an existing edge when it is already at least as cheap. A duplicate
                // inspector link should not change route results or heap work.
                if (cost < edges[i].cost) edges[i] = new RoadEdge(to, cost);
                return;
            }
 
            edges.Add(new RoadEdge(to, cost));
        }
 
        private int CountUndirectedEdges()
        {
            int directedEdgeCount = 0;
            foreach (KeyValuePair<RoadNode, List<RoadEdge>> pair in adjacency)
                directedEdgeCount += pair.Value.Count;
            return directedEdgeCount / 2;
        }
    }
 
    /// A graph edge and its Euclidean world-space
    public readonly struct RoadEdge
    {
        public readonly RoadNode node;
        public readonly float cost;
 
        public RoadEdge(RoadNode node, float cost)
        {
            this.node = node;
            this.cost = cost;
        }
    }
}
