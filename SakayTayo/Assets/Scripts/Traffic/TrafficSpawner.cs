using System.Collections.Generic;
using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Traffic
{
    /// <summary>
    /// Keeps ambient cars alive around the player.
    ///  - Spawns cars on TrafficLanes in a ring just OUTSIDE the camera view, so they never pop in on screen.
    ///  - Spawns extra AHEAD of the player (the direction he is driving), so the road ahead is already alive.
    ///  - Keeps cars spaced apart, avoids repeating the same car colour next to each other,
    ///    and allows more cars when long lanes are nearby.
    ///  - Despawns cars that are far away, or waiting at a lane end while off screen, and reuses them.
    /// Put this on one empty GameObject ("TrafficManager"). Distances adapt to the camera size.
    /// </summary>
    public class TrafficSpawner : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Sprite[] carSprites;
        [Tooltip("Leave empty: the tricycle is found automatically.")]
        [SerializeField] private Transform player;
        [Tooltip("Leave empty: the main camera is used.")]
        [SerializeField] private Camera viewCamera;

        [Header("Amount")]
        [Tooltip("The minimum number of cars allowed. Long lanes nearby raise the limit (see Cars Per 100 Units).")]
        [SerializeField, Min(0)] private int maxCars = 10;
        [SerializeField, Min(0.1f)] private float spawnInterval = 0.8f;
        [Tooltip("How many cars can be added each time the interval passes.")]
        [SerializeField, Range(1, 5)] private int spawnsPerTick = 2;
        [Tooltip("Density: how many cars are allowed per 100 units of nearby lane.")]
        [SerializeField, Min(0f)] private float carsPer100Units = 6f;

        [Header("Spacing and variety")]
        [Tooltip("Minimum distance along a lane between a new car and any car already on it.")]
        [SerializeField, Min(1f)] private float minLaneGap = 9f;
        [Tooltip("A new car will not use the same colour as a car this close on the same lane.")]
        [SerializeField, Min(1f)] private float colorAvoidDistance = 25f;

        [Header("Car behaviour")]
        [SerializeField, Min(0.5f)] private float minSpeed = 2.5f;
        [SerializeField, Min(0.5f)] private float maxSpeed = 4.5f;
        [SerializeField, Min(0f)] private float hitStopSeconds = 3f;
        [Tooltip("World scale applied when a pooled traffic car is first created.")]
        [SerializeField] private Vector3 carScale = new Vector3(1.7f, 1.5f, 1f);
        [SerializeField, Min(0.1f)] private float acceleration = 1.5f;
        [SerializeField] private int sortingOrder = 1;

        [Header("Distances (added on top of the camera view)")]
        [SerializeField, Min(0f)] private float spawnPadding = 2f;   // gap between the screen edge and the spawn ring
        [SerializeField, Min(1f)] private float spawnBand = 12f;     // thickness of the spawn ring
        [SerializeField, Min(1f)] private float despawnExtra = 8f;   // how far past the ring before a car is removed

        [Header("Spawning ahead of the player")]
        [Tooltip("Extra distance, in the driving direction, at which cars may already appear.")]
        [SerializeField, Min(0f)] private float aheadExtraDistance = 18f;
        [Tooltip("While driving, how often a spawn spot BEHIND the player is skipped (0 = never, 1 = always).")]
        [SerializeField, Range(0f, 1f)] private float behindSkipChance = 0.7f;

        private readonly List<TrafficCar> active = new List<TrafficCar>();
        private readonly Stack<TrafficCar> pool = new Stack<TrafficCar>();
        private readonly Collider2D[] overlapBuffer = new Collider2D[2];
        private readonly List<int> candidateSprites = new List<int>();
        private ContactFilter2D solidOnly;

        private float spawnTimer;
        private float cleanupTimer;
        private int allowedCars;
        private int lastSpriteIndex = -1;

        // Which way the player is driving (smoothed), used to spawn ahead.
        private Vector2 lastPlayerPos;
        private Vector2 smoothVelocity;
        private Vector2 heading = Vector2.up;
        private bool isMoving;

        private float SpawnMin => ViewRadius() + spawnPadding;
        private float SpawnMax => SpawnMin + spawnBand;
        private float DespawnDistance => SpawnMax + despawnExtra;

        private void Awake()
        {
            solidOnly = new ContactFilter2D();
            solidOnly.useTriggers = false;
            allowedCars = maxCars;
        }

        private void Start()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (player == null)
            {
                var tricycle = FindFirstObjectByType<TricycleController>();
                if (tricycle != null) player = tricycle.transform;
            }

            if (player == null || viewCamera == null || carSprites == null || carSprites.Length == 0)
            {
                Debug.LogWarning("TrafficSpawner needs a player, a camera and at least one car sprite. Traffic is off.", this);
                enabled = false;
                return;
            }

            lastPlayerPos = player.position;
        }

        private void Update()
        {
            TrackHeading();

            spawnTimer += Time.deltaTime;
            if (spawnTimer >= spawnInterval)
            {
                spawnTimer = 0f;
                for (int i = 0; i < spawnsPerTick; i++) TrySpawn();
            }

            cleanupTimer += Time.deltaTime;
            if (cleanupTimer >= 0.5f)
            {
                cleanupTimer = 0f;
                allowedCars = ComputeAllowedCars();
                Cleanup();
            }
        }

        // ---------------------------------------------------------------- Heading

        private void TrackHeading()
        {
            Vector2 pos = player.position;
            if (Time.deltaTime > 0f)
            {
                Vector2 velocity = (pos - lastPlayerPos) / Time.deltaTime;
                smoothVelocity = Vector2.Lerp(smoothVelocity, velocity, 5f * Time.deltaTime);
            }
            lastPlayerPos = pos;

            isMoving = smoothVelocity.sqrMagnitude > 1f;           // faster than 1 unit/s
            heading = isMoving ? smoothVelocity.normalized : (Vector2)player.up;
        }

        private bool IsAhead(Vector2 point, Vector2 playerPos)
        {
            Vector2 toPoint = point - playerPos;
            if (toPoint.sqrMagnitude < 0.01f) return false;
            return Vector2.Dot(toPoint.normalized, heading) > 0.3f;
        }

        // ---------------------------------------------------------------- Spawning

        private void TrySpawn()
        {
            if (active.Count >= allowedCars || TrafficLane.All.Count == 0) return;

            Vector2 playerPos = player.position;
            float min = SpawnMin;

            for (int attempt = 0; attempt < 30; attempt++)
            {
                TrafficLane lane = TrafficLane.All[Random.Range(0, TrafficLane.All.Count)];
                Vector2 point = lane.PointAt(Random.value);

                bool ahead = IsAhead(point, playerPos);
                float max = SpawnMax + (isMoving && ahead ? aheadExtraDistance : 0f);

                float distance = Vector2.Distance(point, playerPos);
                if (distance < min || distance > max) continue;

                // While driving, mostly skip spots behind the player so cars appear where he is heading.
                if (isMoving && !ahead && Random.value < behindSkipChance) continue;

                if (IsOnScreen(point, 0.1f)) continue;

                float progress = lane.Progress(point);
                if (!HasRoomOnLane(lane, progress)) continue;
                if (Physics2D.OverlapCircle(point, 1.5f, solidOnly, overlapBuffer) > 0) continue;

                SpawnCar(lane, point, progress);
                return;
            }
        }

        /// <summary>True if no car on this lane is closer than minLaneGap to the spawn point.</summary>
        private bool HasRoomOnLane(TrafficLane lane, float progress)
        {
            for (int i = 0; i < active.Count; i++)
            {
                TrafficCar car = active[i];
                if (car.Lane == lane && Mathf.Abs(car.LaneProgress - progress) < minLaneGap) return false;
            }
            return true;
        }

        private void SpawnCar(TrafficLane lane, Vector2 position, float progress)
        {
            TrafficCar car = pool.Count > 0 ? pool.Pop() : CreateCar();
            car.HitStopSeconds = hitStopSeconds;
            car.Acceleration = acceleration;

            int spriteIndex = PickSpriteIndex(lane, progress);
            float speed = PickSpeed(lane, progress);

            car.gameObject.SetActive(true);
            car.Begin(lane, position, carSprites[spriteIndex], speed, sortingOrder);
            car.SpriteIndex = spriteIndex;
            lastSpriteIndex = spriteIndex;
            active.Add(car);
        }

        /// <summary>Random colour, but never the last one spawned or one already close by on the same lane.</summary>
        private int PickSpriteIndex(TrafficLane lane, float progress)
        {
            int count = carSprites.Length;
            if (count == 1) return 0;

            int forbidden = lastSpriteIndex >= 0 ? 1 << lastSpriteIndex : 0;
            for (int i = 0; i < active.Count; i++)
            {
                TrafficCar car = active[i];
                if (car.Lane == lane && Mathf.Abs(car.LaneProgress - progress) < colorAvoidDistance)
                    forbidden |= 1 << car.SpriteIndex;
            }

            candidateSprites.Clear();
            for (int i = 0; i < count; i++)
                if ((forbidden & (1 << i)) == 0) candidateSprites.Add(i);

            if (candidateSprites.Count > 0)
                return candidateSprites[Random.Range(0, candidateSprites.Count)];

            // Every colour is "taken" nearby: just avoid repeating the very last one.
            int pick = Random.Range(0, count);
            if (pick == lastSpriteIndex) pick = (pick + 1) % count;
            return pick;
        }

        /// <summary>Cars on the same lane get similar speeds, so they keep their spacing instead of bunching up.</summary>
        private float PickSpeed(TrafficLane lane, float progress)
        {
            TrafficCar nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < active.Count; i++)
            {
                TrafficCar car = active[i];
                if (car.Lane != lane) continue;
                float gap = Mathf.Abs(car.LaneProgress - progress);
                if (gap < best) { best = gap; nearest = car; }
            }

            if (nearest == null) return Random.Range(minSpeed, maxSpeed);
            return Mathf.Clamp(nearest.CruiseSpeed * Random.Range(0.92f, 1.08f), minSpeed, maxSpeed);
        }

        /// <summary>Builds a car from scratch, so no prefab is needed. Only runs when the pool is empty.</summary>
        private TrafficCar CreateCar()
        {
            var go = new GameObject("TrafficCar");
            go.transform.SetParent(transform);
            go.transform.localScale = carScale;
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<Rigidbody2D>();
            go.AddComponent<BoxCollider2D>();
            return go.AddComponent<TrafficCar>();
        }

        // ---------------------------------------------------------------- Car limit

        /// <summary>The car limit grows with the amount of lane near the player, never below maxCars.</summary>
        private int ComputeAllowedCars()
        {
            Vector2 playerPos = player.position;
            float range = DespawnDistance + aheadExtraDistance;
            float nearbyLength = 0f;

            for (int i = 0; i < TrafficLane.All.Count; i++)
            {
                TrafficLane lane = TrafficLane.All[i];
                float along = Mathf.Clamp(lane.Progress(playerPos), 0f, lane.Length);
                Vector2 closest = lane.Start + lane.Direction * along;
                if (Vector2.Distance(closest, playerPos) > range) continue;
                nearbyLength += Mathf.Min(lane.Length, range * 2f);   // only the part near the player can hold cars
            }

            int byDensity = Mathf.RoundToInt(nearbyLength / 100f * carsPer100Units);
            return Mathf.Max(maxCars, byDensity);
        }

        // ---------------------------------------------------------------- Despawning

        private void Cleanup()
        {
            Vector2 playerPos = player.position;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                TrafficCar car = active[i];
                Vector2 pos = car.transform.position;

                // Cars ahead of the player are allowed to live further out, matching where they spawn.
                float limit = DespawnDistance + (isMoving && IsAhead(pos, playerPos) ? aheadExtraDistance : 0f);

                bool tooFar = Vector2.Distance(pos, playerPos) > limit;
                bool finished = car.AtEnd && !IsOnScreen(pos, 0.1f); // waiting at a lane end, nobody watching

                if (tooFar || finished) Release(i);
            }
        }

        private void Release(int index)
        {
            TrafficCar car = active[index];
            active.RemoveAt(index);
            car.gameObject.SetActive(false);
            pool.Push(car);
        }

        // ---------------------------------------------------------------- Helpers

        /// <summary>Distance from the camera centre to the corner of the view.</summary>
        private float ViewRadius()
        {
            if (viewCamera == null || !viewCamera.orthographic) return 15f;
            float h = viewCamera.orthographicSize;
            float w = h * viewCamera.aspect;
            return Mathf.Sqrt(w * w + h * h);
        }

        /// <summary>True if the point is inside the camera view (margin is a fraction of the screen).</summary>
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
            Gizmos.color = Color.cyan;
            DrawCircle(player.position, SpawnMax + aheadExtraDistance);   // furthest spawn distance when ahead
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
