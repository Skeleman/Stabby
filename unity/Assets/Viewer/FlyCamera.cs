using UnityEngine;
using UnityEngine.InputSystem;

namespace Stabby.Viewer
{
    public sealed class FlyCamera : MonoBehaviour
    {
        public float Speed = 300f;
        float yaw, pitch;

        void Start()
        {
            var e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180 ? e.x - 360 : e.x;
        }

        void Update()
        {
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse == null || kb == null) return;
            if (mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue() * 0.1f;
                yaw += d.x * 3f;
                pitch = Mathf.Clamp(pitch - d.y * 3f, -89f, 89f);
            }
            transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            Speed = Mathf.Clamp(Speed * (1f + mouse.scroll.ReadValue().y / 120f * 0.1f), 5f, 20000f);
            float s = Speed * (kb.leftShiftKey.isPressed ? 10f : 1f) * Time.deltaTime;
            float up = (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
            float right = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            float fwd = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            transform.position += transform.rotation * new Vector3(right, up, fwd) * s;
        }
    }
}
