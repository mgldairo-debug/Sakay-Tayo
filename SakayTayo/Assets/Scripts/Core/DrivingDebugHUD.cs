using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Development-only overlay for tuning the driving and testing upgrades: live speed read-outs,
    /// the final stat values, upgrade points, and buttons that buy / grant upgrades through the real
    /// UpgradeShop (so prices, wallet and purchase log are tested too).
    /// Remove (or disable) before release; the real HUD and upgrade menu are Mary's.
    /// </summary>
    public class DrivingDebugHUD : MonoBehaviour
    {
        [SerializeField] private bool visible = true;
        [Tooltip("Only used when there is no UpgradeShop on this object (old toggle mode).")]
        [SerializeField] private VehicleUpgrade[] testUpgrades = new VehicleUpgrade[0];

        private TricycleController controller;
        private VehicleStatsRuntime stats;
        private UpgradeShop shop;
        private DebugWallet debugWallet;
        private Vector2 scroll;
        private string message = "";

        public void SetTestUpgrades(VehicleUpgrade[] upgrades)
        {
            testUpgrades = upgrades ?? new VehicleUpgrade[0];
        }

        private void Awake()
        {
            controller = GetComponent<TricycleController>();
            stats = GetComponent<VehicleStatsRuntime>();
            shop = GetComponent<UpgradeShop>();
            debugWallet = GetComponent<DebugWallet>();
        }

        private void OnGUI()
        {
            if (controller == null || stats == null) return;

            float scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float virtualHeight = Screen.height / scale;

            if (!visible)
            {
                if (GUI.Button(new Rect(10, 10, 56, 28), "DBG")) visible = true;
                return;
            }

            VehicleStatBlock s = stats.Current;
            UpgradeCatalog catalog = shop != null ? shop.Catalog : null;

            GUILayout.BeginArea(new Rect(10, 10, 340, Mathf.Min(700f, virtualHeight - 20f)), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label($"Speed: {controller.SpeedKmh:0} km/h  ({controller.Speed:0.0} u/s)");
            GUILayout.Label($"Forward {controller.ForwardSpeed:0.0}   Sideways {controller.LateralSpeed:0.0}");
            GUILayout.Label($"Steer {controller.SteerAngleNormalized:0.00}   " +
                            $"{(controller.IsReversing ? "REVERSE " : "")}" +
                            $"{(controller.IsBraking ? "BRAKE " : "")}" +
                            $"{(controller.IsDrifting ? "DRIFT" : "")}");
            GUILayout.Space(4);
            GUILayout.Label($"maxSpeed {s.maxSpeed:0.0}   accel {s.acceleration:0.0}   brake {s.brakingForce:0.0}");
            GUILayout.Label($"steerRate {s.steeringRate:0}   grip {s.lateralGrip:0.0}   slideLoss {s.highSpeedGripLoss:0.00}");
            GUILayout.Label($"fuelTank {s.fuelTankCapacity:0.0}   fuel/unit {s.fuelPerUnitDistance:0.000}   seats {s.passengerCapacity}");

            GUILayout.Space(4);
            GUILayout.Label(PointsLine(catalog));
            if (debugWallet != null) GUILayout.Label($"Wallet: P{debugWallet.Balance}");

            DrawUpgradeButtons(catalog);

            if (shop != null)
            {
                GUILayout.Space(4);
                GUILayout.BeginHorizontal();
                if (debugWallet != null && GUILayout.Button("+P100")) debugWallet.Add(100);
                if (GUILayout.Button("Reset upgrades")) { shop.ImportSave(null); message = "Upgrades reset."; }
                GUILayout.EndHorizontal();
                if (GUILayout.Button("Log save JSON to Console"))
                {
                    Debug.Log(JsonUtility.ToJson(shop.ExportSave(), true));
                    message = "Save data written to Console.";
                }
            }

            if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);
            if (GUILayout.Button("Hide")) visible = false;

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private string PointsLine(UpgradeCatalog catalog)
        {
            string Part(string label, UpgradeStat stat)
            {
                string total = catalog != null ? "/" + catalog.TotalPoints(stat) : "";
                return $"{label} {stats.GetPoints(stat)}{total}";
            }

            return $"Points: {Part("Speed", UpgradeStat.Speed)}   {Part("Handling", UpgradeStat.Handling)}   {Part("Brakes", UpgradeStat.Brakes)}";
        }

        private void DrawUpgradeButtons(UpgradeCatalog catalog)
        {
            IReadOnlyList<VehicleUpgrade> list = catalog != null ? catalog.All : testUpgrades;
            if (list == null || list.Count == 0) return;

            GUILayout.Space(4);
            GUILayout.Label(shop != null ? "Upgrades (tap to buy / receive):" : "Test upgrades (tap to toggle):");

            for (int i = 0; i < list.Count; i++)
            {
                VehicleUpgrade u = list[i];
                if (u == null) continue;

                bool owned = stats.HasUpgrade(u.id);
                string price = u.acquisition == UpgradeAcquisition.StoryGift ? "gift" : "P" + u.Price;
                string label = $"{(owned ? "[x] " : "[  ] ")}{u.displayName}  +{u.points} {u.category}  ({price})";

                if (!GUILayout.Button(label)) continue;

                if (shop == null)
                {
                    if (owned) stats.RemoveUpgrade(u);
                    else stats.AddUpgrade(u);
                }
                else if (owned)
                {
                    message = $"{u.displayName}: already owned.";
                }
                else if (u.acquisition == UpgradeAcquisition.StoryGift)
                {
                    message = shop.GrantStoryUpgrade(u) ? $"Story gift received: {u.displayName}." : "Could not grant.";
                }
                else
                {
                    message = $"{u.displayName}: {shop.TryPurchase(u)}";
                }
            }
        }
    }
}