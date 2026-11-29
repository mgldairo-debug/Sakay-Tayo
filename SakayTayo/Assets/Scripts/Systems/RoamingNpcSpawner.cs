using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Keeps ambient RoamingNpcs alive around the tricycle, the same way TrafficSpawner does for cars.
    ///  - Spawns NPCs on sidewalk routes in a ring just OUTSIDE the camera view (no pop-in).
    ///  - Despawns NPCs that are far from the tricycle (and off screen) and reuses them from a pool.
    ///  - Keeps NPCs spaced apart so they do not stack on one spot.
    /// Put this on one empty GameObject ("RoamingNpcSpawner").
    /// NPCs already placed in the scene are collected into the pool automatically, so they no
    /// longer stay at fixed positions. Assign an NPC Prefab if you want more than the placed ones.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoamingNpcSpawner : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Optional. Used to create extra NPCs so the pool reaches Max Active. Leave empty to reuse only the NPCs already in the scene.")]
        [SerializeField] private RoamingNpc npcPrefab;
        [Tooltip("Leave empty: the tricycle is found automatically.")]
        [SerializeField] private Transform player;
        [Tooltip("Leave empty: the main camera is used.")]
        [SerializeField] private Camera viewCamera;
        [Tooltip("Optional. When assigned, NPCs can spawn only on SidewalkRoutes beneath this object. Use this to exclude decorative or legacy routes elsewhere in the scene.")]
        [SerializeField] private Transform sidewalkRouteRoot;

        [Header("Amount")]
        [SerializeField, Min(0)] private int maxActive = 12;
        [Tooltip("How many NPCs are placed at the start, anywhere within the spawn range, so the town is not empty.")]
        [SerializeField, Min(0)] private int initialCount = 6;
        [SerializeField, Min(0.1f)] private float spawnInterval = 1.2f;
        [SerializeField, Range(1, 4)] private int spawnsPerTick = 1;

        [Header("Spacing")]
        [SerializeField, Min(0.5f)] private float minNpcGap = 6f;

        [Header("Distances (added on top of the camera view)")]
        [SerializeField, Min(0f)] private float spawnPadding = 2f;
        [SerializeField, Min(1f)] private float spawnBand = 25f;
        [SerializeField, Min(1f)] private float despawnExtra = 15f;

        private readonly List<RoamingNpc> active = new List<RoamingNpc>();
        private readonly Stack<RoamingNpc> pool = new Stack<RoamingNpc>();
        // Every active SidewalkRoute in the scene registers itself here automatically.
        private static List<SidewalkRoute> routeList => SidewalkRoute.All;

        private float spawnTimer;
        private float cleanupTimer;

        private float SpawnMin => ViewRadius() + spawnPadding;
        private float SpawnMax => SpawnMin + spawnBand;
        private float DespawnDistance => SpawnMax + despawnExtra;

        private void Start()
        {
            if (!Passenger.IsPassengersMiguelScene) { enabled = false; return; }

            if (viewCamera == null) viewCamera = Camera.main;
            // Map_James 1 contains a few legacy SidewalkRoute components on decorative map
            // objects. They are not pedestrian paths, so never let the ambient spawner pick
            // them. Other scenes may opt in through the serialized field instead.
            if (sidewalkRouteRoot == null)
            {
                GameObject authoredRoutes = GameObject.Find("MapJamesSidewalkRoutes");
                if (authoredRoutes != null) sidewalkRouteRoot = authoredRoutes.transform;
            }
            if (player == null)
            {
                TricyclePassengerHandler handler = FindFirstObjectByType<TricyclePassengerHandler>();
                if (handler != null) player = handler.transform;
            }

            // Take over NPCs that were placed by hand (or by MapJamesOneRuntimeRouteSetup).
            RoamingNpc[] existing = FindObjectsByType<RoamingNpc>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < existing.Length; i++)
                Release(existing[i], false);

            if (npcPrefab != null)
            {
                int total = pool.Count;
                while (total < maxActive)
                {
                    RoamingNpc extra = Instantiate(npcPrefab, transform);
                    extra.name = "RoamingNpc_Pooled_" + total;
                    Release(extra, false);
                    total++;
                }
            }

            if (player == null || viewCamera == null || !HasUsableRoute() || pool.Count == 0)
            {
                Debug.LogWarning("RoamingNpcSpawner needs a tricycle, a camera, at least one sidewalk route and at least one NPC. Roaming NPCs are off.", this);
                enabled = false;
                return;
            }

            // Fill the world once at the start; these may be anywhere in range, even on screen.
            for (int i = 0; i < initialCount; i++) TrySpawn(true);
        }

        private void Update()
        {
            spawnTimer += Time.deltaTime;
            if (spawnTimer >= spawnInterval)
            {
                spawnTimer = 0f;
                for (int i = 0; i < spawnsPerTick; i++) TrySpawn(false);
            }

            cleanupTimer += Time.deltaTime;
            if (cleanupTimer >= 0.5f)
            {
                cleanupTimer = 0f;
                Cleanup();
            }
        }

        private void TrySpawn(bool initialFill)
        {
            if (active.Count >= maxActive || pool.Count == 0 || routeList.Count == 0) return;

            Vector2 playerPos = player.position;
            float min = initialFill ? 0f : SpawnMin;
            float max = SpawnMax;

            for (int attempt = 0; attempt < 30; attempt++)
            {
                SidewalkRoute route = routeList[Random.Range(0, routeList.Count)];
                if (!IsUsableRoute(route)) continue;

                float along = Random.Range(0f, route.Length);
                Vector2 point = route.PointAt(along);

                float distance = Vector2.Distance(point, playerPos);
                if (distance < min || distance > max) continue;
                if (!initialFill && IsOnScreen(point, 0.1f)) continue;
                if (!HasRoom(point)) continue;

                RoamingNpc npc = pool.Pop();
                npc.gameObject.SetActive(true);
                npc.Begin(route, along);
                active.Add(npc);
                return;
            }
        }

        private bool HasRoom(Vector2 point)
        {
            float gapSqr = minNpcGap * minNpcGap;
            for (int i = 0; i < active.Count; i++)
                if (((Vector2)active[i].transform.position - point).sqrMagnitude < gapSqr) return false;
            return true;
        }

        private bool HasUsableRoute()
        {
            for (int i = 0; i < routeList.Count; i++)
                if (IsUsableRoute(routeList[i])) return true;
            return false;
        }

        private bool IsUsableRoute(SidewalkRoute route)
        {
            return route != null
                && route.Length > 0.01f
                && (sidewalkRouteRoot == null || route.transform.IsChildOf(sidewalkRouteRoot));
        }

        private void Cleanup()
        {
            Vector2 playerPos = player.position;
            float limit = DespawnDistance;
            float limitSqr = limit * limit;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                RoamingNpc npc = active[i];
                if (npc == null) { active.RemoveAt(i); continue; }

                Vector2 pos = npc.transform.position;
                bool tooFar = (pos - playerPos).sqrMagnitude > limitSqr;
                if (tooFar && !IsOnScreen(pos, 0.1f))
                {
                    active.RemoveAt(i);
                    Release(npc, true);
                }
            }
        }

        private void Release(RoamingNpc npc, bool wasActive)
        {
            if (wasActive) active.Remove(npc);
            npc.gameObject.SetActive(false);
            pool.Push(npc);
        }

        private float ViewRadius()
        {
            if (viewCamera == null || !viewCamera.orthographic) return 15f;
            float h = viewCamera.orthographicSize;
            float w = h * viewCamera.aspect;
            return Mathf.Sqrt(w * w + h * h);
        }

        private bool IsOnScreen(Vector2 worldPoint, float margin)
        {
            Vector3 v = viewCamera.WorldToViewportPoint(worldPoint);
            return v.z > 0f && v.x > -margin && v.x < 1f + margin && v.y > -margin && v.y < 1f + margin;
        }

        private void OnDrawGizmosSelected()
        {
            if (player == null) return;
            Gizmos.color = Color.yellow;
            DrawCircle(player.position, SpawnMin);
            DrawCircle(player.position, SpawnMax);
            Gizmos.color = Color.red;
            DrawCircle(player.position, DespawnDistance);
        }

        private static void DrawCircle(Vector3 center, float radius)
        {
            const int steps = 48;
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float a = i * Mathf.PI * 2f / steps;
                Vector3 next = center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
