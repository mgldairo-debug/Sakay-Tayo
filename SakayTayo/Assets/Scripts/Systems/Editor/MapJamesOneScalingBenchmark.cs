#if UNITY_EDITOR
using UnityEngine;

namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>
    /// Scaling benchmarks for the analysis notebook: Dijkstra vs. A* on larger generated road grids, and the four
    /// destination pickers on larger destination pools. Both use temporary scene objects that are removed afterwards.
    /// </summary>
    public static class MapJamesOneScalingBenchmark
    {
        private static readonly int[] GridSides = { 7, 14, 28, 56 }; // 49 to 3,136 road nodes.
        private const int PairsPerGrid = 200;
        private const float GridSpacing = 40f;
        // Random offset per node, so road lengths differ and most routes have a single cheapest path.
        private const float GridJitter = 8f;
        private static readonly int[] DestinationCounts = { 4, 10, 100, 1000 };
        private const int DestinationRuns = 3;
        // Selections x pool size per run, so large pools take about as long as small ones.
        private const int DestinationWorkBudget = 400000;
        private const int Seed = 42;

        public static void RunPathfindingScaling(string csvFileName)
        {
            System.Random random = new System.Random(Seed);
            GameObject root = new GameObject("ScalingBenchmark_Grids");
            try
            {
                RoadGraph graph = root.AddComponent<RoadGraph>();
                graph.findNodesInScene = false;
                Pathfinder pathfinder = root.AddComponent<Pathfinder>();
                pathfinder.roadGraph = graph;
                pathfinder.exportQueryCsv = true;
                pathfinder.queryCsvFileName = csvFileName;

                foreach (int side in GridSides)
                {
                    GameObject gridRoot = new GameObject("Grid_" + side);
                    gridRoot.transform.SetParent(root.transform);
                    RoadNode[] nodes = new RoadNode[side * side];
                    for (int row = 0; row < side; row++)
                    {
                        for (int column = 0; column < side; column++)
                        {
                            GameObject nodeObject = new GameObject("Grid" + side + "_" + row + "_" + column);
                            nodeObject.transform.SetParent(gridRoot.transform);
                            nodeObject.transform.position = new Vector3(
                                column * GridSpacing + Jitter(random), row * GridSpacing + Jitter(random), 0f);
                            nodes[row * side + column] = nodeObject.AddComponent<RoadNode>();
                        }
                    }

                    for (int row = 0; row < side; row++)
                    {
                        for (int column = 0; column < side; column++)
                        {
                            RoadNode node = nodes[row * side + column];
                            if (column + 1 < side) node.AddBidirectionalNeighbor(nodes[row * side + column + 1]);
                            if (row + 1 < side) node.AddBidirectionalNeighbor(nodes[(row + 1) * side + column]);
                        }
                    }

                    graph.nodes = nodes;
                    graph.BuildGraph();

                    for (int pair = 1; pair <= PairsPerGrid; pair++)
                    {
                        RoadNode start = nodes[random.Next(nodes.Length)];
                        RoadNode goal = nodes[random.Next(nodes.Length)];
                        while (goal == start) goal = nodes[random.Next(nodes.Length)];

                        // Alternate the order so neither algorithm always runs on the cache the other warmed.
                        bool dijkstraFirst = pair % 2 == 1;
                        pathfinder.benchmarkQueryId = "grid" + side + "_pair_" + pair;
                        pathfinder.FindPath(start, goal, dijkstraFirst ? PathAlgorithm.Dijkstra : PathAlgorithm.AStar, out _);
                        pathfinder.FindPath(start, goal, dijkstraFirst ? PathAlgorithm.AStar : PathAlgorithm.Dijkstra, out _);
                    }

                    Object.DestroyImmediate(gridRoot);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        public static void RunDestinationScaling(PassengerSpawner spawner, Transform pickup, string csvFileName)
        {
            Destination[] originalDestinations = spawner.destinations;
            int originalIterations = spawner.benchmarkIterations;
            string originalFileName = spawner.benchmarkCsvFileName;
            System.Random random = new System.Random(Seed);
            GameObject root = new GameObject("ScalingBenchmark_Destinations");
            try
            {
                spawner.benchmarkCsvFileName = csvFileName;
                spawner.benchmarkPickupPoint = pickup;
                float minimum = Mathf.Max(1f, spawner.minTripDistance);

                foreach (int count in DestinationCounts)
                {
                    Destination[] pool = new Destination[count];
                    for (int i = 0; i < count; i++)
                    {
                        // Every fourth stop is closer than minTripDistance, so about 75% of the pool is valid.
                        bool valid = i % 4 != 0;
                        float distance = valid
                            ? Mathf.Lerp(minimum * 1.2f, minimum * 40f, (float)random.NextDouble())
                            : Mathf.Lerp(0f, minimum * 0.8f, (float)random.NextDouble());
                        float angle = (float)random.NextDouble() * Mathf.PI * 2f;

                        GameObject stop = new GameObject("ScalingDestination_" + count + "_" + i);
                        stop.transform.SetParent(root.transform);
                        stop.transform.position = pickup.position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * distance;
                        pool[i] = stop.AddComponent<Destination>();
                    }

                    spawner.destinations = pool;
                    spawner.benchmarkIterations = Mathf.Max(1000, DestinationWorkBudget / count);
                    for (int run = 0; run < DestinationRuns; run++)
                        spawner.BenchmarkDestinationAlgorithms();
                }
            }
            finally
            {
                spawner.destinations = originalDestinations;
                spawner.benchmarkIterations = originalIterations;
                spawner.benchmarkCsvFileName = originalFileName;
                Object.DestroyImmediate(root);
            }
        }

        private static float Jitter(System.Random random)
        {
            return (float)(random.NextDouble() * 2.0 - 1.0) * GridJitter;
        }
    }
}
#endif
