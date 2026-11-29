using System;
using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.Story
{
    /// <summary>
    /// [Story] An optional named place where a story character waits for ONE specific ride, instead of
    /// their usual spot (e.g. Chapter 4: Manang Luz waits at the flooded riverside, not at home).
    /// A StoryRide points here with its "Pickup Spot" id. Put it on the sidewalk, not on the road.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryPickupSpot : MonoBehaviour
    {
        /// <summary>Every enabled spot in the scene (filled automatically).</summary>
        public static readonly List<StoryPickupSpot> All = new List<StoryPickupSpot>();

        [Tooltip("The id a StoryRide uses in its Pickup Spot field, e.g. 'riverside_luz'. Case is ignored.")]
        public string spotId = "spot_id";

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        public static StoryPickupSpot Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            string wanted = id.Trim();
            for (int i = 0; i < All.Count; i++)
            {
                StoryPickupSpot spot = All[i];
                if (spot != null && spot.spotId != null &&
                    string.Equals(spot.spotId.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
                    return spot;
            }
            return null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.85f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, 1.2f);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.2f, transform.position + Vector3.up * 3f);
        }
    }
}
