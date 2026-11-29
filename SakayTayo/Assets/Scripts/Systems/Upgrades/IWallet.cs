namespace SakayTayo.Vehicle
{
    /// <summary>
    /// The only thing the upgrade shop needs from the money system. Raven's money/stat component
    /// implements this (two members), and the shop never has to know anything else about it.
    /// Money is always whole pesos (int), never float.
    /// </summary>
    public interface IWallet
    {
        int Balance { get; }

        /// <summary>Takes the pesos if the player has enough. Returns false and changes nothing otherwise.</summary>
        bool TrySpend(int pesos);
    }
}
