using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Coin.Menu
{
    [RequireComponent(typeof(Button))]
    internal sealed class MenuButtonMotion : MonoBehaviour,
        IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler, IMoveHandler, ISubmitHandler
    {
        private Button button;
        private RectTransform visual;
        private Image fill;
        private Color normalColor;
        private Color highlightedColor;
        private float hoverScale;
        private bool hovered;
        private bool focusedByNavigation;
        private int? pressedPointer;
        private InputAction pressedSubmit;
        private float submitUntil;
        private MenuScaleMotion motion;

        internal void Configure(RectTransform target, Image background, Color highlight, float scale)
        {
            button = GetComponent<Button>();
            visual = target;
            fill = background;
            normalColor = fill.color;
            highlightedColor = highlight;
            hoverScale = scale;
        }

        public void OnPointerEnter(PointerEventData eventData) => OnPointerMove(eventData);

        public void OnPointerMove(PointerEventData eventData)
        {
            hovered = true;
            focusedByNavigation = false;
        }

        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !button.IsInteractable())
                return;

            OnPointerMove(eventData);
            pressedPointer = eventData.pointerId;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && pressedPointer == eventData.pointerId)
                pressedPointer = null;
        }

        public void OnSelect(BaseEventData eventData) => focusedByNavigation = eventData is AxisEventData;

        public void OnDeselect(BaseEventData eventData)
        {
            focusedByNavigation = false;
            pressedSubmit = null;
            submitUntil = 0;
        }

        public void OnMove(AxisEventData eventData)
        {
            focusedByNavigation = EventSystem.current.currentSelectedGameObject == gameObject;
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (!button.IsInteractable())
                return;

            focusedByNavigation = true;
            if (eventData.currentInputModule is InputSystemUIInputModule inputModule)
                pressedSubmit = inputModule.submit?.action;

            submitUntil = Time.unscaledTime + 0.075f;
        }

        private void LateUpdate()
        {
            bool interactable = button.IsInteractable();
            bool highlighted = interactable && (hovered || focusedByNavigation);
            bool pressed = interactable && ((hovered && pressedPointer.HasValue)
                || (pressedSubmit != null && pressedSubmit.IsPressed()) || Time.unscaledTime < submitUntil);
            float scale = motion.Sample(highlighted, pressed, hoverScale, Time.unscaledDeltaTime);
            visual.localScale = Vector3.one * scale;
            fill.color = highlighted ? highlightedColor : normalColor;
        }

        private void OnDisable()
        {
            hovered = false;
            focusedByNavigation = false;
            pressedPointer = null;
            pressedSubmit = null;
            submitUntil = 0;
            motion = default;
            visual.localScale = Vector3.one;
            fill.color = normalColor;
        }
    }
}
