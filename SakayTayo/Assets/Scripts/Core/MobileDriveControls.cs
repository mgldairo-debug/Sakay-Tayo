using UnityEngine;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// Bridges the four on-screen HoldButtons to TricycleInput.
    /// Layout: Left/Right on the left thumb, Brake/Gas on the right thumb.
    /// </summary>
    public class MobileDriveControls : MonoBehaviour
    {
        [SerializeField] private TricycleInput target;
        [SerializeField] private HoldButton leftButton;
        [SerializeField] private HoldButton rightButton;
        [SerializeField] private HoldButton gasButton;
        [SerializeField] private HoldButton brakeButton;

        public void Bind(TricycleInput input, HoldButton left, HoldButton right, HoldButton gas, HoldButton brake)
        {
            target = input;
            leftButton = left;
            rightButton = right;
            gasButton = gas;
            brakeButton = brake;
        }

        private void Update()
        {
            if (target == null) return;

            float steer = 0f;
            if (leftButton != null && leftButton.IsHeld) steer -= 1f;
            if (rightButton != null && rightButton.IsHeld) steer += 1f;

            target.MobileSteer = steer;
            target.MobileThrottle = gasButton != null && gasButton.IsHeld ? 1f : 0f;
            target.MobileBrake = brakeButton != null && brakeButton.IsHeld ? 1f : 0f;
        }

        private void OnDisable()
        {
            if (target == null) return;
            target.MobileSteer = 0f;
            target.MobileThrottle = 0f;
            target.MobileBrake = 0f;
        }
    }
}
