#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SakayTayo.Vehicle.EditorTools
{
    /// <summary>
    /// Tools > Sakay Tayo > Create Upgrade Assets
    /// Creates the balance asset, the 7 upgrades from the design chart, and the catalog, then wires
    /// them (plus a test wallet and the shop) onto the tricycle in the open scene.
    /// Safe to run again: existing assets are never overwritten, so your edits are kept.
    /// To change a price or point value later, edit the asset itself, not this table.
    /// </summary>
    public static class UpgradeAssetBuilder
    {
        private const string Dir = "Assets/Data/Upgrades";
        private const string BalancePath = Dir + "/UpgradeBalance.asset";
        private const string CatalogPath = Dir + "/UpgradeCatalog.asset";

        private struct Row
        {
            public string file, id, name, description;
            public UpgradeStat stat;
            public int points;
            public UpgradeAcquisition acquisition;
            public int cost;

            public Row(string file, string id, string name, string description,
                UpgradeStat stat, int points, UpgradeAcquisition acquisition, int cost)
            {
                this.file = file;
                this.id = id;
                this.name = name;
                this.description = description;
                this.stat = stat;
                this.points = points;
                this.acquisition = acquisition;
                this.cost = cost;
            }
        }

        // The design chart. IDs are permanent: the save file stores them.
        private static readonly Row[] Rows =
        {
            new Row("Upgrade_BluetoothSpeaker", "bluetooth_speaker", "Bluetooth Speaker",
                "Good vibes, smooth turns. Del takes corners like there is a playlist to finish.",
                UpgradeStat.Handling, 5, UpgradeAcquisition.Shop, 40),
            new Row("Upgrade_FamilyPhoto", "family_photo", "Family Photo",
                "A photo on the dashboard. Del brakes for the people he loves.",
                UpgradeStat.Brakes, 7, UpgradeAcquisition.StoryGift, 0),
            new Row("Upgrade_BimpoHandlebar", "bimpo_handlebar", "Bimpo on Handlebar",
                "A firm grip, Pinoy style.",
                UpgradeStat.Handling, 4, UpgradeAcquisition.Shop, 45),
            new Row("Upgrade_SantoNinoFigurine", "santo_nino_figurine", "Santo Niño Figurine",
                "Watches over every stop.",
                UpgradeStat.Brakes, 4, UpgradeAcquisition.Shop, 50),
            new Row("Upgrade_FamilyNameVinyl", "family_name_vinyl", "Family Name Vinyl",
                "Bold lettering, bolder driving.",
                UpgradeStat.Speed, 5, UpgradeAcquisition.Shop, 60),
            new Row("Upgrade_JepoyTuneUp", "jepoy_tuneup", "Jepoy's Tune-Up",
                "The rival's mechanic friend gives Aling Berta some love.",
                UpgradeStat.Speed, 4, UpgradeAcquisition.StoryGift, 0),
            new Row("Upgrade_RosaryPrayer", "rosary_prayer", "Rosary Prayer",
                "A little divine tailwind.",
                UpgradeStat.Speed, 3, UpgradeAcquisition.Shop, 40)
        };

        [MenuItem("Tools/Sakay Tayo/Create Upgrade Assets")]
        public static void Build()
        {
            EnsureFolder(Dir);

            UpgradeBalanceData balance = LoadOrCreate<UpgradeBalanceData>(BalancePath);

            var upgrades = new List<VehicleUpgrade>();
            foreach (Row row in Rows) upgrades.Add(LoadOrCreateUpgrade(row));

            UpgradeCatalog catalog = LoadOrCreate<UpgradeCatalog>(CatalogPath);
            catalog.SetUpgrades(upgrades);
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            WireScene(balance, catalog);

            Debug.Log("Sakay Tayo upgrade assets ready (Assets/Data/Upgrades). Press Play and use the DBG panel to buy upgrades.");
        }

        // ------------------------------------------------------------------ Scene wiring

        private static void WireScene(UpgradeBalanceData balance, UpgradeCatalog catalog)
        {
            VehicleStatsRuntime stats = Object.FindFirstObjectByType<VehicleStatsRuntime>();
            if (stats == null)
            {
                Debug.LogWarning("No tricycle found in the open scene. Assets were created; run this again after adding the tricycle.");
                return;
            }

            GameObject go = stats.gameObject;

            SetReference(stats, "balance", balance);

            DebugWallet wallet = go.GetComponent<DebugWallet>();
            if (wallet == null) wallet = Undo.AddComponent<DebugWallet>(go);

            UpgradeShop shop = go.GetComponent<UpgradeShop>();
            if (shop == null) shop = Undo.AddComponent<UpgradeShop>(go);

            SetReference(shop, "vehicle", stats);
            SetReference(shop, "catalog", catalog);
            SetReference(shop, "walletSource", wallet);

            UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
            Selection.activeGameObject = go;
        }

        private static void SetReference(Object target, string fieldName, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning($"Could not find field '{fieldName}' on {target.GetType().Name}.");
                return;
            }

            property.objectReferenceValue = value;
            so.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------ Asset helpers

        private static VehicleUpgrade LoadOrCreateUpgrade(Row row)
        {
            string path = Dir + "/" + row.file + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<VehicleUpgrade>(path);
            if (existing != null) return existing;

            var upgrade = ScriptableObject.CreateInstance<VehicleUpgrade>();
            upgrade.Configure(row.id, row.name, row.description, row.stat, row.points, row.acquisition, row.cost);
            AssetDatabase.CreateAsset(upgrade, path);
            return upgrade;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;

            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
