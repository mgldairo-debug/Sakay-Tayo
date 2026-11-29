using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;

namespace SakayTayo.Passengers
{
    public enum PathAlgorithm
    {
        AStar,
        Dijkstra
    }

    /// Metrics returned by one road-graph path query.
    [Serializable]
    public struct PathStats
    {
        public int nodesExpanded;
        public float pathCost;
        public float elapsedMilliseconds;
    }

    /// 
    /// Finds guidance routes on RoadGraph with either Dijkstra or A*. A* uses straight-line
    /// distance to the goal, which is admissible because every edge uses Euclidean distance.
    /// 
    [DisallowMultipleComponent]
    public class Pathfinder : MonoBehaviour
    {
        [Tooltip("The RoadGraph used for all queries. If omitted, the first one in the test scene is used.")]
        public RoadGraph roadGraph;

        [Tooltip("Algorithm used by callers that do not explicitly choose one.")]
        public PathAlgorithm defaultAlgorithm = PathAlgorithm.AStar;

        [Header("Debug")]
        public bool logQueries;

        [Header("Benchmark CSV export")]
        [Tooltip("Writes one CSV row per completed path query. Enable only while collecting benchmark data.")]
        public bool exportQueryCsv;

        [Tooltip("File name written under Application.persistentDataPath/SakayTayoBenchmarks.")]
        public string queryCsvFileName = "pathfinding_raw.csv";

        [NonSerialized] public string benchmarkQueryId;

        private void Awake()
        {
            if (!RoadGraph.IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }

            if (roadGraph == null) roadGraph = FindFirstObjectByType<RoadGraph>();
        }

        /// Finds a route between two world positions. Each position is snapped to the nearest road
        /// (graph edge), not the nearest node: the nearest node can sit on another street behind
        /// buildings, which made the route guide point straight through them.
        public List<Vector2> FindPath(
            Vector2 start,
            Vector2 goal,
            PathAlgorithm algorithm,
            out PathStats stats)
        {
            stats = EmptyStats();

            RoadGraph graph = ResolveGraph();
            if (graph == null) return new List<Vector2>();
            if (!graph.IsBuilt) graph.BuildGraph();

            if (!TryFindNearestEdge(graph, start, out RoadNode startA, out RoadNode startB) ||
                !TryFindNearestEdge(graph, goal, out RoadNode goalA, out RoadNode goalB))
            {
                // A graph without edges: fall back to the nearest nodes.
                RoadNode startNode = graph.FindNearestNode(start);
                RoadNode goalNode = graph.FindNearestNode(goal);
                if (startNode == null || goalNode == null)
                    return new List<Vector2>();
                return FindPath(startNode, goalNode, algorithm, out stats);
            }

            // Try both ends of the road the trip starts on and of the road it ends on, and keep the
            // cheapest whole trip (along the road to that end, then the graph route).
            RoadNode[] starts = { startA, startB };
            RoadNode[] goals = { goalA, goalB };
            List<Vector2> best = new List<Vector2>();
            float bestCost = float.PositiveInfinity;
            foreach (RoadNode fromNode in starts)
            {
                foreach (RoadNode toNode in goals)
                {
                    List<Vector2> path = FindPath(fromNode, toNode, algorithm, out PathStats candidate);
                    if (path.Count == 0) continue;

                    float cost = Vector2.Distance(start, fromNode.transform.position) + candidate.pathCost
                        + Vector2.Distance(toNode.transform.position, goal);
                    if (cost >= bestCost) continue;

                    best = path;
                    bestCost = cost;
                    stats = candidate;
                }
            }

            return best;
        }

        /// The closest point on the road network (graph edges) to a position, i.e. where a vehicle
        /// is along its road; false when the graph has no edges.
        public bool TryGetNearestRoadPoint(Vector2 position, out Vector2 point)
        {
            point = position;
            RoadGraph graph = ResolveGraph();
            if (graph == null) return false;
            if (!graph.IsBuilt) graph.BuildGraph();
            if (!TryFindNearestEdge(graph, position, out RoadNode a, out RoadNode b)) return false;

            Vector2 start = a.transform.position;
            Vector2 segment = (Vector2)b.transform.position - start;
            float t = segment.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(position - start, segment) / segment.sqrMagnitude)
                : 0f;
            point = start + segment * t;
            return true;
        }

        /// Finds the road (graph edge) closest to a position; false when the graph has no edges.
        private static bool TryFindNearestEdge(RoadGraph graph, Vector2 position, out RoadNode a, out RoadNode b)
        {
            a = null;
            b = null;
            float bestDistanceSqr = float.PositiveInfinity;
            IReadOnlyList<RoadNode> nodes = graph.Nodes;

            for (int i = 0; i < nodes.Count; i++)
            {
                RoadNode node = nodes[i];
                if (node == null) continue;

                Vector2 nodePosition = node.transform.position;
                IReadOnlyList<RoadEdge> edges = graph.GetNeighbors(node);
                for (int j = 0; j < edges.Count; j++)
                {
                    RoadNode neighbor = edges[j].node;
                    if (neighbor == null) continue;

                    Vector2 segment = (Vector2)neighbor.transform.position - nodePosition;
                    float t = segment.sqrMagnitude > 0f
                        ? Mathf.Clamp01(Vector2.Dot(position - nodePosition, segment) / segment.sqrMagnitude)
                        : 0f;
                    float distanceSqr = (nodePosition + segment * t - position).sqrMagnitude;
                    if (distanceSqr >= bestDistanceSqr) continue;

                    bestDistanceSqr = distanceSqr;
                    a = node;
                    b = neighbor;
                }
            }

            return a != null;
        }

        // Normal gameplay calls ALWAYS use A*.
        public List<Vector2> FindPath(Vector2 start, Vector2 goal, out PathStats stats)
        {
            return FindPath(start, goal, PathAlgorithm.AStar, out stats);
        }

        // Normal gameplay calls ALWAYS use A*.
        public List<Vector2> FindPath(RoadNode start, RoadNode goal, out PathStats stats)
        {
            return FindPath(start, goal, PathAlgorithm.AStar, out stats);
        }

        public List<Vector2> FindPath(
            RoadNode start,
            RoadNode goal,
            PathAlgorithm algorithm,
            out PathStats stats)
        {
            stats = EmptyStats();

            RoadGraph graph = ResolveGraph();

            if (graph == null || start == null || goal == null)
                return new List<Vector2>();

            if (!graph.IsBuilt)
                graph.BuildGraph();

            Stopwatch stopwatch = Stopwatch.StartNew();

            List<Vector2> path = new List<Vector2>();

            Dictionary<RoadNode, float> gScore =
                new Dictionary<RoadNode, float>();

            Dictionary<RoadNode, RoadNode> cameFrom =
                new Dictionary<RoadNode, RoadNode>();

            HashSet<RoadNode> closed =
                new HashSet<RoadNode>();

            MinHeap<RoadNode> openSet = new MinHeap<RoadNode>();

            gScore[start] = 0f;
            openSet.Push(start, Heuristic(start, goal, algorithm));

            int nodesExpanded = 0;

            while (openSet.Count > 0)
            {
                RoadNode current = openSet.Pop().item;

                if (closed.Contains(current))
                    continue;

                closed.Add(current);
                nodesExpanded++;

                if (current == goal)
                    break;

                IReadOnlyList<RoadEdge> neighbors = graph.GetNeighbors(current);

                for (int i = 0; i < neighbors.Count; i++)
                {
                    RoadEdge edge = neighbors[i];
                    RoadNode neighbor = edge.node;

                    if (neighbor == null || closed.Contains(neighbor))
                        continue;

                    float tentativeG = gScore[current] + edge.cost;

                    if (gScore.TryGetValue(neighbor, out float previousG)
                        && tentativeG >= previousG)
                        continue;

                    cameFrom[neighbor] = current;
                    gScore[neighbor] = tentativeG;

                    float priority =
                        tentativeG + Heuristic(neighbor, goal, algorithm);

                    openSet.Push(neighbor, priority);
                }
            }

            float pathCost = float.PositiveInfinity;

            if (gScore.ContainsKey(goal))
            {
                ReconstructPath(start, goal, cameFrom, path);
                pathCost = gScore[goal];
            }

            stopwatch.Stop();

            stats = new PathStats
            {
                nodesExpanded = nodesExpanded,
                pathCost = pathCost,
                elapsedMilliseconds = (float)stopwatch.Elapsed.TotalMilliseconds
            };

            if (exportQueryCsv)
                AppendQueryCsv(graph, start, goal, algorithm, stats);

            if (logQueries)
            {
                Debug.Log(
                    $"{algorithm} expanded {nodesExpanded} nodes. " +
                    $"Path cost: {pathCost}, Time: {stats.elapsedMilliseconds} ms",
                    this
                );
            }

            return path;
        }

        private RoadGraph ResolveGraph()
        {
            if (!RoadGraph.IsPassengersMiguelScene) return null;
            if (roadGraph == null) roadGraph = FindFirstObjectByType<RoadGraph>();
            return roadGraph;
        }

        private static PathStats EmptyStats()
        {
            return new PathStats
            {
                nodesExpanded = 0,
                pathCost = float.PositiveInfinity,
                elapsedMilliseconds = 0f
            };
        }

        private void AppendQueryCsv(
            RoadGraph graph,
            RoadNode start,
            RoadNode goal,
            PathAlgorithm algorithm,
            PathStats stats)
        {
            try
            {
                string directory = Path.Combine(Application.persistentDataPath, "SakayTayoBenchmarks");
                Directory.CreateDirectory(directory);
                string fileName = string.IsNullOrWhiteSpace(queryCsvFileName)
                    ? "pathfinding_raw.csv"
                    : queryCsvFileName;
                string filePath = Path.Combine(directory, fileName);
                bool writeHeader = !File.Exists(filePath);

                using (StreamWriter writer = new StreamWriter(filePath, true))
                {
                    if (writeHeader)
                    {
                        writer.WriteLine(
                            "timestamp_utc,query_id,algorithm,start_node,goal_node,path_cost,elapsed_ms,nodes_expanded,road_nodes,road_edges,unity_version,platform"
                        );
                    }

                    writer.WriteLine(string.Join(",",
                        DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                        EscapeCsv(string.IsNullOrWhiteSpace(benchmarkQueryId)
                            ? start.name + "->" + goal.name
                            : benchmarkQueryId),
                        EscapeCsv(algorithm.ToString()),
                        EscapeCsv(start.name),
                        EscapeCsv(goal.name),
                        stats.pathCost.ToString("R", CultureInfo.InvariantCulture),
                        stats.elapsedMilliseconds.ToString("R", CultureInfo.InvariantCulture),
                        stats.nodesExpanded.ToString(CultureInfo.InvariantCulture),
                        graph.Nodes.Count.ToString(CultureInfo.InvariantCulture),
                        graph.UndirectedEdgeCount.ToString(CultureInfo.InvariantCulture),
                        EscapeCsv(Application.unityVersion),
                        EscapeCsv(Application.platform.ToString())
                    ));
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not write pathfinding benchmark CSV: " + exception.Message, this);
            }
        }

        private static string EscapeCsv(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }

        private static float Heuristic(RoadNode from, RoadNode goal, PathAlgorithm algorithm)
        {
            return algorithm == PathAlgorithm.AStar
                ? Vector2.Distance(from.transform.position, goal.transform.position)
                : 0f;
        }

        private static void ReconstructPath(
            RoadNode start,
            RoadNode goal,
            Dictionary<RoadNode, RoadNode> cameFrom,
            List<Vector2> path)
        {
            RoadNode current = goal;
            path.Add(current.transform.position);

            while (current != start)
            {
                if (!cameFrom.TryGetValue(current, out current))
                {
                    // The map was edited while the query was running. Returning an empty path
                    // is safer than exposing an incomplete route as valid guidance.
                    path.Clear();
                    return;
                }

                path.Add(current.transform.position);
            }

            path.Reverse();
        }

        private readonly struct HeapEntry<T>
        {
            public readonly T item;
            public readonly float priority;

            public HeapEntry(T item, float priority)
            {
                this.item = item;
                this.priority = priority;
            }
        }

        /// A small binary min-heap with duplicate entries allowed for decrease-key updates.
        private sealed class MinHeap<T>
        {
            private readonly List<HeapEntry<T>> entries = new List<HeapEntry<T>>();

            public int Count => entries.Count;

            public void Push(T item, float priority)
            {
                entries.Add(new HeapEntry<T>(item, priority));
                int index = entries.Count - 1;

                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (entries[parent].priority <= entries[index].priority) break;
                    Swap(parent, index);
                    index = parent;
                }
            }

            public HeapEntry<T> Pop()
            {
                HeapEntry<T> result = entries[0];
                int lastIndex = entries.Count - 1;
                entries[0] = entries[lastIndex];
                entries.RemoveAt(lastIndex);

                int index = 0;
                while (true)
                {
                    int left = index * 2 + 1;
                    if (left >= entries.Count) break;

                    int right = left + 1;
                    int smallest = right < entries.Count && entries[right].priority < entries[left].priority
                        ? right
                        : left;

                    if (entries[index].priority <= entries[smallest].priority) break;
                    Swap(index, smallest);
                    index = smallest;
                }

                return result;
            }

            private void Swap(int first, int second)
            {
                HeapEntry<T> temporary = entries[first];
                entries[first] = entries[second];
                entries[second] = temporary;
            }
        }
    }
}
