using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// A trigger area that changes how any vehicle inside it drives: flooded road for Chapter 4,
    /// mud, gravel, fresh asphalt. It just applies StatModifiers while the vehicle is inside.
    /// Give the vehicle a single collider so enter/exit fire once.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SurfaceZone2D : MonoBehaviour
    {
        [SerializeField] private List<StatModifier> modifiers = new List<StatModifier>();

        public List<StatModifier> Modifiers => modifiers;

        private void Reset()
        {
            GetComponent<Collider2D>().isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            VehicleStatsRuntime vehicle = other.GetComponentInParent<VehicleStatsRuntime>();
            if (vehicle != null) vehicle.SetModifiers(this, modifiers);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            VehicleStatsRuntime vehicle = other.GetComponentInParent<VehicleStatsRuntime>();
            if (vehicle != null) vehicle.ClearModifiers(this);
        }
    }
}
