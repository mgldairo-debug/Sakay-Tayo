#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Save.EditorTools
{
    /// <summary>
    /// Tools > Sakay Tayo > Setup Save System
    /// On the tricycle: removes the test DebugWallet, adds PlayerWallet + GameSaveController + SaveDemoHUD,
    /// and points the shop at the real wallet. Run "Create Upgrade Assets" first.
    /// </summary>
    public static class SaveSetupMenu
    {
        [MenuItem("Tools/Sakay Tayo/Setup Save System")]
        public static void Setup()
        {
            UpgradeShop shop = Object.FindFirstObjectByType<UpgradeShop>();
            if (shop == null)
            {
                Debug.LogWarning("No UpgradeShop in the scene. Run Tools > Sakay Tayo > Create Upgrade Assets first.");
                return;
            }

            GameObject go = shop.gameObject;

            DebugWallet old = go.GetComponent<DebugWallet>();
            if (old != null) Undo.DestroyObjectImmediate(old);

            PlayerWallet wallet = go.GetComponent<PlayerWallet>() ?? Undo.AddComponent<PlayerWallet>(go);
            GameSaveController controller = go.GetComponent<GameSaveController>() ?? Undo.AddComponent<GameSaveController>(go);
            SaveDemoHUD hud = go.GetComponent<SaveDemoHUD>() ?? Undo.AddComponent<SaveDemoHUD>(go);

            Set(shop, "walletSource", wallet);
            Set(controller, "wallet", wallet);
            Set(controller, "shop", shop);
            Set(hud, "saveController", controller);
            Set(hud, "wallet", wallet);
            Set(hud, "shop", shop);

            // Fill the demo buy list from the catalog's shop items.
            var so = new SerializedObject(hud);
            SerializedProperty list = so.FindProperty("demoBuyList");
            string[] guids = AssetDatabase.FindAssets("t:VehicleUpgrade");
            int count = 0;
            list.ClearArray();
            foreach (string g in guids)
            {
                var up = AssetDatabase.LoadAssetAtPath<VehicleUpgrade>(AssetDatabase.GUIDToAssetPath(g));
                if (up == null || !up.IsForSale || count >= 3) continue;
                list.InsertArrayElementAtIndex(count);
                list.GetArrayElementAtIndex(count).objectReferenceValue = up;
                count++;
            }
            so.ApplyModifiedProperties();

            UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
            Debug.Log("Save system ready. Press Play. Disable the old DBG panel's wallet buttons if they reference DebugWallet.");
        }

        private static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"Field '{field}' not found on {target.GetType().Name}."); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedProperties();
        }
    }
}
#endif
