using System;
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    public enum PurchaseResult
    {
        Success,
        /// <summary>Null, or not an upgrade from this game's catalog.</summary>
        NotAvailable,
        /// <summary>Story gifts cannot be bought.</summary>
        NotForSale,
        AlreadyOwned,
        NotEnoughMoney,
        /// <summary>No wallet connected to the shop yet.</summary>
        NoWallet
    }

    /// <summary>
    /// The only door through which upgrades are acquired. Mary's upgrade menu calls TryPurchase,
    /// Miguel's story events call GrantStoryUpgrade, and Bryan's save system calls ExportSave/ImportSave.
    /// Keeping every route here means every rule (price check, no duplicates, purchase log) lives in one place.
    /// </summary>
    [DisallowMultipleComponent]
    public class UpgradeShop : MonoBehaviour
    {
        [SerializeField] private VehicleStatsRuntime vehicle;
        [SerializeField] private UpgradeCatalog catalog;
        [Tooltip("Any component that implements IWallet (Raven's money system, or DebugWallet for testing).")]
        [SerializeField] private MonoBehaviour walletSource;

        private IWallet wallet;
        private readonly List<PurchaseRecord> purchaseLog = new List<PurchaseRecord>();

        public UpgradeCatalog Catalog => catalog;
        public IReadOnlyList<PurchaseRecord> PurchaseLog => purchaseLog;

        /// <summary>Raised for every purchase attempt, success or not (so the menu can show "not enough money").</summary>
        public event Action<VehicleUpgrade, PurchaseResult> PurchaseAttempted;

        /// <summary>Raised when an upgrade is acquired, by purchase or story gift (play a sound, show a popup).</summary>
        public event Action<VehicleUpgrade> UpgradeAcquired;

        private void Awake()
        {
            if (vehicle == null) vehicle = GetComponent<VehicleStatsRuntime>();

            if (walletSource != null)
            {
                wallet = walletSource as IWallet;
                if (wallet == null)
                    Debug.LogError($"{name}: '{walletSource.name}' does not implement IWallet.", this);
            }
        }

        public void SetWallet(IWallet newWallet)
        {
            wallet = newWallet;
        }

        // ---------------------------------------------------------------- Buying

        /// <summary>Checks whether a purchase would work without spending anything (for greying out buttons).</summary>
        public PurchaseResult CanPurchase(VehicleUpgrade upgrade)
        {
            if (upgrade == null || vehicle == null || catalog == null) return PurchaseResult.NotAvailable;
            if (!catalog.TryGet(upgrade.id, out VehicleUpgrade listed) || listed != upgrade) return PurchaseResult.NotAvailable;
            if (!upgrade.IsForSale) return PurchaseResult.NotForSale;
            if (vehicle.HasUpgrade(upgrade.id)) return PurchaseResult.AlreadyOwned;
            if (wallet == null) return PurchaseResult.NoWallet;
            if (wallet.Balance < upgrade.Price) return PurchaseResult.NotEnoughMoney;
            return PurchaseResult.Success;
        }

        public PurchaseResult TryPurchase(VehicleUpgrade upgrade)
        {
            PurchaseResult check = CanPurchase(upgrade);
            if (check != PurchaseResult.Success)
            {
                PurchaseAttempted?.Invoke(upgrade, check);
                return check;
            }

            int before = wallet.Balance;
            if (!wallet.TrySpend(upgrade.Price))
            {
                PurchaseAttempted?.Invoke(upgrade, PurchaseResult.NotEnoughMoney);
                return PurchaseResult.NotEnoughMoney;
            }

            vehicle.AddUpgrade(upgrade);
            purchaseLog.Add(new PurchaseRecord(upgrade.id, upgrade.Price, before, wallet.Balance));

            PurchaseAttempted?.Invoke(upgrade, PurchaseResult.Success);
            UpgradeAcquired?.Invoke(upgrade);
            return PurchaseResult.Success;
        }

        /// <summary>For story events (Family Photo, Jepoy's Tune-Up). Free, and needs no wallet.</summary>
        public bool GrantStoryUpgrade(VehicleUpgrade upgrade)
        {
            if (upgrade == null || vehicle == null || catalog == null) return false;
            if (!catalog.TryGet(upgrade.id, out VehicleUpgrade listed) || listed != upgrade) return false;
            if (!vehicle.AddUpgrade(upgrade)) return false;

            UpgradeAcquired?.Invoke(upgrade);
            return true;
        }

        // ---------------------------------------------------------------- Save / load (Talaan)

        public VehicleSaveData ExportSave()
        {
            var data = new VehicleSaveData();
            data.ownedUpgradeIds = vehicle.GetOwnedUpgradeIds();
            data.purchaseLog = new List<PurchaseRecord>(purchaseLog);
            return data;
        }

        /// <summary>
        /// Loads vehicle data from a save. Always validates first: bad entries are removed and
        /// described in the returned report. Passing null starts a fresh vehicle (no upgrades).
        /// </summary>
        public SaveValidationReport ImportSave(VehicleSaveData data)
        {
            if (data == null) data = new VehicleSaveData();

            SaveValidationReport report = VehicleSaveValidator.Validate(data, catalog);

            var owned = new List<VehicleUpgrade>(data.ownedUpgradeIds.Count);
            foreach (string id in data.ownedUpgradeIds)
                if (catalog.TryGet(id, out VehicleUpgrade upgrade)) owned.Add(upgrade);

            vehicle.LoadUpgrades(owned);

            purchaseLog.Clear();
            purchaseLog.AddRange(data.purchaseLog);

            if (!report.IsClean)
                Debug.LogWarning($"{name}: vehicle save needed fixing ({report}). LooksTampered={report.LooksTampered}", this);

            return report;
        }
    }
}
