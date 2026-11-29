using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Save
{
    /// <summary>
    /// On-screen buttons for the checkup demo (top-right). Each button is one step of the story:
    /// earn/spend -> Save -> show file -> tamper -> Load (rejected) -> Reset.
    /// </summary>
    public class SaveDemoHUD : MonoBehaviour
    {
        [SerializeField] private GameSaveController saveController;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private UpgradeShop shop;
        [SerializeField] private VehicleUpgrade[] demoBuyList;

        private Vector2 scroll;

        private void Awake()
        {
            if (saveController == null) saveController = GetComponent<GameSaveController>();
            if (wallet == null) wallet = GetComponent<PlayerWallet>();
            if (shop == null) shop = GetComponent<UpgradeShop>();
        }

        private void OnGUI()
        {
            float w = 330f;
            GUILayout.BeginArea(new Rect(Screen.width - w - 10f, 10f, w, Screen.height - 20f), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label($"SAVE DEMO   Money: P{wallet.Balance}   Upgrades: {shop.ExportSave().ownedUpgradeIds.Count}");
            GUILayout.Label(saveController.LastMessage);

            if (GUILayout.Button("1. +P100 (earn fare)")) wallet.Earn(100);

            if (demoBuyList != null)
                foreach (VehicleUpgrade u in demoBuyList)
                    if (u != null && GUILayout.Button($"Buy {u.displayName} (P{u.Price})"))
                        shop.TryPurchase(u);

            if (GUILayout.Button("2. SAVE")) saveController.Save();
            if (GUILayout.Button("3. Show file in Console")) saveController.DemoLogFile();
            if (GUILayout.Button("4. Edit file by hand (cheat)")) saveController.DemoTamper();
            if (GUILayout.Button("5. LOAD")) saveController.Load();
            if (GUILayout.Button("New game (delete save)")) saveController.NewGame();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
