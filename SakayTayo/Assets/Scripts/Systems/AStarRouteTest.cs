
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    public class AStarRouteTest : MonoBehaviour
    {
        public Pathfinder pathfinder;
        public RoadNode startNode;
        public RoadNode goalNode;

        private List<Vector2> testedPath;

        private void Start()
        {
            if (pathfinder == null || startNode == null || goalNode == null)
            {
                Debug.LogError("AStarRouteTest: Assign Pathfinder, Start Node, and Goal Node.");
                return;
            }

            if (!pathfinder.enabled)
            {
                Debug.LogError("AStarRouteTest: Pathfinder is disabled.");
                return;
            }

            PathStats stats;

            testedPath = pathfinder.FindPath(
                startNode,
                goalNode,
                out stats
            );

            if (testedPath.Count == 0)
            {
                Debug.LogError("A* FAILED: No route found between the selected nodes.");
                return;
            }

            Debug.Log(
                $"A* SUCCESS! Path points: {testedPath.Count}, " +
                $"Nodes expanded: {stats.nodesExpanded}, " +
                $"Path cost: {stats.pathCost}, " +
                $"Time: {stats.elapsedMilliseconds} ms"
            );
        }

        private void OnDrawGizmos()
        {
            if (testedPath == null || testedPath.Count < 2)
                return;

            Gizmos.color = Color.green;

            for (int i = 0; i < testedPath.Count - 1; i++)
            {
                Gizmos.DrawLine(testedPath[i], testedPath[i + 1]);
                Gizmos.DrawSphere(testedPath[i], 0.12f);
            }

            Gizmos.DrawSphere(testedPath[testedPath.Count - 1], 0.12f);
        }
    }
}

