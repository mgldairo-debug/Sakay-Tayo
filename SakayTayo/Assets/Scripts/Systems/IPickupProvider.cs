namespace SakayTayo.Passengers
{
    /// <summary>
    /// Lets another system offer pickups through the SAME interact key (E) and rules as the
    /// random passengers, without the tricycle handler knowing anything about it.
    /// Story mode registers its StoryRideDirector here.
    ///
    /// Order on every E press: drop-off first, then each provider, then random passengers.
    /// So one press can never do two things.
    /// </summary>
    public interface IPickupProvider
    {
        /// <summary>
        /// Called when the driver presses interact. Return true if this provider handled the press
        /// (it picked someone up, or it showed a reason why it could not, e.g. "slow down").
        /// Return false to let the next provider / the random passengers have the press.
        /// </summary>
        bool TryPickup(TricyclePassengerHandler handler);
    }
}
