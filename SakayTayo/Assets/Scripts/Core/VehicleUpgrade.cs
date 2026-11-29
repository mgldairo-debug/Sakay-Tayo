using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SakayTayo.Vehicle
{
    public enum UpgradeAcquisition
    {
        /// <summary>Bought with pesos in the upgrade menu.</summary>
        Shop,
        /// <summary>Given by the story (Family Photo, Jepoy's Tune-Up). Free, never sold.</summary>
        StoryGift
    }

    /// <summary>
    /// One upgrade item. Pure data: the upgrade menu reads name/description/price/icon,
    /// UpgradeShop handles buying, and VehicleStatsRuntime turns "points" into stat changes
    /// using the UpgradeBalanceData asset. Create via Assets > Create > Sakay Tayo > Vehicle Upgrade.
    /// </summary>
    [CreateAssetMenu(fileName = "Upgrade_", menuName = "Sakay Tayo/Vehicle Upgrade", order = 1)]
    public class VehicleUpgrade : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Unique, never-changing ID. The Talaan save file stores this, so do not rename it after release.")]
        public string id = "upgrade_id";
        public string displayName = "New Upgrade";
        [TextArea] public string description;
        public Sprite icon;

        [Header("How the player gets it")]
        public UpgradeAcquisition acquisition = UpgradeAcquisition.Shop;
        [Tooltip("Price in whole pesos. Ignored for story gifts.")]
        [Min(0)] public int cost = 50;

        [Header("What it does")]
        public UpgradeStat category = UpgradeStat.Speed;
        [Tooltip("Points added to the category. What a point is worth is set in the UpgradeBalanceData asset.")]
        [Min(0)] public int points = 1;

        [Tooltip("Optional special effects that are not point-based (rarely needed).")]
        [FormerlySerializedAs("modifiers")]
        [SerializeField] private StatModifier[] extraModifiers = new StatModifier[0];

        public bool IsForSale => acquisition == UpgradeAcquisition.Shop;
        public int Price => acquisition == UpgradeAcquisition.StoryGift ? 0 : cost;
        public IReadOnlyList<StatModifier> Modifiers => extraModifiers;

        /// <summary>Adds this upgrade's stat changes to the list (points first, then any extras).</summary>
        public void AppendModifiers(UpgradeBalanceData balance, List<StatModifier> output)
        {
            if (output == null) return;

            if (balance != null)
                balance.AppendModifiers(category, points, output);

            for (int i = 0; i < extraModifiers.Length; i++)
                output.Add(extraModifiers[i]);
        }

        /// <summary>For tools/tests that build upgrades in code.</summary>
        public void SetModifiers(StatModifier[] newModifiers)
        {
            extraModifiers = newModifiers ?? new StatModifier[0];
        }

        /// <summary>For the editor asset builder.</summary>
        public void Configure(string newId, string newName, string newDescription,
            UpgradeStat newCategory, int newPoints, UpgradeAcquisition newAcquisition, int newCost)
        {
            id = newId;
            displayName = newName;
            description = newDescription;
            category = newCategory;
            points = newPoints;
            acquisition = newAcquisition;
            cost = newCost;
        }

        private void OnValidate()
        {
            if (id != null) id = id.Trim();
            if (points < 0) points = 0;
            if (cost < 0) cost = 0;
        }
    }
}