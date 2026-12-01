using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coin.Playground
{
    public sealed class PlaygroundViews : MonoBehaviour
    {
        [SerializeField] private Camera overview;
        [SerializeField] private Camera obverse;
        [SerializeField] private Camera reverse;
        [SerializeField] private Camera edge;
        [SerializeField] private Camera fracture;
        [SerializeField] private Transform coin20;
        [SerializeField, Min(0f)] private float degreesPerSecond = 56f;

        private Camera activeCamera;
        private Camera galleryCamera;
        private Quaternion displayRotation;
        private GUIStyle controlsStyle;
        private bool rotating;

        private void Awake()
        {
            displayRotation = coin20.localRotation;
            galleryCamera = overview;
            string[] args = Environment.GetCommandLineArgs();
            bool fractureRun = Array.IndexOf(args, "-fracture-verify") >= 0 ||
                Array.IndexOf(args, "-fracture-film") >= 0;
            Show(fractureRun ? fracture : galleryCamera);
            if (fractureRun)
                enabled = false;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame || keyboard.digit2Key.wasPressedThisFrame ||
                    keyboard.digit3Key.wasPressedThisFrame || keyboard.digit4Key.wasPressedThisFrame)
                    Show(fracture);
                else if (keyboard.tabKey.wasPressedThisFrame)
                    Show(activeCamera == fracture ? galleryCamera : fracture);
                else if (keyboard.f1Key.wasPressedThisFrame)
                    Show(overview);
                else if (keyboard.f2Key.wasPressedThisFrame)
                    Show(obverse);
                else if (keyboard.f3Key.wasPressedThisFrame)
                    Show(reverse);
                else if (keyboard.f4Key.wasPressedThisFrame)
                    Show(edge);
                else if (activeCamera == fracture && keyboard.escapeKey.wasPressedThisFrame)
                    Application.Quit();
                else if (activeCamera != fracture && keyboard.spaceKey.wasPressedThisFrame)
                {
                    rotating = !rotating;
                    if (!rotating)
                        coin20.localRotation = displayRotation;
                }
            }

            if (rotating && activeCamera != fracture)
                coin20.Rotate(Vector3.up, degreesPerSecond * Time.deltaTime, Space.World);
        }

        private void Show(Camera view)
        {
            overview.gameObject.SetActive(view == overview);
            obverse.gameObject.SetActive(view == obverse);
            reverse.gameObject.SetActive(view == reverse);
            edge.gameObject.SetActive(view == edge);
            fracture.gameObject.SetActive(view == fracture);
            activeCamera = view;
            if (view != fracture)
                galleryCamera = view;
        }

        private void OnGUI()
        {
            controlsStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * Screen.height / 1080f)),
                normal = { textColor = new Color(0.83f, 0.85f, 0.85f) }
            };
            float footerY = Screen.height * 0.946f;
            float footerHeight = Screen.height * 0.036f;
            if (activeCamera == fracture)
                GUI.Label(new Rect(Screen.width * 0.85f, Screen.height * 0.932f, Screen.width * 0.12f, footerHeight),
                    "Tab  Gallery", controlsStyle);
            else
                GUI.Label(new Rect(0, footerY, Screen.width, footerHeight),
                    "F1  Overview    F2  Obverse    F3  Reverse    F4  Edge    Space  Rotate 20    Tab  Fracture",
                    controlsStyle);
        }
    }
}
