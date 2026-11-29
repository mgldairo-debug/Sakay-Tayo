#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>Builds the Map_James 1 sidewalk and vehicle guidance network around its crossroads.</summary>
    public static class MapJamesOneRouteSetupUtility
    {
        private const string ScenePath = "Assets/Scenes/DevScenes/Map_James 1.unity";

        [MenuItem("Tools/Sakay Tayo/Build Map James 1 Sidewalks and Routes")]
        public static void Build()
        {
            // [Fix] This rebuild moves hand-placed objects and saves the scene, so ask first.
            if (!EditorUtility.DisplayDialog("Rebuild Map_James 1 routes?",
                    "This MOVES the Market, School, Barangay Hall and Terminal destinations (and their drop-off " +
                    "RouteStops), the hail spots and the ambient NPCs into a test layout around the tricycle, " +
                    "rewires the road nodes, and SAVES the scene.\n\nThe hand-placed layout of the game will be lost.",
                    "Rebuild and save", "Cancel"))
                return;
            Build(true);
        }

        /// <summary>
        /// [Fix] saveScene = false is used by the benchmark: it builds the test network, measures, and then
        /// reloads the scene from disk, so none of these changes are kept.
        /// </summary>
        public static void Build(bool saveScene)
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                Debug.LogError("Open Map_James 1 before building its sidewalk and road routes.");
                return;
            }

            TricyclePassengerHandler handler = Object.FindFirstObjectByType<TricyclePassengerHandler>();
            if (handler == null)
            {
                Debug.LogError("Map_James 1 needs its tricycle before routes can be created.");
                return;
            }

            Vector2 origin = handler.transform.position;
            GameObject oldGrid = GameObject.Find("PassengerRoadNodes");
            if (oldGrid != null) oldGrid.SetActive(false);

            GameObject sidewalkRoot = GetOrCreate("MapJamesSidewalkRoutes");
            SidewalkRoute northWest = CreateRoute(sidewalkRoot.transform, "Sidewalk_NorthWest", origin,
                new[] { new Vector2(-120f, 20f), new Vector2(-22f, 20f) });
            SidewalkRoute northEast = CreateRoute(sidewalkRoot.transform, "Sidewalk_NorthEast", origin,
                new[] { new Vector2(22f, 20f), new Vector2(125f, 20f) });
            SidewalkRoute southWest = CreateRoute(sidewalkRoot.transform, "Sidewalk_SouthWest", origin,
                new[] { new Vector2(-100f, -32f), new Vector2(-22f, -32f) });
            SidewalkRoute southEast = CreateRoute(sidewalkRoot.transform, "Sidewalk_SouthEast", origin,
                new[] { new Vector2(22f, -32f), new Vector2(174f, -32f) });
            ConfigureHailSpot("HailSpot_1", northWest, true);
            ConfigureHailSpot("HailSpot_2", southWest, true);
            ConfigureHailSpot("HailSpot_3", southEast, true);
            ConfigureHailSpot("HailSpot_4", northEast, true);
            ConfigureHailSpot("HailSpot_5", southEast, true);
            ConfigureHailSpot("HailSpot_6", null, false);

            SidewalkRoute[] sidewalkRoutes = { northWest, northEast, southWest, southEast };
            RoamingNpc[] npcs = Object.FindObjectsByType<RoamingNpc>(FindObjectsSortMode.None);
            for (int index = 0; index < npcs.Length; index++)
            {
                RoamingNpc npc = npcs[index];
                SidewalkRoute route = sidewalkRoutes[index % sidewalkRoutes.Length];
                npc.sidewalkRoute = route;
                npc.transform.position = route.PointAt(route.Length * ((index + 1f) / (npcs.Length + 1f)));
                EditorUtility.SetDirty(npc);
            }

            ConfigureLandmarkDestinations(origin);
            BuildRoadGraph(origin);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            if (saveScene) EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("Map_James 1 routes created: ambient NPCs and passengers use sidewalks; destination guidance follows the crossroads and landmark turnoffs.");
        }

        private static void ConfigureLandmarkDestinations(Vector2 origin)
        {
            SetDestination("Destination_Market", "Market", origin + new Vector2(85f, 20f), origin + new Vector2(85f, 10f));
            SetDestination("Destination_School", "St. James Church", origin + new Vector2(-70f, 20f), origin + new Vector2(-70f, 10f));
            SetDestination("Destination_BarangayHall", "Barangay Hall", origin + new Vector2(-70f, -32f), origin + new Vector2(-70f, -22f));
            SetDestination("Destination_Terminal", "Transport Terminal", origin + new Vector2(85f, -32f), origin + new Vector2(85f, -22f));
        }

        private static void SetDestination(string objectName, string displayName, Vector2 position, Vector2 roadStop)
        {
            GameObject target = GameObject.Find(objectName);
            if (target == null) return;
            target.transform.position = position;
            Destination destination = target.GetComponent<Destination>();
            if (destination != null)
            {
                destination.displayName = displayName;
                Transform routeStop = target.transform.Find("RouteStop");
                if (routeStop == null)
                {
                    GameObject routeStopObject = new GameObject("RouteStop");
                    routeStopObject.transform.SetParent(target.transform);
                    routeStop = routeStopObject.transform;
                }
                routeStop.position = roadStop;
                destination.routeStop = routeStop;
                EditorUtility.SetDirty(destination);
            }
        }

        private static void BuildRoadGraph(Vector2 origin)
        {
            GameObject root = GetOrCreate("MapJamesRoadNetwork");
            Dictionary<string, RoadNode> nodes = new Dictionary<string, RoadNode>();
            nodes["West"] = CreateNode(root.transform, "Road_West", origin + new Vector2(-120f, 0f));
            nodes["ChurchTurn"] = CreateNode(root.transform, "Road_ChurchTurn", origin + new Vector2(-70f, 0f));
            nodes["Centre"] = CreateNode(root.transform, "Road_Crossroads", origin);
            nodes["MarketTurn"] = CreateNode(root.transform, "Road_MarketTurn", origin + new Vector2(85f, 0f));
            nodes["East"] = CreateNode(root.transform, "Road_East", origin + new Vector2(140f, 0f));
            nodes["North"] = CreateNode(root.transform, "Road_North", origin + new Vector2(0f, 90f));
            nodes["South"] = CreateNode(root.transform, "Road_South", origin + new Vector2(0f, -110f));
            nodes["ChurchStop"] = CreateNode(root.transform, "Stop_StJamesChurch", origin + new Vector2(-70f, 10f));
            nodes["MarketStop"] = CreateNode(root.transform, "Stop_Market", origin + new Vector2(85f, 10f));
            nodes["HallStop"] = CreateNode(root.transform, "Stop_BarangayHall", origin + new Vector2(-70f, -22f));
            nodes["TerminalStop"] = CreateNode(root.transform, "Stop_TransportTerminal", origin + new Vector2(85f, -22f));

            Link(nodes, "West", "ChurchTurn"); Link(nodes, "ChurchTurn", "Centre"); Link(nodes, "Centre", "MarketTurn"); Link(nodes, "MarketTurn", "East");
            Link(nodes, "Centre", "North"); Link(nodes, "Centre", "South");
            Link(nodes, "ChurchTurn", "ChurchStop"); Link(nodes, "MarketTurn", "MarketStop");
            Link(nodes, "ChurchTurn", "HallStop"); Link(nodes, "MarketTurn", "TerminalStop");

            RoadGraph graph = Object.FindFirstObjectByType<RoadGraph>();
            if (graph != null) graph.BuildGraph();
        }

        private static SidewalkRoute CreateRoute(Transform parent, string name, Vector2 origin, IReadOnlyList<Vector2> offsets)
        {
            GameObject routeObject = GetOrCreateChild(parent, name);
            SidewalkRoute route = routeObject.GetComponent<SidewalkRoute>();
            if (route == null) route = routeObject.AddComponent<SidewalkRoute>();
            for (int index = 0; index < offsets.Count; index++)
            {
                Transform point = route.transform.Find("Point_" + index);
                if (point == null)
                {
                    GameObject pointObject = new GameObject("Point_" + index);
                    pointObject.transform.SetParent(route.transform);
                    point = pointObject.transform;
                }
                point.position = origin + offsets[index];
            }
            return route;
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

        private static void ConfigureHailSpot(string name, SidewalkRoute route, bool allowPassengerSpawn)
        {
            GameObject objectAtSpot = GameObject.Find(name);
            if (objectAtSpot == null) return;
            HailSpot spot = objectAtSpot.GetComponent<HailSpot>();
            if (spot == null) return;
            spot.sidewalkRoute = route;
            spot.allowPassengerSpawn = allowPassengerSpawn;
            EditorUtility.SetDirty(spot);
        }

        private static void Link(IReadOnlyDictionary<string, RoadNode> nodes, string first, string second)
        {
            nodes[first].AddBidirectionalNeighbor(nodes[second]);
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
#endif