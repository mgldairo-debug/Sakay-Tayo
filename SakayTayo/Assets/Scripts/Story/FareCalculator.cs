using UnityEngine;

namespace SakayTayo.Story
{
    /// <summary>
    /// How much a passenger pays. Reckless driving lowers the fare; a smooth, on-time ride earns a tip.
    /// The numbers are STARTING values to playtest (they match the ModSim model: base 15, 8 per km).
    /// </summary>
    public static class FareCalculator
    {
        public const int BaseFare = 15;
        public const float PerKm = 8f;
        public const float ImpactPenalty = 0.12f;   // quality lost per hard collision
        public const float LatePenalty = 0.5f;      // quality lost per 100% over the allowed time
        public const float TipThreshold = 0.85f;    // below this quality: no tip
        public const float MaxTip = 0.25f;          // tip at perfect quality = 25% of the fare

        /// <summary>0 (terrible) to 1 (perfect). Inputs come from the ride tracker.</summary>
        public static float Quality(int hardImpacts, float rideSeconds, float allowedSeconds)
        {
            float q = 1f - ImpactPenalty * Mathf.Max(0, hardImpacts);
            if (allowedSeconds > 0f && rideSeconds > allowedSeconds)
                q -= LatePenalty * (rideSeconds / allowedSeconds - 1f);
            return Mathf.Clamp01(q);
        }

        /// <summary>Whole pesos. Fare shrinks to 60% at worst quality; tip only for good rides.</summary>
        public static void Pay(float distanceKm, float quality, out int fare, out int tip)
        {
            float raw = BaseFare + PerKm * Mathf.Max(0f, distanceKm);
            fare = Mathf.RoundToInt(raw * (0.6f + 0.4f * quality));
            tip = quality >= TipThreshold
                ? Mathf.RoundToInt(raw * MaxTip * (quality - TipThreshold) / (1f - TipThreshold))
                : 0;
        }
    }
}
