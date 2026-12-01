using UnityEngine;

namespace Coin.Menu
{
    public sealed class MenuNavigation : MonoBehaviour
    {
        private MenuOption focused;
        private MenuOption hovered;
        private MenuOption highlighted;
        private bool showNavigationFocus;

        internal void Focus(MenuOption option, bool fromNavigation)
        {
            focused = option;
            if (fromNavigation)
            {
                showNavigationFocus = true;
                hovered = null;
            }

            RefreshHighlight();
        }

        internal void Navigate()
        {
            showNavigationFocus = true;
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
            showNavigationFocus = false;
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
            var next = showNavigationFocus ? focused : hovered;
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
