using UnityEngine;
using SakayTayo.UI;

namespace SakayTayo.Passengers
{
    /// <summary>
    /// Scene-local OnGUI for passenger acceptance, data-only riders, pooling diagnostics, and route
    /// guidance. It uses no Canvas or UI prefab, so it remains limited to Passengers_Miguel.
    /// </summary>
    [DisallowMultipleComponent]
    public class PassengerHUD : MonoBehaviour
    {
        public static PassengerHUD Instance { get; private set; }

        [Tooltip("The tricycle that owns this scene's passenger data and fare money.")]
        public TricyclePassengerHandler handler;
        [Tooltip("Used to display active and pooled physical passenger counts.")]
        public PassengerSpawner spawner;

        [Header("Readability")]
        [Tooltip("Scales the complete OnGUI passenger interface. The default is deliberately large enough for the device simulator and a phone-sized display.")]
        [Range(1f, 3f)] public float uiScale = 1.8f;

        [Header("Clean screen [Story]")]
        [Tooltip("One small button per action (Accept / Drop off) instead of the big boxes. Untick for the old prompts.")]
        public bool compactPrompts = true;
        [Tooltip("Seconds a message ('Dropped off at Market. +30') stays on screen. 0 = forever (old behaviour).")]
        [Min(0f)] public float messageSeconds = 4f;
        [Tooltip("Distance of the message from the top of the screen (leaves room for the DEV button).")]
        [Min(0f)] public float messageTop = 40f;

        private void Awake()
        {
            if (!Passenger.IsPassengersMiguelScene)
            {
                enabled = false;
                return;
            }

            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("Only one PassengerHUD should exist in Passengers_Miguel.", this);
                enabled = false;
                return;
            }

            Instance = this;
        }

        private void Start()
        {
            if (handler == null) handler = FindFirstObjectByType<TricyclePassengerHandler>();
            if (spawner == null) spawner = FindFirstObjectByType<PassengerSpawner>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnGUI()
        {
            if (!Passenger.IsPassengersMiguelScene || handler == null) return;

            float scale = Mathf.Clamp(uiScale, 1f, 3f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            // [Story] The service panel is a debug panel (DevOverlay switches it). The prompts hide while
            // a dialogue is open, and when a uGUI InteractButtonUI does the job instead.
            if (HudFlags.ShowPassengerServicePanel) DrawServicePanel();
            if (!handler.InteractionLocked && !HudFlags.HasInteractButton)
            {
                if (compactPrompts)
                {
                    DrawCompactPrompts(scale);
                }
                else
                {
                    DrawAcceptPrompt(scale);
                    DrawDropOffPrompt(scale);
                }
            }
            DrawMessage(scale);

            // GUI.matrix is global for the current OnGUI event. Restoring it prevents this HUD
            // from unexpectedly changing the benchmark panel or any future IMGUI overlay.
            GUI.matrix = previousMatrix;
        }

        private void DrawServicePanel()
        {
            const float width = 400f;
            const float lineHeight = 23f;
            int riderCount = handler.RiderCount;
            float height = 135f + riderCount * lineHeight + (handler.HasRoute ? lineHeight * 2f : 0f);

            GUI.Box(new Rect(12f, 12f, width, height), "Passenger Service");
            GUI.Label(new Rect(24f, 40f, width - 24f, lineHeight), $"Money: {handler.money}");
            GUI.Label(new Rect(24f, 63f, width - 24f, lineHeight),
                $"Riders: {handler.RiderCount}/{Mathf.Max(0, handler.capacity)}");

            string poolText = spawner != null
                ? $"Physical NPCs — active: {spawner.ActiveCount}/{Mathf.Max(0, spawner.maxActive)}, pooled: {spawner.PooledCount}"
                : "Physical NPCs — spawner not assigned";
            GUI.Label(new Rect(24f, 86f, width - 24f, lineHeight), poolText);

            GUI.Label(new Rect(24f, 109f, width - 24f, lineHeight),
                $"Remaining Passenger Fares: ₱{handler.TotalRiderFare}");

            float y = 132f;
            for (int index = 0; index < riderCount; index++)
            {
                PassengerRideData rider = handler.Riders[index];
                if (rider == null) continue;
                GUI.Label(new Rect(24f, y, width - 24f, lineHeight),
                    $"{(string.IsNullOrEmpty(rider.RiderName) ? "Riding" : rider.RiderName)} -> {DisplayName(rider.Destination)} ({rider.Fare})"); // [Story] shows the story character's name
                y += lineHeight;
            }

            if (handler.HasRoute)
            {
                string next = handler.HasNextWaypoint
                    ? $"({handler.NextWaypoint.x:0.0}, {handler.NextWaypoint.y:0.0})"
                    : "final road node reached";
                GUI.Label(new Rect(24f, y, width - 24f, lineHeight),
                    $"Route: {DisplayName(handler.RouteDestination)} | next: {next}");
                y += lineHeight;
                GUI.Label(new Rect(24f, y, width - 24f, lineHeight),
                    $"Remaining road guidance: {handler.RemainingRouteDistance:0.0} units");
            }
        }

        private void DrawAcceptPrompt(float scale)
        {
            Passenger passenger = handler.CurrentAcceptPassenger;
            if (passenger == null) return;

            const float width = 340f;
            const float height = 128f;
            float logicalScreenWidth = Screen.width / scale;
            float logicalScreenHeight = Screen.height / scale;
            Rect prompt = new Rect(
                (logicalScreenWidth - width) * 0.5f,
                logicalScreenHeight - height - 22f,
                width,
                height);
            GUI.Box(prompt, "Passenger Pickup");

            string kind = passenger.IsHailPassenger ? "Hail" : "Terminal";
            GUI.Label(new Rect(prompt.x + 14f, prompt.y + 29f, width - 28f, 22f),
                $"{kind}: {DisplayName(passenger.destination)} — fare {passenger.fare}");

            string blocker = handler.GetAcceptBlocker(passenger);
            string helperText = string.IsNullOrEmpty(blocker)
                ? "Press E or click Accept Ride."
                : blocker;
            GUI.Label(new Rect(prompt.x + 14f, prompt.y + 53f, width - 28f, 22f), helperText);

            if (GUI.Button(new Rect(prompt.x + 88f, prompt.y + 81f, 164f, 30f), "Accept Ride (E)"))
                handler.TryAcceptCurrentPassenger();
        }

        private static string DisplayName(Destination destination)
        {
            return destination != null ? destination.displayName : "Unknown destination";
        }

        private void DrawDropOffPrompt(float scale)
        {
            Destination stop = handler.CurrentDropOffDestination;
            if (stop == null) return;

            const float width = 340f, height = 128f;
            float sw = Screen.width / scale, sh = Screen.height / scale;
            // Sits above the pickup prompt so they never overlap.
            Rect r = new Rect((sw - width) * 0.5f, sh - height * 2f - 30f, width, height);
            GUI.Box(r, "Drop Off");

            bool tooFast = handler.CurrentSpeed > handler.maxDropOffSpeed;
            GUI.Label(new Rect(r.x + 14f, r.y + 29f, width - 28f, 22f), $"Arrived: {stop.displayName}");
            GUI.Label(new Rect(r.x + 14f, r.y + 53f, width - 28f, 22f),
                tooFast ? $"Slow down: {handler.CurrentSpeed:0.0} / max {handler.maxDropOffSpeed:0.0}"
                        : "Press E or tap Drop Off.");
            if (GUI.Button(new Rect(r.x + 88f, r.y + 81f, 164f, 30f), "Drop Off (E)"))
                handler.TryDropOff();
        }

        private void DrawMessage(float scale)
        {
            string msg = handler.LastInteractionMessage;
            if (string.IsNullOrEmpty(msg)) return;

            // [Story] Toast: visible for messageSeconds, fading out over the last half second.
            float alpha = 1f;
            if (messageSeconds > 0f)
            {
                float age = Time.unscaledTime - handler.LastInteractionMessageTime;
                if (age > messageSeconds) return;
                alpha = Mathf.Clamp01((messageSeconds - age) / 0.5f);
            }

            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            float sw = Screen.width / scale;
            GUI.Box(new Rect((sw - 520f) * 0.5f, messageTop, 520f, 28f), msg);
            GUI.color = previous;
        }

        /// <summary>[Story] One button per action, stacked at the bottom centre. Same rules as the big prompts.</summary>
        private void DrawCompactPrompts(float scale)
        {
            const float width = 380f;
            const float height = 40f;
            float sw = Screen.width / scale, sh = Screen.height / scale;
            float y = sh - height - 22f;

            Destination stop = handler.CurrentDropOffDestination;
            if (stop != null)
            {
                Rect r = new Rect((sw - width) * 0.5f, y, width, height);
                if (handler.CurrentSpeed > handler.maxDropOffSpeed)
                    GUI.Box(r, $"Slow down to drop off at {stop.displayName}");
                else if (GUI.Button(r, $"Drop off at {stop.displayName}   [E]"))
                    handler.TryDropOff();
                y -= height + 8f;
            }

            Passenger passenger = handler.CurrentAcceptPassenger;
            if (passenger != null)
            {
                Rect r = new Rect((sw - width) * 0.5f, y, width, height);
                string blocker = handler.GetAcceptBlocker(passenger);
                if (!string.IsNullOrEmpty(blocker))
                    GUI.Box(r, blocker);
                else if (GUI.Button(r, $"Accept ride: {DisplayName(passenger.destination)} (P{passenger.fare})   [E]"))
                    handler.TryAcceptCurrentPassenger();
            }
        }
    }
}
