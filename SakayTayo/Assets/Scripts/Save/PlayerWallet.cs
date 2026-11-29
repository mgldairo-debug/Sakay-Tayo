using System;
using UnityEngine;
using SakayTayo.Vehicle;

namespace SakayTayo.Save
{
    /// <summary>
    /// The player's money, in whole pesos. Fares add to it (Earn), the upgrade shop spends from it
    /// (TrySpend through IWallet), and the save system reads and restores it.
    /// Every scene that shows or spends money has one of these; the save file keeps them in agreement.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerWallet : MonoBehaviour, IWallet
    {
        /// <summary>Upper limit used to reject impossible values when loading a save.</summary>
        public const int MaxMoney = 9999999;

        [Tooltip("Money for a brand new game.")]
        [SerializeField, Min(0)] private int startingMoney = 300;

        private int balance;

        public int Balance => balance;

        /// <summary>Raised after any change, with the new balance (for the HUD).</summary>
        public event Action<int> BalanceChanged;

        private void Awake()
        {
            balance = startingMoney;
        }

        /// <summary>Takes pesos if there is enough. Returns false and changes nothing otherwise.</summary>
        public bool TrySpend(int pesos)
        {
            if (pesos < 0 || pesos > balance) return false;
            balance -= pesos;
            BalanceChanged?.Invoke(balance);
            return true;
        }

        /// <summary>Adds pesos (fare payments, rewards). Ignores zero and negative amounts.</summary>
        public void Earn(int pesos)
        {
            if (pesos <= 0) return;
            balance = (int)Math.Min((long)balance + pesos, MaxMoney);
            BalanceChanged?.Invoke(balance);
        }

        /// <summary>For the save system only: puts a loaded value in, clamped to a valid range.</summary>
        public void SetBalance(int pesos)
        {
            balance = Mathf.Clamp(pesos, 0, MaxMoney);
            BalanceChanged?.Invoke(balance);
        }

        public void ResetToStart()
        {
            SetBalance(startingMoney);
        }
    }
}