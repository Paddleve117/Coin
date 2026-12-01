using UnityEngine;

namespace Coin.Menu
{
    public sealed class MenuNavigation : MonoBehaviour
    {
        private MenuOption focused;
        private MenuOption hovered;
        private MenuOption highlighted;

        internal void Focus(MenuOption option)
        {
            focused = option;
            hovered = null;
            RefreshHighlight();
        }

        internal void Unfocus(MenuOption option)
        {
            if (focused != option)
                return;

            focused = null;
            RefreshHighlight();
        }

        internal void Hover(MenuOption option)
        {
            hovered = option;
            RefreshHighlight();
        }

        internal void Unhover(MenuOption option)
        {
            if (hovered != option)
                return;

            hovered = null;
            RefreshHighlight();
        }

        private void RefreshHighlight()
        {
            var next = hovered != null ? hovered : focused;
            if (highlighted == next)
                return;

            if (highlighted != null)
                highlighted.ShowHighlight(false);

            highlighted = next;
            if (highlighted != null)
                highlighted.ShowHighlight(true);
        }
    }
}
