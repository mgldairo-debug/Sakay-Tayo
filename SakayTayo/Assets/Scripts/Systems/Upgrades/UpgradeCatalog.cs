using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// The list of every upgrade that exists in the game, with lookup by ID.
    /// The shop menu lists from it, and the Talaan save loader uses it to turn saved ID strings
    /// back into real upgrades (anything not in the catalog is rejected as invalid).
    /// Create via Assets > Create > Sakay Tayo > Upgrade Catalog.
    /// </summary>
    [CreateAssetMenu(fileName = "UpgradeCatalog", menuName = "Sakay Tayo/Upgrade Catalog", order = 3)]
    public class UpgradeCatalog : ScriptableObject
    {
        [SerializeField] private List<VehicleUpgrade> upgrades = new List<VehicleUpgrade>();

        private Dictionary<string, VehicleUpgrade> lookup;

        public IReadOnlyList<VehicleUpgrade> All => upgrades;

        public bool TryGet(string id, out VehicleUpgrade upgrade)
        {
            upgrade = null;
            if (string.IsNullOrEmpty(id)) return false;

            if (lookup == null) BuildLookup();
            return lookup.TryGetValue(id, out upgrade);
        }

        /// <summary>Total points available in a category if the player owned everything (menu shows "7/12").</summary>
        public int TotalPoints(UpgradeStat category)
        {
            int total = 0;
            for (int i = 0; i < upgrades.Count; i++)
                if (upgrades[i] != null && upgrades[i].category == category) total += upgrades[i].points;
            return total;
        }

        /// <summary>For the editor asset builder.</summary>
        public void SetUpgrades(IEnumerable<VehicleUpgrade> newUpgrades)
        {
            upgrades = new List<VehicleUpgrade>(newUpgrades);
            lookup = null;
        }

        private void OnEnable()
        {
            lookup = null;
        }

        private void OnValidate()
        {
            lookup = null;
            BuildLookup(); // logs duplicate / empty IDs in the Console while editing
        }

        private void BuildLookup()
        {
            lookup = new Dictionary<string, VehicleUpgrade>();
            for (int i = 0; i < upgrades.Count; i++)
            {
                VehicleUpgrade u = upgrades[i];
                if (u == null) continue;

                if (string.IsNullOrEmpty(u.id))
                {
                    Debug.LogWarning($"{name}: upgrade '{u.name}' has an empty ID and cannot be saved or loaded.", this);
                    continue;
                }

                if (lookup.ContainsKey(u.id))
                {
                    Debug.LogWarning($"{name}: duplicate upgrade ID '{u.id}' ('{u.name}'). IDs must be unique.", this);
                    continue;
                }

                lookup.Add(u.id, u);
            }
        }
    }
}
