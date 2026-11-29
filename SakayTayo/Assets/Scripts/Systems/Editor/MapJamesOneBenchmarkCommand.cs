#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>Runs the Map_James 1 benchmark in Play mode and writes the project CSV exports.</summary>
    public static class MapJamesOneBenchmarkCommand
    {
        private const string ScenePath = "Assets/Scenes/DevScenes/Map_James 1.unity";
        private const int RepetitionsPerRoute = 125; // (4 test + 15 town routes) x 125 = 2,375 paired queries.
        private const int DestinationIterations = 100000;
        private const int DestinationRuns = 6;
        private const string PathfindingCsv = "pathfinding_raw.csv";
        private const string DestinationCsv = "destination_benchmark.csv";
        private const string PathfindingScalingCsv = "pathfinding_scaling.csv";
        private const string DestinationScalingCsv = "destination_scaling.csv";
        private static readonly string[] ExportedCsvs = { PathfindingCsv, DestinationCsv, PathfindingScalingCsv, DestinationScalingCsv };
        // Landmark stops on the town road network. Unlike the 11-node test network it has loops,
        // so A* has several possible routes to choose between. Every pair becomes one route.
        private static readonly string[] TownLandmarks =
        {
            "Church_Node", "Market_Node", "School_Node", "Garden_Node", "PoliceStation_Node", "BarangayHall_Node"
        };
        [MenuItem("Tools/Sakay Tayo/Run Map James 1 Benchmark")]
        public static void RunBenchmark()
        {
            string statusPath = System.IO.Path.Combine(Application.persistentDataPath, "map_james_benchmark_status.txt");
            System.IO.File.WriteAllText(statusPath, "Menu command invoked. isPlaying=" + EditorApplication.isPlaying);
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Stop Play mode before running the Map_James 1 benchmark.");
                return;
            }

            // [Fix] The benchmark rebuilds a test road network and moves the destinations. It used to SAVE
            // that into the game scene, which broke drop-off points and route arrows. Now: save your own
            // edits first (if you want), run on a temporary copy, then reload the scene from disk.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            try
            {
                RunWhenReady();
            }
            finally
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Debug.Log("Map_James 1 reloaded from disk: the benchmark's temporary scene changes were discarded.");
            }
        }

        private static void RunWhenReady()
        {
            string statusPath = System.IO.Path.Combine(Application.persistentDataPath, "map_james_benchmark_status.txt");
            System.IO.File.WriteAllText(statusPath, "Preparing authored Map_James 1 road network.");

            // Build the real authored Map_James 1 crossroads graph before measuring.
            // This disables the old detached grid and creates the 11-node, 10-edge network.
            MapJamesOneRouteSetupUtility.Build(false); // [Fix] never saved; the scene is reloaded afterwards

            RoadGraph graph = Object.FindFirstObjectByType<RoadGraph>();
            Pathfinder pathfinder = Object.FindFirstObjectByType<Pathfinder>();
            PassengerSpawner spawner = Object.FindFirstObjectByType<PassengerSpawner>();
            GameObject root = GameObject.Find("MapJamesRoadNetwork_Runtime");
            if (root == null) root = GameObject.Find("MapJamesRoadNetwork");
            if (graph == null || pathfinder == null || spawner == null || root == null || !graph.IsBuilt)
            {
                System.IO.File.WriteAllText(statusPath,
                    "Preparation failed: graph=" + (graph != null) + "; pathfinder=" + (pathfinder != null) +
                    "; spawner=" + (spawner != null) + "; root=" + (root != null) +
                    "; graphBuilt=" + (graph != null && graph.IsBuilt));
                Debug.LogError("Map_James 1 benchmark could not prepare the authored road network.");
                return;
            }

            Dictionary<string, RoadNode> nodes = new Dictionary<string, RoadNode>();
            RoadNode[] allNodes = root.GetComponentsInChildren<RoadNode>(true);
            for (int i = 0; i < allNodes.Length; i++) nodes[allNodes[i].name] = allNodes[i];

            if (!nodes.TryGetValue("Road_West", out RoadNode start)
                || !nodes.TryGetValue("Stop_StJamesChurch", out RoadNode church)
                || !nodes.TryGetValue("Stop_Market", out RoadNode market)
                || !nodes.TryGetValue("Stop_BarangayHall", out RoadNode hall)
                || !nodes.TryGetValue("Stop_TransportTerminal", out RoadNode terminal))
            {
                Debug.LogError("Map_James 1 benchmark could not find every runtime route node.");
                return;
            }

            // Both exporters append, so start from empty files: every row and the header come from this run.
            string exportDirectory = System.IO.Path.Combine(Application.persistentDataPath, "SakayTayoBenchmarks");
            pathfinder.queryCsvFileName = PathfindingCsv;
            spawner.benchmarkCsvFileName = DestinationCsv;
            foreach (string csv in ExportedCsvs)
                DeleteIfExists(System.IO.Path.Combine(exportDirectory, csv));

            PathfindingBenchmarkRunner runner = pathfinder.GetComponent<PathfindingBenchmarkRunner>();
            if (runner == null) runner = pathfinder.gameObject.AddComponent<PathfindingBenchmarkRunner>();
            runner.pathfinder = pathfinder;
            runner.repetitions = RepetitionsPerRoute;
            runner.queryCases = new List<PathfindingBenchmarkRunner.QueryCase>
            {
                new PathfindingBenchmarkRunner.QueryCase { id = "west_to_church", start = start, goal = church },
                new PathfindingBenchmarkRunner.QueryCase { id = "west_to_market", start = start, goal = market },
                new PathfindingBenchmarkRunner.QueryCase { id = "west_to_hall", start = start, goal = hall },
                new PathfindingBenchmarkRunner.QueryCase { id = "west_to_terminal", start = start, goal = terminal },
            };

            // Query ids starting with "town_" mark the town-network routes for the analysis notebook.
            List<RoadNode> landmarks = new List<RoadNode>();
            foreach (string landmarkName in TownLandmarks)
                if (nodes.TryGetValue(landmarkName, out RoadNode landmark) && landmark.gameObject.activeInHierarchy)
                    landmarks.Add(landmark);
            if (landmarks.Count == TownLandmarks.Length)
            {
                for (int i = 0; i < landmarks.Count; i++)
                    for (int j = i + 1; j < landmarks.Count; j++)
                        runner.queryCases.Add(new PathfindingBenchmarkRunner.QueryCase
                        {
                            id = "town_" + TownId(landmarks[i]) + "_to_" + TownId(landmarks[j]),
                            start = landmarks[i],
                            goal = landmarks[j]
                        });
            }
            else
            {
                Debug.LogWarning("Town road network landmarks were not all found; only the test-network routes were benchmarked.");
            }
            runner.ExportPairedPathfindingBenchmark();

            spawner.benchmarkIterations = DestinationIterations;
            spawner.exportBenchmarkCsv = true;
            // Benchmark the real Map_James 1 crossroads rather than requiring a serialized
            // Inspector reference that does not exist until the runtime graph is created.
            spawner.benchmarkPickupPoint = nodes["Road_Crossroads"].transform;
            for (int run = 0; run < DestinationRuns; run++)
                spawner.BenchmarkDestinationAlgorithms();

            // How each algorithm grows with map size and with the number of destinations.
            MapJamesOneScalingBenchmark.RunPathfindingScaling(PathfindingScalingCsv);
            MapJamesOneScalingBenchmark.RunDestinationScaling(spawner, nodes["Road_Crossroads"].transform, DestinationScalingCsv);

            // Copy the exports next to the analysis notebook in the project folder.
            string projectDirectory = System.IO.Directory.GetParent(Application.dataPath).FullName;
            foreach (string csv in ExportedCsvs)
                System.IO.File.Copy(System.IO.Path.Combine(exportDirectory, csv), System.IO.Path.Combine(projectDirectory, csv), true);

            Debug.Log(
                "Map_James 1 benchmark complete: " + runner.queryCases.Count * RepetitionsPerRoute +
                " paired pathfinding queries and " +
                "6 destination runs of 100,000 selections. CSV files are in " +
                exportDirectory + " and were copied to " + projectDirectory + "."
            );
            System.IO.File.WriteAllText(statusPath, "Benchmark completed successfully.");
        }

        private static string TownId(RoadNode node)
        {
            return node.name.Replace("_Node", string.Empty).ToLowerInvariant();
        }

        private static void DeleteIfExists(string path)
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }
}
#endif