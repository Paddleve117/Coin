using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Coin.Menu
{
    [RequireComponent(typeof(Selectable))]
    public sealed class MenuOption : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        [SerializeField] private MenuNavigation menu;
        [SerializeField] private Image highlight;
        [SerializeField] private Image arrow;
        [SerializeField] private Text label;
        [SerializeField] private Font highlightedFont;
        [SerializeField] private Color normalText;
        [SerializeField] private Color highlightedText;

        private Font normalFont;

        private void Awake() => normalFont = label.font;

        public void OnPointerEnter(PointerEventData eventData) => menu.Hover(this);

        public void OnPointerExit(PointerEventData eventData) => menu.Unhover(this);

        public void OnSelect(BaseEventData eventData) => menu.Focus(this);

        public void OnDeselect(BaseEventData eventData) => menu.Unfocus(this);

        internal void ShowHighlight(bool visible)
        {
            highlight.enabled = visible;
            arrow.enabled = visible;
            label.font = visible ? highlightedFont : normalFont;
            label.color = visible ? highlightedText : normalText;
        }
    }
}
