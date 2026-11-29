#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>
    /// Applies the passenger-system world-unit conversion to Map_James 1 without moving any
    /// designer-placed pickup spots, destinations, or roaming areas.
    /// </summary>
    public static class MapJamesOnePassengerSetupUtility
    {
        private const string ScenePath = "Assets/Scenes/DevScenes/Map_James 1.unity";
        private const float WorldScale = 2.5f;

        [MenuItem("Tools/Sakay Tayo/Prepare Map James 1 Passenger Test")]
        public static void Prepare()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError("Open Assets/Scenes/DevScenes/Map_James 1.unity before preparing the passenger test.");
                return;
            }

            Passenger passengerPrefab = AssetDatabase.LoadAssetAtPath<Passenger>("Assets/Prefabs/Passengers/Passenger.prefab");
            if (passengerPrefab == null)
            {
                Debug.LogError("Passenger prefab is missing; Map_James 1 passenger test was not changed.");
                return;
            }

            // These are explicit final values rather than repeated multiplications, so the
            // menu item is safe to run again after a scene refresh.
            passengerPrefab.wanderRadius = 3.125f;              // 1.25 * 2.5
            passengerPrefab.wanderSpeed = 3.75f;                // 1.5 * 2.5
            passengerPrefab.approachSpeed = 10f;                // 4 * 2.5
            passengerPrefab.approachStoppingDistance = 3.75f;   // 1.5 * 2.5
            passengerPrefab.hailChanceWhenNearby = 1f;
            passengerPrefab.hailDecisionIntervalRange = new Vector2(0.5f, 1f);
            EditorUtility.SetDirty(passengerPrefab);

            PassengerSpawner spawner = Object.FindFirstObjectByType<PassengerSpawner>();
            TricyclePassengerHandler handler = Object.FindFirstObjectByType<TricyclePassengerHandler>();
            if (spawner == null || handler == null)
            {
                Debug.LogError("Map_James 1 needs both PassengerSpawner and TricyclePassengerHandler to run the test.");
                return;
            }

            spawner.spawnRadius = 60f;                          // 24 * 2.5
            spawner.despawnRadius = 75f;                        // 30 * 2.5
            spawner.minTripDistance = 25f;                      // 10 * 2.5
            spawner.initialSpawnDelay = 0.25f;
            spawner.automaticSpawnDelayRange = new Vector2(0.5f, 1f);
            spawner.logSpawning = false;

            handler.maxDropOffSpeed = 1.25f;                    // 0.5 * 2.5
            handler.hailRange = 20f;                            // 8 * 2.5
            handler.acceptSpeed = 3.125f;                       // 1.25 * 2.5
            handler.waypointReachedDistance = 1.875f;           // 0.75 * 2.5
            handler.offRouteDistance = 5f;                      // 2 * 2.5
            handler.routeLineWidth = 0.4f;                      // 0.16 * 2.5
            ScalePickupTrigger(handler.gameObject);

            GameObject passengerWorld = GameObject.Find("PassengerWorld");
            if (passengerWorld != null)
                passengerWorld.transform.position = handler.transform.position;

            GameObject roadNodes = GameObject.Find("PassengerRoadNodes");
            if (roadNodes != null)
            {
                roadNodes.transform.position = handler.transform.position;
                roadNodes.transform.localScale = new Vector3(WorldScale, WorldScale, 1f);
                EditorUtility.SetDirty(roadNodes);
            }

            foreach (TerminalZone terminal in Object.FindObjectsByType<TerminalZone>(FindObjectsSortMode.None))
            {
                terminal.refillRange = 60f;                     // 24 * 2.5
                for (int index = 0; index < terminal.queueSlots.Length; index++)
                {
                    Transform slot = terminal.queueSlots[index];
                    if (slot != null)
                        slot.localPosition = new Vector3(0f, 3.125f - index * 2.625f, slot.localPosition.z);
                }
                EditorUtility.SetDirty(terminal);
            }

            foreach (RoamingNpc npc in Object.FindObjectsByType<RoamingNpc>(FindObjectsSortMode.None))
            {
                // The bounds follow the relocated test area; they are not multiplied each time.
                Vector2 centre = handler.transform.position;
                npc.mapMin = centre + new Vector2(-20.3f, -19.82f);
                npc.mapMax = centre + new Vector2(20.7f, 20.18f);
                npc.minimumTravelDistance = 10f;                // 4 * 2.5
                npc.moveSpeed = 5f;                             // 2 * 2.5
                npc.arrivalDistance = 0.2f;                     // 0.08 * 2.5
                EditorUtility.SetDirty(npc);
            }

            // Pickup/destination trigger areas are gameplay thresholds and therefore scale with
            // the world; their transforms and designer-chosen locations remain intact.
            foreach (Destination destination in Object.FindObjectsByType<Destination>(FindObjectsSortMode.None))
            {
                BoxCollider2D trigger = destination.GetComponent<BoxCollider2D>();
                if (trigger != null) trigger.size = Vector2.one * 10f; // 4 * 2.5
                EditorUtility.SetDirty(destination);
            }

            FareMatrix fareMatrix = Object.FindFirstObjectByType<FareMatrix>();
            if (fareMatrix != null) EditorUtility.SetDirty(fareMatrix);
            EditorUtility.SetDirty(spawner);
            EditorUtility.SetDirty(handler);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Map_James 1 passenger test is ready: scaled movement/interaction thresholds, rapid test spawns, roaming NPCs, and build scene configured.");
        }

        public static void PrepareFromCommandLine()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("Map_James 1 setup cannot run in Play Mode.");
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Prepare();
        }

        private static void ScalePickupTrigger(GameObject tricycle)
        {
            CircleCollider2D[] circles = tricycle.GetComponentsInChildren<CircleCollider2D>(true);
            foreach (CircleCollider2D circle in circles)
            {
                if (!circle.isTrigger || circle.transform == tricycle.transform) continue;
                circle.radius = 5f; // 2 * 2.5
                EditorUtility.SetDirty(circle);
                return;
            }
        }
    }
}
#endif
