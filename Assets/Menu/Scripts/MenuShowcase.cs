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

        [SerializeField] private Camera showcaseCamera;
        [SerializeField] private Transform spin;
        [SerializeField] private GameObject[] models;

        private int currentIndex;
        private double cycleStart;

        private void Start()
        {
            if (models.Length == 0)
            {
                enabled = false;
                return;
            }

            currentIndex = Random.Range(0, models.Length);
            for (int i = 0; i < models.Length; i++)
                models[i].SetActive(i == currentIndex);

            cycleStart = Time.unscaledTimeAsDouble - SlideSeconds;
            UpdatePose(0, 0);
        }

        private void LateUpdate()
        {
            double elapsed = Time.unscaledTimeAsDouble - cycleStart;

            if (models.Length == 1)
            {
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
            float aspect = showcaseCamera.aspect;
            showcaseCamera.orthographicSize = DesignOrthoSize * Mathf.Max(1, DesignAspect / aspect);

            float designWidth = Mathf.Min(1, DesignAspect / aspect);
            float designHeight = Mathf.Min(1, aspect / DesignAspect);
            var center = showcaseCamera.ViewportToWorldPoint(
                new Vector3(0.5f + 0.21f * designWidth, 0.5f + 0.075f * designHeight, 20));
            float rightEdge = showcaseCamera.ViewportToWorldPoint(new Vector3(1, 0.5f, 20)).x;
            center.x = Mathf.Lerp(center.x, rightEdge + TravelClearance, travel);
            transform.position = center;

            float degrees = Mathf.Repeat(spinTime * (360f / (float)SecondsPerTurn), 360f);
            spin.localRotation = Quaternion.Euler(0, degrees, 0);
        }
    }
}
