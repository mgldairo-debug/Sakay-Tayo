using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Traffic
{
    /// <summary>
    /// One ambient car. It slides along its lane at a steady speed, stops behind anything in front of it,
    /// waits at the end of its lane, and when the tricycle bumps it, it stops for a few seconds and then
    /// speeds up slowly again. Created and recycled by TrafficSpawner (not placed by hand).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
    public class TrafficCar : MonoBehaviour
    {
        // Tuning (set by the spawner)
        public float HitStopSeconds { get; set; } = 3f;
        public float Acceleration { get; set; } = 1.5f;   // slow, so the restart after a bump looks gentle
        public float Braking { get; set; } = 12f;

        private Rigidbody2D body;
        private BoxCollider2D box;
        private SpriteRenderer sprite;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[4];
        private ContactFilter2D filter;

        private TrafficLane lane;
        private float cruiseSpeed;
        private float currentSpeed;
        private float holdTimer;      // > 0 while stopped after being hit
        private float frontDistance;  // from the car's pivot to just past its nose

        /// <summary>True once the car has reached the end of its lane and is waiting there.</summary>
        public bool AtEnd { get; private set; }

        // Read by the spawner to keep spacing, speeds and colours varied.
        public TrafficLane Lane => lane;
        public float CruiseSpeed => cruiseSpeed;
        public float LaneProgress => lane.Progress(transform.position);
        public int SpriteIndex { get; set; }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            box = GetComponent<BoxCollider2D>();
            sprite = GetComponent<SpriteRenderer>();

            body.bodyType = RigidbodyType2D.Kinematic;   // moved by code, but still blocks the tricycle
            body.gravityScale = 0f;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;

            filter = new ContactFilter2D();
            filter.useTriggers = false;                  // puddles/zones must not count as obstacles
        }

        /// <summary>Called each time the car is (re)used from the pool.</summary>
        public void Begin(TrafficLane newLane, Vector2 position, Sprite carSprite, float speed, int sortingOrder)
        {
            lane = newLane;
            cruiseSpeed = speed;
            currentSpeed = speed;
            holdTimer = 0f;
            AtEnd = false;

            sprite.sprite = carSprite;
            sprite.sortingOrder = sortingOrder;

            // Fit the collider to the sprite, slightly smaller so near-misses do not count as hits.
            box.offset = carSprite.bounds.center;
            box.size = carSprite.bounds.size * 0.9f;
            frontDistance = (box.offset.y + box.size.y * 0.5f) * transform.lossyScale.y + 0.05f;

            // The sprites face up, so rotating "up" onto the lane direction makes the car face its way.
            float angle = Mathf.Atan2(lane.Direction.y, lane.Direction.x) * Mathf.Rad2Deg - 90f;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
            body.position = position;
            body.rotation = angle;
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector2 forward = lane.Direction;

            AtEnd = lane.Progress(body.position) >= lane.Length;

            if (holdTimer > 0f)
            {
                // Stopped after a hit: stay put, then fall through to the slow restart.
                holdTimer -= dt;
                currentSpeed = 0f;
                return;
            }

            float desired = (AtEnd || ObstacleAhead(forward)) ? 0f : cruiseSpeed;
            float rate = desired > currentSpeed ? Acceleration : Braking;
            currentSpeed = Mathf.MoveTowards(currentSpeed, desired, rate * dt);

            body.MovePosition(body.position + forward * (currentSpeed * dt));
        }

        /// <summary>Looks a short distance ahead (further when going faster) for a car, the tricycle or a wall.</summary>
        private bool ObstacleAhead(Vector2 forward)
        {
            float lookAhead = 1.8f + currentSpeed * 0.6f;   // comfortable following distance
            Vector2 origin = body.position + forward * frontDistance;
            int count = Physics2D.Raycast(origin, forward, filter, hits, lookAhead);
            return count > 0;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            // Only the player's tricycle makes a car stop and wait; everything else is handled by the look-ahead.
            if (collision.collider.GetComponentInParent<TricycleController>() == null) return;
            holdTimer = HitStopSeconds;
            currentSpeed = 0f;
        }
    }
}