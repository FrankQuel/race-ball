using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RaceBall.Gameplay
{
    // Adapt the imported FreeLook rig to the project's active Input System backend.
#pragma warning disable CS0618
    public sealed class MarbleOrbitInput : MonoBehaviour, AxisState.IInputAxisProvider
#pragma warning restore CS0618
    {
        [SerializeField, Min(0f)] private float mouseScale = .09f;

        public float GetAxisValue(int axis)
        {
            if (Cursor.lockState != CursorLockMode.Locked)
                return 0f;

            Vector2 look = Mouse.current?.delta.ReadValue() * mouseScale ?? Vector2.zero;
            if (Gamepad.current != null)
                look += Gamepad.current.rightStick.ReadValue();

            return axis == 0 ? Mathf.Clamp(look.x, -1f, 1f) : Mathf.Clamp(look.y, -1f, 1f);
        }
    }
}
