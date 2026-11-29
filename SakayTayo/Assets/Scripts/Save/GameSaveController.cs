using System;
using UnityEngine;
using SakayTayo.Vehicle;
using SakayTayo.Story;

namespace SakayTayo.Save
{
    /// <summary>
    /// Connects the game to the save file. Capture = collect data from the game into PlayerSaveData.
    /// Apply = put loaded PlayerSaveData back into the game. It loads when the scene starts and
    /// saves after every upgrade purchase, when the app is paused (Android may close it), when the
    /// scene is unloaded, and on quit.
    /// Put one in every scene that shows money or upgrades (game scene AND main menu); the save
    /// file is the single source of truth that keeps them in agreement.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameSaveController : MonoBehaviour
    {
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private UpgradeShop shop;
        [SerializeField] private ChapterProgression progression; // optional; leave empty in the main menu
        [SerializeField] private bool loadOnStart = true;
        [SerializeField] private bool autoSave = true;

        private ISaveStore store;
        private bool loadAttempted; // never auto-save before the first load, or we could overwrite a good file
        private bool quitting;
        private PlayerSaveData lastLoaded; // keeps parts of the save this scene does not own (e.g. chapter progress)

        public string LastMessage { get; private set; } = "";
        public string SaveLocation => store != null ? store.Location : "";

        private void Awake()
        {
            if (wallet == null) wallet = GetComponent<PlayerWallet>();
            if (shop == null) shop = GetComponent<UpgradeShop>();
            if (progression == null) progression = GetComponent<ChapterProgression>();

            if (wallet == null || shop == null)
                Debug.LogError($"{name}: GameSaveController needs a PlayerWallet and an UpgradeShop (assign them or put them on this object).", this);

            // The ONE line to change when a database replaces the JSON file.
            store = new JsonFileSaveStore();
        }

        private void OnEnable()
        {
            if (shop != null) shop.UpgradeAcquired += OnUpgradeAcquired;
        }

        private void OnDisable()
        {
            if (shop != null) shop.UpgradeAcquired -= OnUpgradeAcquired;
        }

        private void Start()
        {
            if (loadOnStart) Load();
            else loadAttempted = true;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) AutoSave();
        }

        private void OnApplicationQuit()
        {
            AutoSave();
            quitting = true; // OnDestroy runs next; do not save twice
        }

        // Runs when the scene is unloaded (game -> menu, menu -> game), so the file always matches what was on screen.
        private void OnDestroy()
        {
            if (!quitting) AutoSave();
        }

        private void OnUpgradeAcquired(VehicleUpgrade upgrade)
        {
            AutoSave();
        }

        private void AutoSave()
        {
            if (autoSave && loadAttempted && wallet != null && shop != null) Save();
        }

        // ---------------------------------------------------------------- Capture / Apply

        /// <summary>
        /// Collects the current game state into one save object. Starts from the last loaded save so that
        /// data this scene does not manage (such as chapter progress in the main menu) is kept, not wiped.
        /// </summary>
        public PlayerSaveData Capture()
        {
            PlayerSaveData data = lastLoaded ?? new PlayerSaveData();
            data.money = wallet.Balance;
            data.vehicle = shop.ExportSave();
            if (progression != null) progression.Capture(data);
            return data;
        }

        private void Apply(PlayerSaveData data)
        {
            lastLoaded = data;

            // Never trust the file, even a verified one: clamp the money into a legal range...
            int money = Mathf.Clamp(data.money, 0, PlayerWallet.MaxMoney);
            if (money != data.money)
                Debug.LogWarning($"Saved money {data.money} was out of range and was clamped to {money}.");
            wallet.SetBalance(money);

            if (progression != null) progression.Apply(data);

            // ...and let the shop validate the upgrade list (unknown IDs, duplicates, bad purchase records).
            SaveValidationReport report = shop.ImportSave(data.vehicle);
            if (!report.IsClean) LastMessage += $" Validation fixed: {report}.";
        }

        // ---------------------------------------------------------------- Public actions

        public void Save()
        {
            try
            {
                store.Save(Capture());
                LastMessage = $"Saved: P{wallet.Balance}, {shop.ExportSave().ownedUpgradeIds.Count} upgrades.";
            }
            catch (Exception e)
            {
                LastMessage = "Save failed: " + e.Message;
                Debug.LogError(LastMessage, this);
            }
        }

        public LoadStatus Load()
        {
            LoadStatus status = store.TryLoad(out PlayerSaveData data);
            loadAttempted = true;

            switch (status)
            {
                case LoadStatus.Ok:
                    LastMessage = $"Loaded (saved {data.savedAtUtc}).";
                    Apply(data);
                    break;
                case LoadStatus.RestoredFromBackup:
                    LastMessage = "Main file was edited or damaged. Restored the last good backup.";
                    Apply(data);
                    break;
                case LoadStatus.Tampered:
                    LastMessage = "REJECTED: signature does not match, the file was edited outside the game.";
                    break;
                case LoadStatus.Corrupt:
                    LastMessage = "REJECTED: save file is unreadable.";
                    break;
                default:
                    LastMessage = "No save file yet: new game.";
                    break;
            }

            return status;
        }

        public void NewGame()
        {
            store.Delete();
            lastLoaded = null;
            wallet.ResetToStart();
            shop.ImportSave(null);
            if (progression != null) progression.ResetAll();
            LastMessage = "New game started. Save file deleted.";
        }

        // ---------------------------------------------------------------- Demo helpers

        public void DemoTamper()
        {
            var json = store as JsonFileSaveStore;
            bool edited = json != null && json.DemoTamperMoney(99999);
            LastMessage = edited ? "File edited by hand: money set to 99999. Now press Load."
                                 : "Nothing to tamper with: save first.";
        }

        public void DemoLogFile()
        {
            var json = store as JsonFileSaveStore;
            Debug.Log($"Save file: {SaveLocation}\n{(json != null ? json.ReadRawFile() : "")}");
            LastMessage = "File contents written to the Console.";
        }
    }
}