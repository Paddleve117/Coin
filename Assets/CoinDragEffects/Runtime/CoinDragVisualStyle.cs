using UnityEngine;

namespace Coin.DragEffects
{
    /// <summary>
    /// Shared visual configuration asset for <see cref="CoinDragVisuals"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Coin/Drag Effects/Visual Style", fileName = "CoinDragVisualStyle")]
    public sealed class CoinDragVisualStyle : ScriptableObject
    {
        [Header("Shader Materials")]
        public Material selectionRingMaterial;
        public Material clickPointMaterial;
        public Material backEdgeMarkerMaterial;
        public Material pullbackLineMaterial;
        public Material deadzoneRingMaterial;
        public Material predictionRibbonMaterial;

        [Header("Coin Geometry Fallback")]
        [Min(0.05f)] public float defaultCoinRadius = 0.46f;
        [Min(0.005f)] public float defaultCoinHalfHeight = 0.09f;

        [Header("Plane Adhesion Offsets (World Units)")]
        [Min(0.0005f)] public float selectionHeightOffset = 0.004f;
        [Min(0.0005f)] public float deadzoneHeightOffset = 0.0045f;
        [Min(0.0005f)] public float predictionHeightOffset = 0.0055f;
        [Min(0.0005f)] public float pullbackHeightOffset = 0.0065f;
        [Min(0.0005f)] public float pointHeightOffset = 0.0095f;
        [Min(0.0005f)] public float backEdgeHeightOffset = 0.010f;

        [Header("Selection Ring")]
        [Range(0.5f, 0.95f)] public float selectionInnerNormalizedRadius = 0.78f;

        [Header("Point P & Back-Edge E_back")]
        [Min(0.01f)] public float clickPointWorldRadius = 0.078f;
        [Min(0.01f)] public float backEdgeWorldRadius = 0.072f;

        [Header("Pullback Segmented Charge Line")]
        [Min(0.02f)] public float pullbackMinLength = 0.14f;
        [Min(0.05f)] public float pullbackMaxLength = 1.45f;
        [Min(0.01f)] public float pullbackRibbonHalfWidth = 0.072f;

        [Header("Dynamic Deadzone Dashed Ring")]
        [Tooltip("Ring starts fading in when cursor distance < deadzoneRadius * revealFactor.")]
        [Min(1.1f)] public float deadzoneRevealFactor = 2.6f;
        [Tooltip("Starting normalized ring radius (relative to deadzoneRadius) at outer reveal boundary.")]
        [Range(0.2f, 0.95f)] public float deadzoneMinRadiusRatio = 0.46f;
        [Range(0.3f, 0.95f)] public float deadzoneNormalizedRingRadius = 0.86f;

        [Header("1/3 Motion Prediction Ribbon")]
        [Min(0.01f)] public float predictionRibbonHalfWidth = 0.075f;
        [Min(0.02f)] public float predictionArrowLength = 0.21f;
        [Min(0.02f)] public float predictionArrowHalfWidth = 0.115f;
        [Range(0f, 0.9f)] public float predictionArrowOverlapRatio = 0.65f;
        [Min(0.01f)] public float predictionMinLengthToShow = 0.05f;
    }
}
