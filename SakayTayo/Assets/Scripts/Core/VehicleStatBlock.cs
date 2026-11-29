using System;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Every number that describes how a vehicle drives or what it can carry.
    /// Upgrades, damage, flooded roads, etc. all target these stats through StatModifier.
    /// Units: 1 world unit ~ 1 metre. Speeds are units/second.
    /// </summary>
    public enum VehicleStatType
    {
        // Engine
        MaxSpeed,
        Acceleration,
        BrakingForce,
        ReverseMaxSpeed,
        ReverseAcceleration,
        CoastDeceleration,

        // Handling
        SteeringRate,
        SteeringResponse,
        FullSteerSpeed,
        LateralGrip,
        HighSpeedGripLoss,

        // Resources / gameplay hooks (consumed by Raven's stat systems, not by driving)
        FuelTankCapacity,
        FuelPerUnitDistance,
        MaxCondition,
        PassengerCapacity
    }

    public enum ModifierOp
    {
        /// <summary>value is added to the base stat (e.g. +2 acceleration).</summary>
        Additive,
        /// <summary>value is a fraction, summed with other PercentAdd, then applied once (0.15 = +15%, -0.4 = -40%).</summary>
        PercentAdd,
        /// <summary>value multiplies the final result (0.5 = half). Applied last.</summary>
        Multiplicative
    }

    [Serializable]
    public struct StatModifier
    {
        public VehicleStatType stat;
        public ModifierOp op;
        public float value;

        public StatModifier(VehicleStatType stat, ModifierOp op, float value)
        {
            this.stat = stat;
            this.op = op;
            this.value = value;
        }
    }

    [Serializable]
    public struct VehicleStatBlock
    {
        [Header("Engine (units/sec, units/sec^2)")]
        [Tooltip("Top forward speed.")]
        public float maxSpeed;
        [Tooltip("Forward acceleration at full throttle.")]
        public float acceleration;
        [Tooltip("Deceleration while braking and still rolling forward.")]
        public float brakingForce;
        [Tooltip("Top reverse speed.")]
        public float reverseMaxSpeed;
        [Tooltip("Reverse acceleration.")]
        public float reverseAcceleration;
        [Tooltip("Deceleration when no pedal is pressed (engine braking / rolling resistance).")]
        public float coastDeceleration;

        [Header("Handling")]
        [Tooltip("Max turn rate in degrees/sec before speed scaling.")]
        public float steeringRate;
        [Tooltip("How fast the handlebar moves toward the input (full lock in 1/value seconds).")]
        public float steeringResponse;
        [Tooltip("Speed at which steering reaches full authority. Below it the trike turns less, so it cannot spin on the spot.")]
        public float fullSteerSpeed;
        [Tooltip("How quickly sideways sliding is killed. High = on rails, low = drifty.")]
        public float lateralGrip;
        [Tooltip("0-1. Fraction of grip lost at top speed with full steering lock (gives light, readable slides).")]
        [Range(0f, 1f)] public float highSpeedGripLoss;

        [Header("Resources (read by other systems)")]
        public float fuelTankCapacity;
        [Tooltip("Fuel burned per world unit driven. LOWER is better.")]
        public float fuelPerUnitDistance;
        public float maxCondition;
        public int passengerCapacity;

        /// <summary>Sensible starting values for a rusty barangay tricycle.</summary>
        public static VehicleStatBlock Default => new VehicleStatBlock
        {
            maxSpeed = 9f,
            acceleration = 5f,
            brakingForce = 12f,
            reverseMaxSpeed = 3f,
            reverseAcceleration = 3f,
            coastDeceleration = 2.5f,

            steeringRate = 120f,
            steeringResponse = 4f,
            fullSteerSpeed = 2f,
            lateralGrip = 9f,
            highSpeedGripLoss = 0.35f,

            fuelTankCapacity = 6f,
            fuelPerUnitDistance = 0.01f,
            maxCondition = 100f,
            passengerCapacity = 3
        };

        public float Get(VehicleStatType type)
        {
            switch (type)
            {
                case VehicleStatType.MaxSpeed: return maxSpeed;
                case VehicleStatType.Acceleration: return acceleration;
                case VehicleStatType.BrakingForce: return brakingForce;
                case VehicleStatType.ReverseMaxSpeed: return reverseMaxSpeed;
                case VehicleStatType.ReverseAcceleration: return reverseAcceleration;
                case VehicleStatType.CoastDeceleration: return coastDeceleration;
                case VehicleStatType.SteeringRate: return steeringRate;
                case VehicleStatType.SteeringResponse: return steeringResponse;
                case VehicleStatType.FullSteerSpeed: return fullSteerSpeed;
                case VehicleStatType.LateralGrip: return lateralGrip;
                case VehicleStatType.HighSpeedGripLoss: return highSpeedGripLoss;
                case VehicleStatType.FuelTankCapacity: return fuelTankCapacity;
                case VehicleStatType.FuelPerUnitDistance: return fuelPerUnitDistance;
                case VehicleStatType.MaxCondition: return maxCondition;
                case VehicleStatType.PassengerCapacity: return passengerCapacity;
                default: return 0f;
            }
        }

        public void Set(VehicleStatType type, float value)
        {
            switch (type)
            {
                case VehicleStatType.MaxSpeed: maxSpeed = value; break;
                case VehicleStatType.Acceleration: acceleration = value; break;
                case VehicleStatType.BrakingForce: brakingForce = value; break;
                case VehicleStatType.ReverseMaxSpeed: reverseMaxSpeed = value; break;
                case VehicleStatType.ReverseAcceleration: reverseAcceleration = value; break;
                case VehicleStatType.CoastDeceleration: coastDeceleration = value; break;
                case VehicleStatType.SteeringRate: steeringRate = value; break;
                case VehicleStatType.SteeringResponse: steeringResponse = value; break;
                case VehicleStatType.FullSteerSpeed: fullSteerSpeed = value; break;
                case VehicleStatType.LateralGrip: lateralGrip = value; break;
                case VehicleStatType.HighSpeedGripLoss: highSpeedGripLoss = value; break;
                case VehicleStatType.FuelTankCapacity: fuelTankCapacity = value; break;
                case VehicleStatType.FuelPerUnitDistance: fuelPerUnitDistance = value; break;
                case VehicleStatType.MaxCondition: maxCondition = value; break;
                case VehicleStatType.PassengerCapacity: passengerCapacity = Mathf.RoundToInt(value); break;
            }
        }

        /// <summary>Clamps every stat into a safe range so bad upgrades/data can never break the physics.</summary>
        public void Sanitize()
        {
            maxSpeed = Mathf.Max(0.1f, maxSpeed);
            acceleration = Mathf.Max(0f, acceleration);
            brakingForce = Mathf.Max(0f, brakingForce);
            reverseMaxSpeed = Mathf.Max(0f, reverseMaxSpeed);
            reverseAcceleration = Mathf.Max(0f, reverseAcceleration);
            coastDeceleration = Mathf.Max(0f, coastDeceleration);

            steeringRate = Mathf.Max(0f, steeringRate);
            steeringResponse = Mathf.Max(0.1f, steeringResponse);
            fullSteerSpeed = Mathf.Max(0.1f, fullSteerSpeed);
            lateralGrip = Mathf.Max(0.1f, lateralGrip);
            highSpeedGripLoss = Mathf.Clamp01(highSpeedGripLoss);

            fuelTankCapacity = Mathf.Max(0f, fuelTankCapacity);
            fuelPerUnitDistance = Mathf.Max(0f, fuelPerUnitDistance);
            maxCondition = Mathf.Max(1f, maxCondition);
            passengerCapacity = Mathf.Max(1, passengerCapacity);
        }
    }
}
