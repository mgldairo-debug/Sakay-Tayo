using System;
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Runs paired Dijkstra and A* queries and lets Pathfinder export one raw CSV row for each result.
    /// Attach this to Map_James 1 and configure at least one query case.
    /// </summary>
    [DisallowMultipleComponent]
    public class PathfindingBenchmarkRunner : MonoBehaviour
    {
        [Serializable]
        public class QueryCase
        {
            public string id = "route_01";
            public RoadNode start;
            public RoadNode goal;
        }

        [Tooltip("The Pathfinder that owns the CSV-export settings.")]
        public Pathfinder pathfinder;

        [Tooltip("Each case is run once with Dijkstra and once with A* for every repetition.")]
        public List<QueryCase> queryCases = new List<QueryCase>();

        [Min(1)]
        public int repetitions = 1;

        [ContextMenu("Export Paired Pathfinding Benchmark")]
        public void ExportPairedPathfindingBenchmark()
        {
            if (pathfinder == null)
                pathfinder = FindFirstObjectByType<Pathfinder>();

            if (pathfinder == null)
            {
                Debug.LogError("Pathfinding benchmark failed: no Pathfinder is assigned.", this);
                return;
            }

            if (queryCases == null || queryCases.Count == 0)
            {
                Debug.LogError("Pathfinding benchmark failed: add at least one query case.", this);
                return;
            }

            bool originalExportSetting = pathfinder.exportQueryCsv;
            string originalQueryId = pathfinder.benchmarkQueryId;
            pathfinder.exportQueryCsv = true;

            try
            {
                int completedPairs = 0;
                for (int repetition = 1; repetition <= Mathf.Max(1, repetitions); repetition++)
                {
                    for (int index = 0; index < queryCases.Count; index++)
                    {
                        QueryCase query = queryCases[index];
                        if (query == null || query.start == null || query.goal == null)
                        {
                            Debug.LogWarning("Skipping an incomplete pathfinding query case.", this);
                            continue;
                        }

                        string baseId = string.IsNullOrWhiteSpace(query.id)
                            ? "query_" + index
                            : query.id;
                        pathfinder.benchmarkQueryId = baseId + "_run_" + repetition;
                        // Alternate the order so neither algorithm always runs on the cache the other warmed.
                        bool dijkstraFirst = repetition % 2 == 1;
                        PathAlgorithm first = dijkstraFirst ? PathAlgorithm.Dijkstra : PathAlgorithm.AStar;
                        PathAlgorithm second = dijkstraFirst ? PathAlgorithm.AStar : PathAlgorithm.Dijkstra;
                        pathfinder.FindPath(query.start, query.goal, first, out _);
                        pathfinder.FindPath(query.start, query.goal, second, out _);
                        completedPairs++;
                    }
                }

                Debug.Log(
                    "Pathfinding benchmark completed. Exported " + completedPairs +
                    " paired queries to SakayTayoBenchmarks/" + pathfinder.queryCsvFileName,
                    this
                );
            }
            finally
            {
                pathfinder.benchmarkQueryId = originalQueryId;
                pathfinder.exportQueryCsv = originalExportSetting;
            }
        }
    }
}
