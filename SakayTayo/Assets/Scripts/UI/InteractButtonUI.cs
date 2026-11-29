using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SakayTayo.Passengers;
using SakayTayo.Story;

namespace SakayTayo.UI
{
    /// <summary>
    /// OPTIONAL. One uGUI button (in your own art style) that does whatever E would do right now:
    ///   drop off the rider at this destination  ->  "BABA: Market"
    ///   pick up the story character next to you ->  "SAKAY: Aling Nena"
    ///   accept a random hailing passenger       ->  "ACCEPT: School"
    /// It hides when there is nothing to do, and greys out with the reason ("SLOW DOWN") when blocked.
    /// While this is in the scene, the OnGUI prompt buttons of PassengerHUD and StoryHUD are not drawn.
    /// Put the script on the HUD canvas (or on the button itself; both work).
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractButtonUI : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text label;
        [Tooltip("What to show/hide. Empty = the button's own object.")]
        [SerializeField] private GameObject root;

        [Header("Labels ({0} = name / place)")]
        [SerializeField] private string dropOffFormat = "BABA: {0}";
        [SerializeField] private string storyPickupFormat = "SAKAY: {0}";
        [SerializeField] private string acceptFormat = "ACCEPT: {0}";
        [SerializeField] private string slowDownText = "SLOW DOWN";
        [SerializeField] private string fullText = "FULL";
        [SerializeField, Min(0.02f)] private float refreshSeconds = 0.1f;

        private enum Action { None, DropOff, StoryPickup, Accept }

        private TricyclePassengerHandler handler;
        private StoryRideDirector director;
        private float nextRefresh;
        private bool listening;

        private void OnEnable()
        {
            HudFlags.RegisterInteractButton(this, true);
            if (button != null && !listening)
            {
                listening = true;
                button.onClick.AddListener(OnClick);
            }
        }

        private void OnDisable()
        {
            HudFlags.RegisterInteractButton(this, false);
            if (button != null && listening)
            {
                listening = false;
                button.onClick.RemoveListener(OnClick);
            }
        }

        private void Start()
        {
            handler = FindFirstObjectByType<TricyclePassengerHandler>();
            director = FindFirstObjectByType<StoryRideDirector>();
            if (root == null && button != null) root = button.gameObject;
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshSeconds;
            Refresh();
        }

        private Action Current(out string text, out bool blocked)
        {
            text = "";
            blocked = false;
            if (handler == null || !handler.isActiveAndEnabled || handler.InteractionLocked || Time.timeScale <= 0f) return Action.None;

            Destination stop = handler.CurrentDropOffDestination;
            if (stop != null)
            {
                blocked = handler.CurrentSpeed > handler.maxDropOffSpeed;
                text = blocked ? slowDownText : string.Format(dropOffFormat, stop.displayName);
                return Action.DropOff;
            }

            if (director != null && director.isActiveAndEnabled && director.CurrentCandidate != null)
            {
                string blocker = director.GetPickupBlocker();
                blocked = !string.IsNullOrEmpty(blocker);
                text = blocked ? (handler.RiderCount >= handler.capacity ? fullText : slowDownText)
                               : string.Format(storyPickupFormat, director.CurrentCandidate.Name);
                return Action.StoryPickup;
            }

            Passenger passenger = handler.CurrentAcceptPassenger;
            if (passenger != null)
            {
                string blocker = handler.GetAcceptBlocker(passenger);
                blocked = !string.IsNullOrEmpty(blocker);
                text = blocked ? (handler.RiderCount >= handler.capacity ? fullText : slowDownText)
                               : string.Format(acceptFormat, passenger.destination != null ? passenger.destination.displayName : "?");
                return Action.Accept;
            }

            return Action.None;
        }

        private void Refresh()
        {
            Action action = Current(out string text, out bool blocked);
            UiShow.Set(this, root, action != Action.None);
            if (action == Action.None) return;
            UiShow.SetText(label, text);
            if (button != null) button.interactable = !blocked;
        }

        private void OnClick()
        {
            if (handler == null || handler.InteractionLocked) return;
            // Same order as pressing E: drop-off, then story pickup, then random passenger.
            if (handler.TryDropOff()) { Refresh(); return; }
            if (director != null && director.isActiveAndEnabled && director.TryPickupFromButton()) { Refresh(); return; }
            handler.TryAcceptCurrentPassenger();
            Refresh();
        }
    }
}
