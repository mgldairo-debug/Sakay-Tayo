using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Base (un-upgraded) data for one vehicle. Create via Assets > Create > Sakay Tayo > Vehicle Stats.
    /// "Aling Berta" gets one asset; Jepoy's customised trike or a future vehicle just gets another.
    /// </summary>
    [CreateAssetMenu(fileName = "Vehicle_", menuName = "Sakay Tayo/Vehicle Stats", order = 0)]
    public class VehicleStatsData : ScriptableObject
    {
        public string displayName = "Aling Berta";

        public VehicleStatBlock stats = VehicleStatBlock.Default;

        [Tooltip("Steering multiplier by speed (x: 0 = standing, 1 = top speed). Lower at high speed keeps the trike stable.")]
        public AnimationCurve steeringBySpeed = AnimationCurve.Linear(0f, 1f, 1f, 0.55f);
    }
}
