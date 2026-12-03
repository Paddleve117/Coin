using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Coin.Drag
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CoinDragLauncher : MonoBehaviour
    {
        [SerializeField, Tooltip("Falls back to the active MainCamera if left empty.")]
        private Camera inputCamera;
        [SerializeField, Tooltip("Coin surface normal in the Rigidbody's local space.")]
        private Vector3 localPlaneNormal = Vector3.up;
        [SerializeField, Min(0f), Tooltip("World-space drag distance at or below which release cancels.")]
        private float deadZoneRadius = 0.025f;
        [SerializeField, Min(0.0001f), Tooltip("World-space drag distance at which pull reaches full strength.")]
        private float maxPullDistance = 0.25f;
        [SerializeField] private bool inputEnabled = true;

        private Rigidbody body;
        private InputAction click;
        private InputAction rightClick;
        private InputAction cancel;
        private Mouse dragMouse;
        private Camera dragCamera;
        private Plane dragPlane;
        private Vector3 pressPoint;
        private Vector3 localHitPoint;
        private Vector3 dragVector;
        private bool releasePending;
        private Vector2 releasePosition;

        public Camera InputCamera
        {
            get => inputCamera;
            set => inputCamera = value;
        }

        public bool CanInteract => inputEnabled && isActiveAndEnabled && click is { enabled: true };

        /// <summary>Submits one request after a valid release and after clearing the aim.</summary>
        public event Action<Rigidbody, CoinDragAim> LaunchRequested;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
        }

        private void OnEnable()
        {
            var actions = InputSystem.actions;
            click = actions?.FindAction("UI/Click");
            rightClick = actions?.FindAction("UI/RightClick");
            cancel = actions?.FindAction("UI/Cancel");
            if (click == null || rightClick == null || cancel == null)
            {
                click = null;
                Debug.LogError("CoinDragLauncher requires project-wide UI/Click, UI/RightClick and UI/Cancel actions.", this);
                return;
            }

            click.performed += OnLeftButton;
            rightClick.performed += OnRightButton;
            cancel.performed += OnEscape;
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        private void OnDisable()
        {
            ClearDrag();
            if (click == null)
                return;

            click.performed -= OnLeftButton;
            rightClick.performed -= OnRightButton;
            cancel.performed -= OnEscape;
            InputSystem.onDeviceChange -= OnDeviceChange;
            click = null;
        }

        public void SetInputEnabled(bool value)
        {
            inputEnabled = value;
            if (!value)
                ClearDrag();
        }

        /// <summary>Returns the current aim while a coin is held, including within the dead zone.</summary>
        public bool TryGetAim(out CoinDragAim aim)
        {
            if (dragMouse == null)
            {
                aim = default;
                return false;
            }

            aim = new CoinDragAim(transform.TransformPoint(localHitPoint), dragPlane.normal, dragVector,
                deadZoneRadius, maxPullDistance);
            return true;
        }

        private void OnLeftButton(InputAction.CallbackContext context)
        {
            if (context.control.device is not Mouse mouse || context.control != mouse.leftButton)
                return;

            if (context.ReadValueAsButton())
            {
                if (CanInteract && dragMouse == null && !mouse.rightButton.isPressed)
                    BeginDrag(mouse);
            }
            else if (mouse == dragMouse && !releasePending)
            {
                // Let right-click, Esc or loss of input cancel before submitting this release.
                releasePosition = mouse.position.ReadValue();
                releasePending = true;
            }
        }

        private void BeginDrag(Mouse mouse)
        {
            Camera camera = inputCamera != null ? inputCamera : Camera.main;
            Vector2 position = mouse.position.ReadValue();
            if (camera == null || !camera.isActiveAndEnabled || !camera.pixelRect.Contains(position))
                return;

            Ray ray = camera.ScreenPointToRay(position);
            var physicsScene = gameObject.scene.GetPhysicsScene();
            if (!physicsScene.Raycast(ray.origin, ray.direction, out RaycastHit hit, Mathf.Infinity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.rigidbody != body)
                return;

            Vector3 normal = transform.TransformDirection(localPlaneNormal.normalized);
            if (normal == Vector3.zero || Mathf.Approximately(Vector3.Dot(normal, ray.direction), 0f))
                return;

            pressPoint = hit.point;
            localHitPoint = transform.InverseTransformPoint(pressPoint);
            dragPlane = new Plane(normal, pressPoint);
            dragCamera = camera;
            dragMouse = mouse;
        }

        private void Update()
        {
            if (dragMouse == null)
                return;

            if (!CanInteract || dragCamera == null || !dragCamera.isActiveAndEnabled)
            {
                ClearDrag();
                return;
            }

            Vector2 position = releasePending ? releasePosition : dragMouse.position.ReadValue();
            Ray ray = dragCamera.ScreenPointToRay(position);
            if (!dragPlane.Raycast(ray, out float distance))
            {
                ClearDrag();
                return;
            }

            // Keep the pointer origin fixed even when the body moves independently.
            dragVector = ray.GetPoint(distance) - pressPoint;
            if (!releasePending)
                return;

            TryGetAim(out var aim);
            ClearDrag();
            if (!aim.IsInDeadZone)
                LaunchRequested?.Invoke(body, aim);
        }

        private void OnRightButton(InputAction.CallbackContext context)
        {
            if (dragMouse != null && context.control == dragMouse.rightButton && context.ReadValueAsButton())
                ClearDrag();
        }

        private void OnEscape(InputAction.CallbackContext context)
        {
            if (context.control.device is Keyboard keyboard && context.control == keyboard.escapeKey)
                ClearDrag();
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device == dragMouse && change is InputDeviceChange.Removed or InputDeviceChange.Disconnected
                    or InputDeviceChange.Disabled or InputDeviceChange.SoftReset or InputDeviceChange.HardReset)
                ClearDrag();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ClearDrag();
        }

        private void ClearDrag()
        {
            dragMouse = null;
            dragCamera = null;
            dragVector = Vector3.zero;
            releasePending = false;
        }
    }
}
