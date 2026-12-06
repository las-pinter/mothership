using UnityEngine;
using UnityEngine.InputSystem;

namespace Mothership.Game
{
    /// <summary>Placeholder orbit camera: right-drag orbits, the wheel zooms. Not the final control scheme.</summary>
    public sealed class OrbitCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 target = Vector3.zero;
        [SerializeField] private float distance = 9000f;
        [SerializeField] private float minDistance = 300f;
        [SerializeField] private float maxDistance = 30000f;
        [SerializeField] private float yaw = 30f;
        [SerializeField] private float pitch = 35f;
        [SerializeField] private float orbitSpeed = 0.2f;

        /// <summary>Orbits around this point from now on.</summary>
        public void Focus(Vector3 point) => target = point;

        public Vector3 Target => target;

        /// <summary>Places the camera at once (scripted showcases); the distance is clamped to the zoom limits.</summary>
        public void Set(Vector3 point, float newDistance, float newYaw, float newPitch)
        {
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

            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(target + rotation * new Vector3(0f, 0f, -distance), rotation);
        }
    }
}
