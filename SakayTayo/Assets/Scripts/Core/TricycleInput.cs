using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Collects driving input from keyboard (for testing in the editor) and from the on-screen
    /// touch controls (MobileDriveControls). The controller only ever reads Steer/Throttle/Brake,
    /// so AI drivers or replays can reuse the same controller by writing to this component.
    /// </summary>
    [DisallowMultipleComponent]
    public class TricycleInput : MonoBehaviour
    {
        [SerializeField] private bool useKeyboard = true;

        /// <summary>Written by MobileDriveControls (or any other source).</summary>
        [HideInInspector] public float MobileSteer;
        [HideInInspector] public float MobileThrottle;
        [HideInInspector] public float MobileBrake;

        private bool locked;

        /// <summary>-1 (left) .. +1 (right).</summary>
        public float Steer { get; private set; }
        /// <summary>0..1</summary>
        public float Throttle { get; private set; }
        /// <summary>0..1. Brakes while rolling forward, reverses once stopped.</summary>
        public float Brake { get; private set; }

        public bool IsLocked => locked;

        /// <summary>Lock driving during dialogue, cutscenes, menus. Outputs read as zero while locked.</summary>
        public void SetLocked(bool value)
        {
            locked = value;
            if (locked)
            {
                Steer = 0f;
                Throttle = 0f;
                Brake = 0f;
            }
        }

        private void Update()
        {
            if (locked) return;

            float kSteer = 0f, kThrottle = 0f, kBrake = 0f;

            if (useKeyboard)
                ReadKeyboard(out kSteer, out kThrottle, out kBrake);

            Steer = Mathf.Clamp(kSteer + MobileSteer, -1f, 1f);
            Throttle = Mathf.Clamp01(Mathf.Max(kThrottle, MobileThrottle));
            Brake = Mathf.Clamp01(Mathf.Max(kBrake, MobileBrake));
        }

        private static void ReadKeyboard(out float steer, out float throttle, out float brake)
        {
            steer = 0f;
            throttle = 0f;
            brake = 0f;

#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed || kb.spaceKey.isPressed) brake = 1f;
#else
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) steer -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) steer += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) throttle = 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.Space)) brake = 1f;
#endif
        }
    }
}
