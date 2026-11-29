using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// A stand-in wallet for testing the shop before Raven's money system is ready.
    /// Delete it (and point UpgradeShop at the real wallet) once that exists.
    /// </summary>
    public class DebugWallet : MonoBehaviour, IWallet
    {
        [SerializeField, Min(0)] private int balance = 300;

        public int Balance => balance;

        public bool TrySpend(int pesos)
        {
            if (pesos < 0 || pesos > balance) return false;
            balance -= pesos;
            return true;
        }

        public void Add(int pesos)
        {
            if (pesos > 0) balance += pesos;
        }
    }
}
