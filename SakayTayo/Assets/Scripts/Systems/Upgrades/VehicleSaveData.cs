using System;
using System.Collections.Generic;

namespace SakayTayo.Vehicle
{
    /// <summary>One shop purchase, kept as an audit trail (and as evidence for the PBL report).</summary>
    [Serializable]
    public class PurchaseRecord
    {
        public string upgradeId;
        public int pricePaid;
        public int moneyBefore;
        public int moneyAfter;
        /// <summary>ISO 8601 UTC text. JsonUtility cannot store DateTime, so we store a string.</summary>
        public string utcTime;

        public PurchaseRecord() { }

        public PurchaseRecord(string upgradeId, int pricePaid, int moneyBefore, int moneyAfter)
        {
            this.upgradeId = upgradeId;
            this.pricePaid = pricePaid;
            this.moneyBefore = moneyBefore;
            this.moneyAfter = moneyAfter;
            utcTime = DateTime.UtcNow.ToString("o");
        }
    }

    /// <summary>
    /// The vehicle's part of the Talaan save. Plain data only (JsonUtility-friendly), so Bryan's
    /// save system can embed it in the main JSON and put the SHA-256 checksum over the whole file.
    /// </summary>
    [Serializable]
    public class VehicleSaveData
    {
        public int dataVersion = 1;
        public List<string> ownedUpgradeIds = new List<string>();
        public List<PurchaseRecord> purchaseLog = new List<PurchaseRecord>();
    }

    /// <summary>What the validator found (and fixed) in a loaded save.</summary>
    public class SaveValidationReport
    {
        public int removedInvalidIds;
        public int removedDuplicateIds;
        public int removedUnknownIds;
        public int inconsistentRecords;
        public int unrecordedShopUpgrades;

        public bool IsClean =>
            removedInvalidIds == 0 && removedDuplicateIds == 0 && removedUnknownIds == 0 &&
            inconsistentRecords == 0 && unrecordedShopUpgrades == 0;

        /// <summary>
        /// True when the data contradicts itself in a way normal play cannot produce:
        /// a purchase whose money does not add up, or a shop upgrade with no purchase on record.
        /// What to DO about it (warn, revoke, reject the save) is a game decision for Bryan and the team.
        /// </summary>
        public bool LooksTampered => inconsistentRecords > 0 || unrecordedShopUpgrades > 0;

        public override string ToString()
        {
            return $"invalidIds={removedInvalidIds}, duplicates={removedDuplicateIds}, unknownIds={removedUnknownIds}, " +
                   $"badRecords={inconsistentRecords}, shopUpgradesWithoutRecord={unrecordedShopUpgrades}";
        }
    }

    /// <summary>
    /// Input validation for loaded vehicle data (the Information Assurance requirement).
    /// Never trusts the file: removes bad entries in place and reports what it found.
    /// </summary>
    public static class VehicleSaveValidator
    {
        public static SaveValidationReport Validate(VehicleSaveData data, UpgradeCatalog catalog)
        {
            var report = new SaveValidationReport();
            if (data == null) return report;

            if (data.ownedUpgradeIds == null) data.ownedUpgradeIds = new List<string>();
            if (data.purchaseLog == null) data.purchaseLog = new List<PurchaseRecord>();

            // 1) Owned upgrade IDs: must be non-empty, unique, and exist in the catalog.
            var seen = new HashSet<string>();
            var cleanIds = new List<string>(data.ownedUpgradeIds.Count);
            foreach (string id in data.ownedUpgradeIds)
            {
                if (string.IsNullOrEmpty(id)) { report.removedInvalidIds++; continue; }
                if (!seen.Add(id)) { report.removedDuplicateIds++; continue; }
                if (catalog == null || !catalog.TryGet(id, out _)) { report.removedUnknownIds++; continue; }
                cleanIds.Add(id);
            }
            data.ownedUpgradeIds = cleanIds;

            // 2) Purchase records: the money has to add up (before - price = after).
            var recordedIds = new HashSet<string>();
            var cleanLog = new List<PurchaseRecord>(data.purchaseLog.Count);
            foreach (PurchaseRecord r in data.purchaseLog)
            {
                bool valid = r != null
                             && !string.IsNullOrEmpty(r.upgradeId)
                             && r.pricePaid >= 0
                             && r.moneyBefore >= 0
                             && r.moneyAfter == r.moneyBefore - r.pricePaid;
                if (!valid) { report.inconsistentRecords++; continue; }

                cleanLog.Add(r);
                recordedIds.Add(r.upgradeId);
            }
            data.purchaseLog = cleanLog;

            // 3) Every upgrade that must be bought needs a purchase on record. Story gifts need none.
            foreach (string id in cleanIds)
            {
                if (catalog.TryGet(id, out VehicleUpgrade upgrade)
                    && upgrade.acquisition == UpgradeAcquisition.Shop
                    && !recordedIds.Contains(id))
                {
                    report.unrecordedShopUpgrades++;
                }
            }

            return report;
        }
    }
}
