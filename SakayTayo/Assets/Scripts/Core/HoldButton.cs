using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SakayTayo.Vehicle
{
    /// <summary>
    /// A uGUI button that reports "is the finger down right now?" (the normal Button only reports clicks).
    /// Works with multi-touch, so steering and gas can be held at the same time.
    /// Mary can restyle the Image freely; this script only tints it while pressed.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private Color pressedTint = new Color(0.8f, 0.8f, 0.8f, 1f);

        private Graphic graphic;
        private Color normalColor;

        public bool IsHeld { get; private set; }

        private void Awake()
        {
            graphic = GetComponent<Graphic>();
            normalColor = graphic.color;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            if (graphic != null) graphic.color = normalColor * pressedTint;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void Release()
        {
            IsHeld = false;
            if (graphic != null) graphic.color = normalColor;
        }
    }
}
