using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Coin.Playground.Lighting
{
    /// <summary>Applies the DEA-571 soft-shadow and camera settings to explicitly bound Playground objects.</summary>
    [DisallowMultipleComponent]
    public sealed class PlaygroundImageQuality : MonoBehaviour
    {
        [SerializeField] private Camera[] cameras;
        [SerializeField] private Light sharedKey;
        [SerializeField] private Light galleryWarm;
        [SerializeField] private Light galleryCool;
        [SerializeField] private Light benchWarm;
        [SerializeField] private Light benchCool;

        private void Awake()
        {
            if (cameras != null)
            {
                foreach (var camera in cameras)
                {
                    if (!camera)
                        continue;
                    camera.allowDynamicResolution = false;
                    var data = camera.GetUniversalAdditionalCameraData();
                    data.renderPostProcessing = true;
                    data.renderShadows = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    data.antialiasingQuality = AntialiasingQuality.High;
                }
            }

            SetSoftShadow(sharedKey, 0.90f, 0.055f, 0.16f);
            SetSoftShadow(galleryWarm, 0.96f, 0.035f, 0.14f);
            SetSoftShadow(galleryCool, 0.76f, 0.045f, 0.17f);
            SetSoftShadow(benchWarm, 0.95f, 0.035f, 0.15f);
            SetSoftShadow(benchCool, 0.72f, 0.045f, 0.17f);
        }

        private static void SetSoftShadow(Light light, float strength, float bias, float normalBias)
        {
            if (!light)
                return;
            light.GetUniversalAdditionalLightData().usePipelineSettings = false;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = strength;
            light.shadowBias = bias;
            light.shadowNormalBias = normalBias;
        }
    }
}
