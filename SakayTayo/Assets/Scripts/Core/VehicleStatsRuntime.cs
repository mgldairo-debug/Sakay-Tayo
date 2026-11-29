using System;
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// The live stats of one vehicle: base data + owned upgrades + temporary modifiers.
    /// Everything that drives the vehicle reads <see cref="Current"/>; everything that changes
    /// the vehicle (shop, damage, flooded road, buffs) goes through the methods here.
    ///
    /// Final value per stat = (base + sum(Additive)) * (1 + sum(PercentAdd)) * product(Multiplicative)
    ///
    /// Owned upgrades are NOT cached as modifiers. Every recalculation rebuilds the list from the
    /// owned upgrades + the UpgradeBalanceData asset, so editing the balance asset changes
    /// everything immediately and there is no stale data to get out of sync.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleStatsRuntime : MonoBehaviour
    {
        private static readonly VehicleStatType[] AllTypes =
            (VehicleStatType[])Enum.GetValues(typeof(VehicleStatType));

        private struct TemporaryModifier
        {
            public object source;
            public StatModifier modifier;
        }

        [SerializeField] private VehicleStatsData baseData;
        [Tooltip("What one upgrade point is worth. Required for point-based upgrades to have any effect.")]
        [SerializeField] private UpgradeBalanceData balance;
        [Tooltip("Upgrades the vehicle already owns when the scene starts (use for testing).")]
        [SerializeField] private List<VehicleUpgrade> startingUpgrades = new List<VehicleUpgrade>();
        [Tooltip("Recalculate every frame so editing the base data or balance asset in Play Mode takes effect immediately. Turn off for release.")]
        [SerializeField] private bool liveTuning = true;

        private readonly List<VehicleUpgrade> ownedUpgrades = new List<VehicleUpgrade>();
        private readonly List<TemporaryModifier> temporaryModifiers = new List<TemporaryModifier>();
        private readonly List<StatModifier> modifierBuffer = new List<StatModifier>(); // reused: no garbage per frame
        private VehicleStatBlock current;
        private bool initialised;

        /// <summary>Raised whenever the final stats change (upgrade bought, zone entered, ...).</summary>
        public event Action<VehicleStatBlock> StatsChanged;

        public VehicleStatsData BaseData => baseData;
        public UpgradeBalanceData Balance => balance;
        public IReadOnlyList<VehicleUpgrade> OwnedUpgrades => ownedUpgrades;

        public VehicleStatBlock Current
        {
            get
            {
                EnsureInitialised();
                return current;
            }
        }

        /// <summary>Steering-vs-speed curve of the base data (falls back to a sensible default).</summary>
        public AnimationCurve SteeringBySpeed =>
            baseData != null && baseData.steeringBySpeed != null && baseData.steeringBySpeed.length > 0
                ? baseData.steeringBySpeed
                : fallbackCurve ?? (fallbackCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.55f));
        private AnimationCurve fallbackCurve;

        private void Awake()
        {
            EnsureInitialised();
        }

        private void Update()
        {
            if (liveTuning) Recalculate(false);
        }

        private void EnsureInitialised()
        {
            if (initialised) return;
            initialised = true;

            if (baseData == null)
                Debug.LogWarning($"{name}: VehicleStatsRuntime has no base data assigned. Using default stats.", this);
            if (balance == null)
                Debug.LogWarning($"{name}: VehicleStatsRuntime has no UpgradeBalanceData assigned. Point-based upgrades will have no effect.", this);

            for (int i = 0; i < startingUpgrades.Count; i++)
                AddUpgradeInternal(startingUpgrades[i]);

            Recalculate(false);
        }

        // ---------------------------------------------------------------- Base data / balance

        public void SetBaseData(VehicleStatsData data)
        {
            baseData = data;
            if (Application.isPlaying) Recalculate(true);
        }

        public void SetBalance(UpgradeBalanceData data)
        {
            balance = data;
            if (Application.isPlaying) Recalculate(true);
        }

        // ---------------------------------------------------------------- Upgrades (permanent, saved)

        public bool HasUpgrade(string upgradeId)
        {
            for (int i = 0; i < ownedUpgrades.Count; i++)
                if (ownedUpgrades[i].id == upgradeId) return true;
            return false;
        }

        /// <summary>Total points the vehicle owns in a category (for the "Speed 7/12" menu display).</summary>
        public int GetPoints(UpgradeStat category)
        {
            int total = 0;
            for (int i = 0; i < ownedUpgrades.Count; i++)
                if (ownedUpgrades[i].category == category) total += ownedUpgrades[i].points;
            return total;
        }

        /// <summary>Returns false if null or already owned.</summary>
        public bool AddUpgrade(VehicleUpgrade upgrade)
        {
            EnsureInitialised();
            if (!AddUpgradeInternal(upgrade)) return false;
            Recalculate(true);
            return true;
        }

        public bool RemoveUpgrade(VehicleUpgrade upgrade)
        {
            EnsureInitialised();
            if (upgrade == null || !ownedUpgrades.Remove(upgrade)) return false;
            Recalculate(true);
            return true;
        }

        /// <summary>Replaces all owned upgrades. Use when loading the Talaan save.</summary>
        public void LoadUpgrades(IEnumerable<VehicleUpgrade> upgrades)
        {
            EnsureInitialised();
            ownedUpgrades.Clear();

            if (upgrades != null)
                foreach (VehicleUpgrade u in upgrades) AddUpgradeInternal(u);

            Recalculate(true);
        }

        /// <summary>IDs of owned upgrades, ready to write into the Talaan JSON.</summary>
        public List<string> GetOwnedUpgradeIds()
        {
            var ids = new List<string>(ownedUpgrades.Count);
            for (int i = 0; i < ownedUpgrades.Count; i++) ids.Add(ownedUpgrades[i].id);
            return ids;
        }

        private bool AddUpgradeInternal(VehicleUpgrade upgrade)
        {
            if (upgrade == null || HasUpgrade(upgrade.id)) return false;
            ownedUpgrades.Add(upgrade);
            return true;
        }

        // ---------------------------------------------------------------- Temporary modifiers (not saved)

        /// <summary>
        /// Applies a set of modifiers owned by <paramref name="source"/> (any object: a zone, a damage
        /// component, a buff). Replaces whatever that source applied before.
        /// </summary>
        public void SetModifiers(object source, IList<StatModifier> modifiers)
        {
            if (source == null) return;
            EnsureInitialised();
            temporaryModifiers.RemoveAll(m => ReferenceEquals(m.source, source));
            if (modifiers != null)
                for (int i = 0; i < modifiers.Count; i++)
                    temporaryModifiers.Add(new TemporaryModifier { source = source, modifier = modifiers[i] });
            Recalculate(true);
        }

        public void ClearModifiers(object source)
        {
            if (source == null) return;
            EnsureInitialised();
            if (temporaryModifiers.RemoveAll(m => ReferenceEquals(m.source, source)) > 0)
                Recalculate(true);
        }

        // ---------------------------------------------------------------- Calculation

        public void Recalculate(bool notify = true)
        {
            // 1) Gather every modifier that applies right now into one flat list.
            modifierBuffer.Clear();
            for (int i = 0; i < ownedUpgrades.Count; i++)
                ownedUpgrades[i].AppendModifiers(balance, modifierBuffer);
            for (int i = 0; i < temporaryModifiers.Count; i++)
                modifierBuffer.Add(temporaryModifiers[i].modifier);

            // 2) Apply them to the base stats, one stat at a time.
            VehicleStatBlock result = baseData != null ? baseData.stats : VehicleStatBlock.Default;

            for (int t = 0; t < AllTypes.Length; t++)
            {
                VehicleStatType type = AllTypes[t];
                float add = 0f;
                float percent = 0f;
                float multiply = 1f;

                for (int i = 0; i < modifierBuffer.Count; i++)
                {
                    StatModifier m = modifierBuffer[i];
                    if (m.stat != type) continue;

                    switch (m.op)
                    {
                        case ModifierOp.Additive: add += m.value; break;
                        case ModifierOp.PercentAdd: percent += m.value; break;
                        case ModifierOp.Multiplicative: multiply *= m.value; break;
                    }
                }

                float value = (result.Get(type) + add) * Mathf.Max(0f, 1f + percent) * multiply;
                result.Set(type, value);
            }

            result.Sanitize();
            current = result;

            if (notify) StatsChanged?.Invoke(current);
        }
    }
}