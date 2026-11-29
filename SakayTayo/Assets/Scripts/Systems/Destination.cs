using UnityEngine;
using UnityEngine.SceneManagement;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// A place where a rider can be dropped off. Put this on the same GameObject as the
    /// destination trigger and optional SpriteRenderer.
    /// </summary>
    [DisallowMultipleComponent]
    public class Destination : MonoBehaviour
    {
        [Tooltip("Name shown in the passenger HUD.")]
        public string displayName = "Destination";

        [Tooltip("Colour used by this destination and its assigned passengers.")]
        public Color color = Color.cyan;

        [Tooltip("Optional road-side stopping point. Route guidance ends here while the destination trigger remains on the sidewalk.")]
        public Transform routeStop;

        [Tooltip("Distance from the curb-side route stop at which a rider can be dropped off. This keeps delivery valid even if the destination trigger is behind a sidewalk curb.")]
        [Min(0.05f)] public float dropOffRadius = 12.5f;

        public Vector2 RouteStopPosition => routeStop != null ? routeStop.position : transform.position;

        private void Awake()
        {
            if (!Passenger.IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }

            SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null) return;

            Color tint = color;
            tint.a = 0.5f;
            spriteRenderer.color = tint;
        }
    }
}
