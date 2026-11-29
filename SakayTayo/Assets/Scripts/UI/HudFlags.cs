using System.Collections.Generic;
using UnityEngine;

namespace SakayTayo.UI
{
    /// <summary>
    /// Small shared switches between the debug OnGUI HUDs and the real (uGUI) HUD pieces.
    ///  - DevOverlay decides which debug panels are visible.
    ///  - When a uGUI piece exists in the scene (StoryObjectiveUI, DayRecapUI, InteractButtonUI), the
    ///    matching OnGUI fallback in StoryHUD / PassengerHUD turns itself off automatically.
    /// </summary>
    public static class HudFlags
    {
        /// <summary>PassengerHUD's "Passenger Service" panel (money, riders, pool counts, route). Debug only.</summary>
        public static bool ShowPassengerServicePanel = true;

        private static readonly List<Behaviour> objectivePanels = new List<Behaviour>();
        private static readonly List<Behaviour> recapPanels = new List<Behaviour>();
        private static readonly List<Behaviour> interactButtons = new List<Behaviour>();
        private static readonly List<Behaviour> setupWarnings = new List<Behaviour>();

        public static bool HasObjectivePanel => Any(objectivePanels);
        public static bool HasRecapPanel => Any(recapPanels);
        public static bool HasInteractButton => Any(interactButtons);
        public static bool HasSetupWarning => Any(setupWarnings);

        public static void RegisterObjectivePanel(Behaviour b, bool on) => Register(objectivePanels, b, on);
        public static void RegisterRecapPanel(Behaviour b, bool on) => Register(recapPanels, b, on);
        public static void RegisterInteractButton(Behaviour b, bool on) => Register(interactButtons, b, on);
        public static void RegisterSetupWarning(Behaviour b, bool on) => Register(setupWarnings, b, on);

        // Also correct when "Enter Play Mode Options" skips the domain reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ShowPassengerServicePanel = true;
            objectivePanels.Clear();
            recapPanels.Clear();
            interactButtons.Clear();
            setupWarnings.Clear();
        }

        private static void Register(List<Behaviour> list, Behaviour b, bool on)
        {
            if (b == null) return;
            list.Remove(b);
            if (on) list.Add(b);
        }

        private static bool Any(List<Behaviour> list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null) { list.RemoveAt(i); continue; }
                if (list[i].isActiveAndEnabled) return true;
            }
            return false;
        }
    }

    /// <summary>Show/hide helper for uGUI panels that works even if the script sits on the panel itself.</summary>
    public static class UiShow
    {
        public static void Set(Component owner, GameObject root, bool shown)
        {
            if (root == null) return;

            // Deactivating the object that runs the script would stop the script, so fade it instead.
            if (owner != null && owner.transform.IsChildOf(root.transform))
            {
                CanvasGroup group = root.GetComponent<CanvasGroup>();
                if (group == null) group = root.AddComponent<CanvasGroup>();
                group.alpha = shown ? 1f : 0f;
                group.interactable = shown;
                group.blocksRaycasts = shown;
                return;
            }

            if (root.activeSelf != shown) root.SetActive(shown);
        }

        /// <summary>Screen.safeArea (notch / punch hole safe) in OnGUI coordinates for a given GUI scale.</summary>
        public static Rect SafeAreaGui(float scale)
        {
            Rect s = Screen.safeArea;
            if (s.width <= 0f || s.height <= 0f) s = new Rect(0f, 0f, Screen.width, Screen.height);
            // Screen space has y up from the bottom; GUI has y down from the top.
            return new Rect(s.x / scale, (Screen.height - s.y - s.height) / scale, s.width / scale, s.height / scale);
        }

        public static void SetText(TMPro.TMP_Text label, string text)
        {
            if (label == null) return;
            if (label.text != text) label.text = text;
        }
    }
}
