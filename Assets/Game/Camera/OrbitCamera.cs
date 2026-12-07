using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mothership.Game
{
    /// <summary>Placeholder orbit camera: right-drag orbits, the wheel zooms, W A S D pan on the plane along the view
    /// (faster when zoomed out). It can follow a moving point until the player pans or it is told to look elsewhere.
    /// Not the final control scheme.</summary>
    public sealed class OrbitCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 target = Vector3.zero;
        [SerializeField] private float distance = 9000f;
        [SerializeField] private float minDistance = 300f;
        [SerializeField] private float maxDistance = 30000f;
        [SerializeField] private float yaw = 30f;
        [SerializeField] private float pitch = 35f;
        [SerializeField] private float orbitSpeed = 0.2f;
        [Tooltip("Panning speed per second, as a share of the camera's distance.")]
        [SerializeField] private float panSpeed = 0.8f;

        private Func<Vector3?> _follow;

        /// <summary>Orbits around this point from now on (and stops following).</summary>
        public void Focus(Vector3 point)
        {
            _follow = null;
            target = point;
        }

        public Vector3 Target => target;

        /// <summary>Whether the camera follows a point (see <see cref="Follow"/>).</summary>
        public bool IsFollowing => _follow != null;

        /// <summary>Keeps the camera on <paramref name="position"/>, read every frame, until it returns null, the
        /// player pans, or the camera is focused or placed elsewhere.</summary>
        public void Follow(Func<Vector3?> position)
        {
            _follow = position;
            KeepFollowing();
        }

        /// <summary>Moves the target on the plane: x to the view's right, y to its front, for
        /// <paramref name="seconds"/>; this stops following.</summary>
        public void Pan(Vector2 direction, float seconds)
        {
            if (direction == Vector2.zero)
            {
                return;
            }

            _follow = null;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var move = turn * new Vector3(direction.x, 0f, direction.y);
            target += move.normalized * (panSpeed * distance * seconds);
        }

        /// <summary>Places the camera at once (scripted showcases); the distance is clamped to the zoom limits.</summary>
        public void Set(Vector3 point, float newDistance, float newYaw, float newPitch)
        {
            _follow = null;
            target = point;
            distance = Mathf.Clamp(newDistance, minDistance, maxDistance);
            yaw = newYaw;
            pitch = Mathf.Clamp(newPitch, -85f, 85f);
        }

        private void LateUpdate()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    yaw += delta.x * orbitSpeed;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSpeed, -85f, 85f);
                }

                var scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    distance = Mathf.Clamp(distance * Mathf.Pow(0.9f, Mathf.Sign(scroll)), minDistance, maxDistance);
                }
            }

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                var direction = new Vector2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                Pan(direction, Time.unscaledDeltaTime);
            }

            KeepFollowing();
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(target + rotation * new Vector3(0f, 0f, -distance), rotation);
        }

        private void KeepFollowing()
        {
            if (_follow == null)
            {
                return;
            }

            var point = _follow();
            if (point.HasValue)
            {
                target = point.Value;
            }
            else
            {
                _follow = null; // the followed thing is gone
            }
        }
    }
}
