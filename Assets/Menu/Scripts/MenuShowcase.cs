using UnityEngine;

namespace Coin.Menu
{
    public sealed class MenuShowcase : MonoBehaviour
    {
        private const double SecondsPerTurn = 10;
        private const double HoldSeconds = 2 * SecondsPerTurn;
        private const double SlideSeconds = 1;
        private const double CycleSeconds = HoldSeconds + 2 * SlideSeconds;
        private const float DesignAspect = 1490f / 824f;
        private const float DesignOrthoSize = 5f;
        private const float TravelClearance = 5f;
        private static readonly Vector2 StartupCenter = new(0.71f, 0.575f);
        private static readonly Vector2 LobbyCenter = new(0.95f, 0.86f);

        [SerializeField] private Camera showcaseCamera;
        [SerializeField] private Transform spin;
        [SerializeField] private GameObject[] models;
        [SerializeField] private GameObject castle;

        private int currentIndex;
        private double cycleStart;
        private double renderedElapsed;
        private float renderedTravel;
        private Vector3 startupScale;
        private bool lobbyOwnsPose;
        private float lobbyBlend;
        private Quaternion capturedRotation;
        private Quaternion lobbyRotation;

        internal void TakeOver()
        {
            if (!isActiveAndEnabled)
                return;

            // Retain the last rendered pose, even if the carousel was about to swap.
            capturedRotation = spin.localRotation;
            lobbyRotation = models[currentIndex] == castle
                ? Quaternion.identity
                : Quaternion.Euler(27f, 32f, 4f);
            lobbyBlend = 0f;
            lobbyOwnsPose = true;
        }

        internal void SetLobbyBlend(float blend) => lobbyBlend = blend;

        internal void ResumeCarousel()
        {
            if (!lobbyOwnsPose)
                return;

            cycleStart = Time.unscaledTimeAsDouble - renderedElapsed;
            transform.localScale = startupScale;
            lobbyOwnsPose = false;
        }

        private void Start()
        {
            if (models.Length == 0)
            {
                enabled = false;
                return;
            }

            startupScale = transform.localScale;
            renderedElapsed = SlideSeconds;
            currentIndex = Random.Range(0, models.Length);
            for (int i = 0; i < models.Length; i++)
                models[i].SetActive(i == currentIndex);

            cycleStart = Time.unscaledTimeAsDouble - SlideSeconds;
            UpdatePose(0, 0);
        }

        private void LateUpdate()
        {
            if (lobbyOwnsPose)
            {
                UpdateLobbyPose();
                return;
            }

            double elapsed = Time.unscaledTimeAsDouble - cycleStart;

            if (models.Length == 1)
            {
                renderedElapsed = elapsed;
                UpdatePose((float)((elapsed - SlideSeconds) % SecondsPerTurn), 0);
                return;
            }

            if (elapsed >= CycleSeconds)
            {
                // The outgoing object is now offscreen. Swap there before entering.
                cycleStart += elapsed - elapsed % CycleSeconds;
                elapsed %= CycleSeconds;
                SelectOtherModel();
            }

            float spinTime = Mathf.Clamp((float)(elapsed - SlideSeconds), 0, (float)HoldSeconds);
            float travel = 0;
            if (elapsed < SlideSeconds)
                travel = 1 - Mathf.SmoothStep(0, 1, (float)(elapsed / SlideSeconds));
            else if (elapsed > SlideSeconds + HoldSeconds)
                travel = Mathf.SmoothStep(0, 1, (float)((elapsed - SlideSeconds - HoldSeconds) / SlideSeconds));

            renderedElapsed = elapsed;
            UpdatePose(spinTime, travel);
        }

        private void SelectOtherModel()
        {
            int offset = Random.Range(1, models.Length);
            models[currentIndex].SetActive(false);
            currentIndex = (currentIndex + offset) % models.Length;
            models[currentIndex].SetActive(true);
        }

        private void UpdatePose(float spinTime, float travel)
        {
            renderedTravel = travel;
            ConfigureProjection();
            transform.position = CarouselPosition(travel);
            float degrees = Mathf.Repeat(spinTime * (360f / (float)SecondsPerTurn), 360f);
            spin.localRotation = Quaternion.Euler(0, degrees, 0);
        }

        private void UpdateLobbyPose()
        {
            ConfigureProjection();
            Vector3 origin = CarouselPosition(renderedTravel);
            Vector3 corner = DesignPoint(LobbyCenter);
            float relativeScale = models[currentIndex] == castle ? 0.40f : 0.49f;
            transform.position = Vector3.Lerp(origin, corner, lobbyBlend);
            transform.localScale = startupScale * Mathf.Lerp(1f, relativeScale, lobbyBlend);
            spin.localRotation = Quaternion.Slerp(capturedRotation, lobbyRotation, lobbyBlend);
        }

        private void ConfigureProjection()
        {
            showcaseCamera.orthographicSize = DesignOrthoSize * Mathf.Max(1, DesignAspect / showcaseCamera.aspect);
        }

        private Vector3 CarouselPosition(float travel)
        {
            Vector3 center = DesignPoint(StartupCenter);
            float rightEdge = showcaseCamera.ViewportToWorldPoint(new Vector3(1, 0.5f, 20)).x;
            center.x = Mathf.Lerp(center.x, rightEdge + TravelClearance, travel);
            return center;
        }

        private Vector3 DesignPoint(Vector2 point)
        {
            float aspect = showcaseCamera.aspect;
            var design = new Vector2(Mathf.Min(1, DesignAspect / aspect), Mathf.Min(1, aspect / DesignAspect));
            Vector2 viewport = Vector2.one * 0.5f + Vector2.Scale(point - Vector2.one * 0.5f, design);
            return showcaseCamera.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, 20));
        }
    }
}
