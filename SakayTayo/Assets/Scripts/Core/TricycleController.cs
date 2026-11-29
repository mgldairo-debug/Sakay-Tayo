using System;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Top-down, GTA-1 style arcade driving for the tricycle.
    ///
    /// The sprite must face UP (+Y) at rotation 0. Velocity is split into a forward part and a
    /// sideways part every physics step: forward is driven by throttle/brake/coasting, sideways is
    /// bled off by grip. That gives easy, readable driving with a light slide at speed.
    ///
    /// All tuning comes from VehicleStatsRuntime.Current, so upgrades, damage and road surfaces
    /// change the handling without touching this script.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D), typeof(TricycleInput), typeof(VehicleStatsRuntime))]
    public class TricycleController : MonoBehaviour
    {
        [Header("Feel constants (not upgradeable)")]
        [Tooltip("Below this forward speed, holding Brake switches from braking to reversing.")]
        [SerializeField] private float reverseEngageSpeed = 0.25f;
        [Tooltip("Sideways speed above which the trike counts as drifting (for tyre marks / SFX later).")]
        [SerializeField] private float driftThreshold = 1.5f;
        [Tooltip("Minimum collision speed that raises the OnImpact event.")]
        [SerializeField] private float impactEventThreshold = 2f;
        [Tooltip("Multiplier from units/sec to the km/h number shown in the HUD.")]
        [SerializeField] private float speedDisplayScale = 3.6f;

        [Header("World scale")]
        [Tooltip("1 = the original map. If the world is drawn N times bigger, set N here. " +
                 "Speeds, accelerations and thresholds are multiplied by it, so the tricycle feels the same on any map. " +
                 "Stats on the assets stay in 'design units' and are never edited.")]
        [SerializeField, Min(0.01f)] private float worldScale = 2.5f;

        private Rigidbody2D rb;
        private TricycleInput input;
        private VehicleStatsRuntime stats;

        private float steerSmoothed;
        private float engineMultiplier = 1f;

        // ---------------------------------------------------------------- Public read-outs

        public float Speed { get; private set; }
        public float ForwardSpeed { get; private set; }
        public float LateralSpeed { get; private set; }
        public float SteerAngleNormalized => steerSmoothed;
        public float SpeedKmh => Speed / worldScale * speedDisplayScale;   // same km/h on every map
        public float WorldScale => worldScale;
        public bool IsBraking { get; private set; }
        public bool IsReversing { get; private set; }
        public bool IsDrifting { get; private set; }
        public Vector2 Velocity => ReadVelocity();
        public VehicleStatsRuntime Stats => stats;
        public TricycleInput DriveInput => input;

        /// <summary>0..1 of the current max speed.</summary>
        public float Speed01 => Mathf.Clamp01(Speed / Mathf.Max(0.01f, stats.Current.maxSpeed * worldScale));

        /// <summary>
        /// 0..1 power scale. The fuel system sets this to 0 when the tank is empty
        /// (the trike then just coasts to a stop).
        /// </summary>
        public float EngineMultiplier
        {
            get => engineMultiplier;
            set => engineMultiplier = Mathf.Clamp01(value);
        }

        // ---------------------------------------------------------------- Events for other systems

        /// <summary>Distance covered this physics step, in DESIGN units (world distance / worldScale), so fuel and fares do not change with map size.</summary>
        public event Action<float> OnDistanceDriven;

        /// <summary>Collision speed. Vehicle condition / damage and camera shake hook in here.</summary>
        public event Action<float> OnImpact;
        public event Action OnCollisionEntered;

        // ---------------------------------------------------------------- Unity

        private void Reset()
        {
            ConfigureRigidbody();
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            input = GetComponent<TricycleInput>();
            stats = GetComponent<VehicleStatsRuntime>();
            ConfigureRigidbody();
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            VehicleStatBlock s = ScaledStats();

            // Heading vectors from the physics rotation (sprite faces +Y at 0 degrees).
            float rad = rb.rotation * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad));
            Vector2 right = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

            Vector2 velocity = ReadVelocity();
            float fwd = Vector2.Dot(velocity, forward);
            float lat = Vector2.Dot(velocity, right);

            fwd = UpdateForwardSpeed(fwd, s, dt);
            lat = UpdateSidewaysSpeed(fwd, lat, s, dt);
            UpdateSteering(fwd, s, dt);

            WriteVelocity(forward * fwd + right * lat);

            ForwardSpeed = fwd;
            LateralSpeed = lat;
            Speed = Mathf.Sqrt(fwd * fwd + lat * lat);
            IsReversing = fwd < -0.1f;
            IsDrifting = Mathf.Abs(lat) > driftThreshold * worldScale;

            float distance = Speed * dt / worldScale;
            if (distance > 0.0001f) OnDistanceDriven?.Invoke(distance);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            OnCollisionEntered?.Invoke();

            float impact = collision.relativeVelocity.magnitude;
            if (impact >= impactEventThreshold * worldScale)
                OnImpact?.Invoke(impact / worldScale);
        }

        // ---------------------------------------------------------------- Driving model

        /// <summary>
        /// The current stats converted to this map's world units. Only quantities measured in distance are
        /// scaled; rates (turn degrees/sec, grip, response) feel the same on any map and are left alone.
        /// </summary>
        private VehicleStatBlock ScaledStats()
        {
            VehicleStatBlock s = stats.Current;
            float k = worldScale;
            s.maxSpeed *= k;
            s.acceleration *= k;
            s.brakingForce *= k;
            s.reverseMaxSpeed *= k;
            s.reverseAcceleration *= k;
            s.coastDeceleration *= k;
            s.fullSteerSpeed *= k;
            return s;
        }

        private float UpdateForwardSpeed(float fwd, VehicleStatBlock s, float dt)
        {
            float throttle = input.Throttle * engineMultiplier;
            float brake = input.Brake;

            bool wantsForward = throttle > 0.01f;
            bool wantsBrake = brake > 0.01f;
            if (wantsForward && wantsBrake) wantsForward = false; // brake wins

            IsBraking = false;

            if (wantsForward)
            {
                if (fwd < 0f)
                {
                    // Rolling backwards: use the brakes to stop first, then drive forward.
                    fwd = Mathf.Min(0f, fwd + s.brakingForce * dt);
                    IsBraking = true;
                }
                else
                {
                    // Full push at low speed, tapering to zero at top speed.
                    float headroom = Mathf.Clamp01(1.2f * (1f - fwd / s.maxSpeed));
                    fwd += s.acceleration * throttle * headroom * dt;
                }
            }
            else if (wantsBrake)
            {
                if (fwd > reverseEngageSpeed * worldScale)
                {
                    fwd = Mathf.Max(0f, fwd - s.brakingForce * brake * dt);
                    IsBraking = true;
                }
                else
                {
                    fwd = Mathf.Max(-s.reverseMaxSpeed, fwd - s.reverseAcceleration * brake * dt);
                }
            }
            else
            {
                fwd = Mathf.MoveTowards(fwd, 0f, s.coastDeceleration * dt);
            }

            // If stats drop below the current speed (damage, flooded road), ease down to the new cap.
            if (fwd > s.maxSpeed)
                fwd = Mathf.MoveTowards(fwd, s.maxSpeed, Mathf.Max(s.coastDeceleration, 1f) * 2f * dt);
            else if (fwd < -s.reverseMaxSpeed)
                fwd = Mathf.MoveTowards(fwd, -s.reverseMaxSpeed, Mathf.Max(s.coastDeceleration, 1f) * 2f * dt);

            return fwd;
        }

        private float UpdateSidewaysSpeed(float fwd, float lat, VehicleStatBlock s, float dt)
        {
            float speed01 = Mathf.Clamp01(Mathf.Abs(fwd) / s.maxSpeed);
            float gripScale = 1f - s.highSpeedGripLoss * speed01 * Mathf.Abs(steerSmoothed);
            float grip = s.lateralGrip * gripScale;

            // Exponential decay is frame-rate independent and can never overshoot.
            return lat * Mathf.Exp(-grip * dt);
        }

        private void UpdateSteering(float fwd, VehicleStatBlock s, float dt)
        {
            // Handlebar moves toward the input; returns to centre a bit faster than it turns in.
            float target = input.Steer;
            float response = s.steeringResponse * (Mathf.Abs(target) < Mathf.Abs(steerSmoothed) ? 1.5f : 1f);
            steerSmoothed = Mathf.MoveTowards(steerSmoothed, target, response * dt);

            float speed01 = Mathf.Clamp01(Mathf.Abs(fwd) / s.maxSpeed);
            float speedFactor = stats.SteeringBySpeed.Evaluate(speed01);
            float authority = Mathf.Clamp01(Mathf.Abs(fwd) / s.fullSteerSpeed); // no spinning on the spot
            float direction = fwd >= 0f ? 1f : -1f;                             // steering flips in reverse

            // Positive Z rotation is counter-clockwise, so steering right (+) needs a negative value.
            rb.angularVelocity = -steerSmoothed * s.steeringRate * speedFactor * authority * direction;
        }

        // ---------------------------------------------------------------- Public helpers

        /// <summary>Stops the vehicle instantly (e.g. snapping to a drop-off point).</summary>
        public void HardStop()
        {
            WriteVelocity(Vector2.zero);
            rb.angularVelocity = 0f;
            steerSmoothed = 0f;
            Speed = ForwardSpeed = LateralSpeed = 0f;
        }

        /// <summary>Moves the vehicle (respawn, chapter start) and clears all motion.</summary>
        public void Teleport(Vector2 position, float rotationDegrees)
        {
            HardStop();
            rb.position = position;
            rb.rotation = rotationDegrees;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, rotationDegrees));
        }

        // ---------------------------------------------------------------- Unity 6 / older API bridge

        private void ConfigureRigidbody()
        {
            Rigidbody2D body = GetComponent<Rigidbody2D>();
            if (body == null) return;

            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = 0f;
            body.freezeRotation = false;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.sleepMode = RigidbodySleepMode2D.NeverSleep;
#if UNITY_6000_0_OR_NEWER
            body.linearDamping = 0f;
            body.angularDamping = 0f;
#else
            body.drag = 0f;
            body.angularDrag = 0f;
#endif
        }

        private Vector2 ReadVelocity()
        {
            if (rb == null) return Vector2.zero;
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        private void WriteVelocity(Vector2 value)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = value;
#else
            rb.velocity = value;
#endif
        }
    }
}