using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Coin.Menu
{
    [RequireComponent(typeof(Selectable))]
    public sealed class MenuOption : MonoBehaviour,
        IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler,
        IMoveHandler, ISubmitHandler
    {
        private const float PressDuration = 0.06f;

        [SerializeField] private MenuNavigation menu;
        [SerializeField] private Image highlight;
        [SerializeField] private Image arrow;
        [SerializeField] private Text label;
        [SerializeField] private Font highlightedFont;
        [SerializeField] private Color normalText;
        [SerializeField] private Color highlightedText;

        private Font normalFont;
        private Button button;
        private Vector3 normalHighlightScale;
        private int? pressedPointer;
        private InputAction pressedSubmit;
        private float pressUntil;
        private MenuScaleMotion motion;

        internal void Configure(MenuNavigation navigation, Image background, Image indicator, Text title,
            Font boldFont, Color normalColor, Color highlightedColor)
        {
            menu = navigation;
            highlight = background;
            arrow = indicator;
            label = title;
            highlightedFont = boldFont;
            normalText = normalColor;
            highlightedText = highlightedColor;
        }

        private void Awake()
        {
            normalFont = label.font;
            button = GetComponent<Button>();
            normalHighlightScale = highlight.rectTransform.localScale;
            ShowHighlight(false);
        }

        public void OnPointerEnter(PointerEventData eventData) => menu.Hover(this);

        public void OnPointerMove(PointerEventData eventData) => menu.Hover(this);

        public void OnPointerExit(PointerEventData eventData)
        {
            menu.Unhover(this);
            if (pressedPointer == eventData.pointerId)
            {
                pressedPointer = null;
                pressUntil = 0;
            }
        }

        public void OnSelect(BaseEventData eventData) => menu.Focus(this, eventData is AxisEventData);

        public void OnDeselect(BaseEventData eventData) => menu.Unfocus(this);

        public void OnMove(AxisEventData eventData) => menu.Navigate();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            menu.Hover(this);
            if (button == null || !button.IsInteractable())
                return;

            pressedPointer = eventData.pointerId;
            BeginPress();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && pressedPointer == eventData.pointerId)
                pressedPointer = null;
        }

        public void OnSubmit(BaseEventData eventData)
        {
            menu.Navigate();
            if (button == null || !button.IsInteractable())
                return;

            if (eventData.currentInputModule is InputSystemUIInputModule inputModule)
                pressedSubmit = inputModule.submit?.action;
            BeginPress();
        }

        private void BeginPress() => pressUntil = Time.unscaledTime + PressDuration;

        private void LateUpdate()
        {
            if (pressedSubmit != null && !pressedSubmit.IsPressed())
                pressedSubmit = null;

            bool pressed = pressedPointer.HasValue || pressedSubmit != null || Time.unscaledTime < pressUntil;
            float scale = motion.Sample(false, pressed, 1f, Time.unscaledDeltaTime);
            highlight.rectTransform.localScale = normalHighlightScale * scale;
        }

        private void OnDisable()
        {
            if (menu != null)
            {
                menu.Unhover(this);
                menu.Unfocus(this);
            }

            pressedPointer = null;
            pressedSubmit = null;
            pressUntil = 0f;
            motion = default;
            highlight.rectTransform.localScale = normalHighlightScale;
        }

        internal void ShowHighlight(bool visible)
        {
            highlight.enabled = visible;
            arrow.enabled = visible;
            label.font = visible ? highlightedFont : normalFont;
            label.color = visible ? highlightedText : normalText;
        }
    }
}
