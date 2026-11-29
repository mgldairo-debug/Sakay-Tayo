using System;
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>The three player-facing stats shown in the upgrade menu.</summary>
    public enum UpgradeStat
    {
        Speed,
        Handling,
        Brakes
    }

    /// <summary>What ONE point of a player-facing stat does to one real vehicle stat.</summary>
    [Serializable]
    public struct PerPointEffect
    {
        public VehicleStatType stat;
        [Tooltip("Fraction added to the stat for every upgrade point. 0.04 = +4% per point.")]
        public float percentPerPoint;

        public PerPointEffect(VehicleStatType stat, float percentPerPoint)
        {
            this.stat = stat;
            this.percentPerPoint = percentPerPoint;
        }
    }

    /// <summary>
    /// The single place where "points" become real stat changes. An upgrade only says
    /// "+5 Handling"; this asset decides what 1 Handling point is worth.
    /// Tuning the feel of every upgrade = editing this one asset (live, in Play Mode).
    /// Create via Assets > Create > Sakay Tayo > Upgrade Balance.
    /// </summary>
    [CreateAssetMenu(fileName = "UpgradeBalance", menuName = "Sakay Tayo/Upgrade Balance", order = 2)]
    public class UpgradeBalanceData : ScriptableObject
    {
        [Header("Speed: what ONE Speed point adds")]
        [SerializeField] private PerPointEffect[] speed =
        {
            new PerPointEffect(VehicleStatType.MaxSpeed, 0.04f),
            new PerPointEffect(VehicleStatType.Acceleration, 0.05f)
        };

        [Header("Handling: what ONE Handling point adds")]
        [SerializeField] private PerPointEffect[] handling =
        {
            new PerPointEffect(VehicleStatType.LateralGrip, 0.08f),
            new PerPointEffect(VehicleStatType.SteeringRate, 0.04f)
        };

        [Header("Brakes: what ONE Brakes point adds")]
        [SerializeField] private PerPointEffect[] brakes =
        {
            new PerPointEffect(VehicleStatType.BrakingForce, 0.06f)
        };

        public PerPointEffect[] GetEffects(UpgradeStat category)
        {
            switch (category)
            {
                case UpgradeStat.Speed: return speed ?? new PerPointEffect[0];
                case UpgradeStat.Handling: return handling ?? new PerPointEffect[0];
                case UpgradeStat.Brakes: return brakes ?? new PerPointEffect[0];
                default: return new PerPointEffect[0];
            }
        }

        /// <summary>Adds the modifiers for "points" points of "category" to the output list.</summary>
        public void AppendModifiers(UpgradeStat category, int points, List<StatModifier> output)
        {
            if (points == 0 || output == null) return;

            PerPointEffect[] effects = GetEffects(category);
            for (int i = 0; i < effects.Length; i++)
            {
                output.Add(new StatModifier(effects[i].stat, ModifierOp.PercentAdd,
                    effects[i].percentPerPoint * points));
            }
        }
    }
}
