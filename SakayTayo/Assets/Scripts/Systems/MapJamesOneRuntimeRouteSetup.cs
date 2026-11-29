using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Runtime companion for the Map_James 1 test scene. It builds route data after the map has
    /// loaded, using the real crossroads and landmarks rather than the old detached test grid.
    /// </summary>
    public static class MapJamesOneRuntimeRouteSetup
    {
        private const string SceneName = "Map_James 1";

        //[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ConfigureAfterSceneLoad()
        {
            if (SceneManager.GetActiveScene().name != SceneName) return;

            TricyclePassengerHandler handler = Object.FindFirstObjectByType<TricyclePassengerHandler>();
            if (handler == null) return;

            Vector2 origin = handler.transform.position;
            GameObject oldGrid = GameObject.Find("PassengerRoadNodes");
            if (oldGrid != null) oldGrid.SetActive(false);

            // Reuse the routes already visible in the Hierarchy. Previously Play mode created a
            // second "_Runtime" set, so the green editor guide could be in a different place
            // from the route that an NPC was actually following.
            GameObject sidewalkRoot = GetOrCreate("MapJamesSidewalkRoutes");
            // Separate pavement blocks. No ambient route crosses the vertical road or an
            // intersection; pedestrians only use a crosswalk when a dedicated one is authored.
            SidewalkRoute northWest = GetOrCreateRoute(sidewalkRoot.transform, "Sidewalk_NorthWest", origin,
                new[] { new Vector2(-120f, 20f), new Vector2(-22f, 20f) });
            SidewalkRoute northEast = GetOrCreateRoute(sidewalkRoot.transform, "Sidewalk_NorthEast", origin,
                new[] { new Vector2(22f, 20f), new Vector2(125f, 20f) });
            SidewalkRoute southWest = GetOrCreateRoute(sidewalkRoot.transform, "Sidewalk_SouthWest", origin,
                new[] { new Vector2(-100f, -32f), new Vector2(-22f, -32f) });
            SidewalkRoute southEast = GetOrCreateRoute(sidewalkRoot.transform, "Sidewalk_SouthEast", origin,
                new[] { new Vector2(22f, -32f), new Vector2(174f, -32f) });

            // The map contains legacy SidewalkRoute components on decorative map objects.
            // Passenger spawning is opt-in so only these authored pavement paths are valid.
            northWest.allowPassengerSpawns = true;
            northEast.allowPassengerSpawns = true;
            southWest.allowPassengerSpawns = true;
            southEast.allowPassengerSpawns = true;

            ConfigureHailSpot("HailSpot_1", northWest, true);
            ConfigureHailSpot("HailSpot_2", southWest, true);
            ConfigureHailSpot("HailSpot_3", southEast, true);
            ConfigureHailSpot("HailSpot_4", northEast, true);
            ConfigureHailSpot("HailSpot_5", southEast, true);
            ConfigureHailSpot("HailSpot_6", null, false);

            // Both serialized terminal queues currently place their slots in the road at the
            // central intersection. Keep them unavailable until their queue slots are authored
            // on a sidewalk; hail passengers still use the safe, camera-culled sidewalk routes.
            ConfigureTerminalZone("TerminalZone_A", false);
            ConfigureTerminalZone("TerminalZone_B", false);

            SidewalkRoute[] sidewalkRoutes = { northWest, northEast, southWest, southEast };
            RoamingNpc[] npcs = Object.FindObjectsByType<RoamingNpc>(FindObjectsSortMode.None);
            for (int index = 0; index < npcs.Length; index++)
            {
                SidewalkRoute route = sidewalkRoutes[index % sidewalkRoutes.Length];
                npcs[index].sidewalkRoute = route;
                npcs[index].transform.position = route.PointAt(route.Length * ((index + 1f) / (npcs.Length + 1f)));
            }

            // Keep the destination markers on the real map landmarks, but guide the tricycle
            // to a curb-side stop on the road network. This prevents a final route segment
            // from cutting through houses, the park, or the pavement.
            Destination park = ConfigureLandmarkDestination("Destination_Park", "Statue Park", "Park",
                origin + new Vector2(-18f, -189f), origin + new Vector2(-18f, -254f), new Color(0.3f, 0.9f, 0.4f));
            Destination school = ConfigureLandmarkDestination("Destination_School", "School", "school_2602414_0",
                origin + new Vector2(199f, -236f), origin + new Vector2(199f, -254f), new Color(0.95f, 0.75f, 0.25f));
            Destination barangay = ConfigureLandmarkDestination("Destination_BarangayHall", "Barangay Hall", null,
                origin + new Vector2(-70f, -32f), origin + new Vector2(-70f, -22f), new Color(0.35f, 0.75f, 1f));
            Destination police = ConfigureLandmarkDestination("Destination_PoliceStation", "Police Station", "police-station_10617212_0",
                origin + new Vector2(-32f, 842f), origin + new Vector2(-18f, 716f), new Color(0.35f, 0.55f, 1f));
            Destination market = ConfigureLandmarkDestination("Destination_Market", "Market / Palengke", "supermarket_0",
                origin + new Vector2(179f, 45f), origin + new Vector2(197f, 0f), new Color(1f, 0.55f, 0.2f));
            Destination church = ConfigureLandmarkDestination("Destination_Church", "Church", "church_2300618_0",
                origin + new Vector2(-143f, 60f), origin + new Vector2(-143f, 0f), new Color(0.85f, 0.55f, 1f));
            ConfigureDestinationLists(new[] { park, school, barangay, police, market, church });
            BuildRoadGraph(origin);

            FareMatrix fares = Object.FindFirstObjectByType<FareMatrix>();
            if (fares != null) fares.Build();
        }

        /// <summary>
        /// Safety net for the passenger guide. The normal A* route uses the same road graph; if
        /// that graph is temporarily unavailable during scene startup, this returns the authored
        /// Map_James 1 curb route instead of leaving the driver with no guide at all.
        /// </summary>
        public static bool TryBuildFallbackRoadRoute(Vector2 start, Destination destination, List<Vector2> route)
        {
            if (SceneManager.GetActiveScene().name != SceneName || destination == null || route == null)
                return false;

            GameObject root = GameObject.Find("MapJamesRoadNetwork_Runtime");
            if (root == null) return false;

            RoadNode[] nodes = root.GetComponentsInChildren<RoadNode>(true);
            RoadNode closest = null;
            RoadNode stop = null;
            float closestDistanceSqr = float.PositiveInfinity;
            float stopDistanceSqr = float.PositiveInfinity;
            for (int index = 0; index < nodes.Length; index++)
            {
                RoadNode node = nodes[index];
                if (node == null) continue;
                float distanceSqr = ((Vector2)node.transform.position - start).sqrMagnitude;
                if (distanceSqr < closestDistanceSqr)
                {
                    closestDistanceSqr = distanceSqr;
                    closest = node;
                }

                float destinationDistanceSqr = ((Vector2)node.transform.position - destination.RouteStopPosition).sqrMagnitude;
                if (destinationDistanceSqr < stopDistanceSqr)
                {
                    stopDistanceSqr = destinationDistanceSqr;
                    stop = node;
                }
            }
            if (closest == null || stop == null) return false;

            Dictionary<RoadNode, RoadNode> previous = new Dictionary<RoadNode, RoadNode>();
            Queue<RoadNode> open = new Queue<RoadNode>();
            HashSet<RoadNode> visited = new HashSet<RoadNode> { closest };
            open.Enqueue(closest);
            while (open.Count > 0)
            {
                RoadNode current = open.Dequeue();
                if (current == stop) break;
                if (current.neighbors == null) continue;
                for (int index = 0; index < current.neighbors.Count; index++)
                {
                    RoadNode next = current.neighbors[index];
                    if (next == null || !visited.Add(next)) continue;
                    previous[next] = current;
                    open.Enqueue(next);
                }
            }
            if (!visited.Contains(stop)) return false;

            List<RoadNode> reverse = new List<RoadNode>();
            for (RoadNode node = stop; node != null; previous.TryGetValue(node, out node))
                reverse.Add(node);
            reverse.Reverse();
            for (int index = 0; index < reverse.Count; index++) route.Add(reverse[index].transform.position);
            return route.Count > 0;
        }

        private static void BuildRoadGraph(Vector2 origin)
        {
            GameObject root = GetOrCreate("MapJamesRoadNetwork_Runtime");
            Dictionary<string, RoadNode> nodes = new Dictionary<string, RoadNode>
            {
                ["West"] = CreateNode(root.transform, "Road_West", origin + new Vector2(-120f, 0f)),
                ["ChurchTurn"] = CreateNode(root.transform, "Road_ChurchTurn", origin + new Vector2(-143f, 0f)),
                ["Centre"] = CreateNode(root.transform, "Road_Crossroads", origin),
                ["MarketTurn"] = CreateNode(root.transform, "Road_MarketTurn", origin + new Vector2(197f, 0f)),
                ["South"] = CreateNode(root.transform, "Road_South", origin + new Vector2(0f, -254f)),
                ["ParkTurn"] = CreateNode(root.transform, "Road_Park", origin + new Vector2(-18f, -254f)),
                ["SchoolTurn"] = CreateNode(root.transform, "Road_School", origin + new Vector2(199f, -254f)),
                ["PoliceNorth"] = CreateNode(root.transform, "Road_NorthWest", origin + new Vector2(-143f, 716f)),
                ["PoliceTurn"] = CreateNode(root.transform, "Road_Police", origin + new Vector2(-18f, 716f)),
                ["BarangayStop"] = CreateNode(root.transform, "Stop_BarangayHall", origin + new Vector2(-70f, -22f)),
            };

            Link(nodes, "West", "ChurchTurn"); Link(nodes, "ChurchTurn", "Centre");
            Link(nodes, "Centre", "MarketTurn"); Link(nodes, "Centre", "South");
            Link(nodes, "South", "ParkTurn"); Link(nodes, "ParkTurn", "SchoolTurn");
            Link(nodes, "ChurchTurn", "PoliceNorth"); Link(nodes, "PoliceNorth", "PoliceTurn");
            Link(nodes, "Centre", "BarangayStop");

            RoadGraph graph = Object.FindFirstObjectByType<RoadGraph>();
            if (graph == null) return;
            RoadNode[] graphNodes = new RoadNode[nodes.Count];
            nodes.Values.CopyTo(graphNodes, 0);
            graph.findNodesInScene = false;
            graph.nodes = graphNodes;
            graph.BuildGraph();
        }

        private static Destination ConfigureLandmarkDestination(
            string name, string displayName, string landmarkName, Vector2 fallbackPosition, Vector2 roadStop, Color color)
        {
            GameObject target = GameObject.Find(name);
            if (target == null)
            {
                GameObject root = GetOrCreate("MapJamesDestinations_Runtime");
                target = GetOrCreateChild(root.transform, name);
            }

            GameObject landmark = string.IsNullOrEmpty(landmarkName) ? null : GameObject.Find(landmarkName);
            target.transform.position = landmark != null ? landmark.transform.position : fallbackPosition;
            Destination destination = target.GetComponent<Destination>();
            if (destination == null) destination = target.AddComponent<Destination>();
            destination.displayName = displayName;
            destination.color = color;
            destination.dropOffRadius = 16f;

            Transform routeStop = target.transform.Find("RouteStop");
            if (routeStop == null)
            {
                GameObject routeStopObject = new GameObject("RouteStop");
                routeStopObject.transform.SetParent(target.transform);
                routeStop = routeStopObject.transform;
            }
            routeStop.position = roadStop;
            destination.routeStop = routeStop;
            return destination;
        }

        private static void ConfigureDestinationLists(Destination[] destinations)
        {
            PassengerSpawner spawner = Object.FindFirstObjectByType<PassengerSpawner>();
            if (spawner != null) spawner.destinations = destinations;

            FareMatrix fares = Object.FindFirstObjectByType<FareMatrix>();
            if (fares != null)
                fares.Configure(spawner != null ? spawner.hailSpots : fares.pickupPoints,
                    spawner != null ? spawner.terminalZones : fares.terminalZones, destinations);
        }

        private static SidewalkRoute CreateRoute(Transform parent, string name, Vector2 origin, IReadOnlyList<Vector2> offsets)
        {
            GameObject routeObject = GetOrCreateChild(parent, name);
            SidewalkRoute route = routeObject.GetComponent<SidewalkRoute>();
            if (route == null) route = routeObject.AddComponent<SidewalkRoute>();
            for (int index = 0; index < offsets.Count; index++)
            {
                GameObject point = GetOrCreateChild(route.transform, "Point_" + index);
                point.transform.position = origin + offsets[index];
            }
            return route;
        }

        private static SidewalkRoute GetOrCreateRoute(Transform parent, string name, Vector2 origin, IReadOnlyList<Vector2> offsets)
        {
            Transform existing = parent.Find(name);
            SidewalkRoute route = existing != null ? existing.GetComponent<SidewalkRoute>() : null;

            // Keep the student's authored waypoint positions. The default coordinates are only
            // used if this is a new or incomplete route.
            if (route != null && route.transform.childCount >= 2) return route;
            return CreateRoute(parent, name, origin, offsets);
        }

        private static RoadNode CreateNode(Transform parent, string name, Vector2 position)
        {
            GameObject nodeObject = GetOrCreateChild(parent, name);
            nodeObject.transform.position = position;
            RoadNode node = nodeObject.GetComponent<RoadNode>();
            if (node == null) node = nodeObject.AddComponent<RoadNode>();
            node.neighbors.Clear();
            return node;
        }

        private static void Link(IReadOnlyDictionary<string, RoadNode> nodes, string first, string second)
        {
            nodes[first].AddBidirectionalNeighbor(nodes[second]);
        }

        private static void ConfigureHailSpot(string name, SidewalkRoute route, bool allowPassengerSpawn)
        {
            GameObject spotObject = GameObject.Find(name);
            if (spotObject == null) return;
            HailSpot spot = spotObject.GetComponent<HailSpot>();
            if (spot == null) return;
            spot.sidewalkRoute = route;
            spot.allowPassengerSpawn = allowPassengerSpawn;
            spot.requirePassengerSafeRoute = true;
        }

        private static void ConfigureTerminalZone(string name, bool allowPassengerSpawn)
        {
            GameObject terminalObject = GameObject.Find(name);
            if (terminalObject == null) return;
            TerminalZone terminal = terminalObject.GetComponent<TerminalZone>();
            if (terminal != null) terminal.allowPassengerSpawn = allowPassengerSpawn;
        }

        private static GameObject GetOrCreate(string name)
        {
            GameObject existing = GameObject.Find(name);
            return existing != null ? existing : new GameObject(name);
        }

        private static GameObject GetOrCreateChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null) return child.gameObject;
            GameObject created = new GameObject(name);
            created.transform.SetParent(parent);
            return created;
        }
    }
}
