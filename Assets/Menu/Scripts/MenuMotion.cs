using UnityEngine;

namespace Coin.Menu
{
    internal static class MenuMotion
    {
        internal static float Ease(float progress) => Mathf.SmoothStep(0f, 1f, progress);

        internal static void SamplePage(CanvasGroup page, Vector2 slide, float visibility)
        {
            page.alpha = visibility;
            ((RectTransform)page.transform).anchoredPosition = slide * (1f - visibility);
        }

        internal static void EnableInput(CanvasGroup page, bool enabled)
        {
            page.interactable = enabled;
            page.blocksRaycasts = enabled;
        }
    }

    internal struct MenuScaleMotion
    {
        private const float PressDuration = 0.06f;
        private const float ReleaseDuration = 0.10f;
        private const float PressedScale = 0.965f;

        private float hover;
        private float press;

        internal float Sample(bool highlighted, bool pressed, float hoverScale, float deltaTime)
        {
            hover = Mathf.MoveTowards(hover, highlighted ? 1f : 0f, deltaTime / ReleaseDuration);
            float duration = pressed ? PressDuration : ReleaseDuration;
            press = Mathf.MoveTowards(press, pressed ? 1f : 0f, deltaTime / duration);
            float restingScale = Mathf.Lerp(1f, hoverScale, MenuMotion.Ease(hover));
            return Mathf.Lerp(restingScale, PressedScale, MenuMotion.Ease(press));
        }
    }
}
