using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerScript : MonoBehaviour
{
    [SerializeField] float sensitivity = 0.1f;
    [SerializeField] float minPitch = -89f;
    [SerializeField] float maxPitch = 89f;

    float yaw;
    float pitch;

    void Start()
    {
        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = euler.x > 180f ? euler.x - 360f : euler.x;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (Mouse.current == null) return;

        Vector2 delta = Mouse.current.delta.ReadValue() * sensitivity;

        yaw += delta.x;                                   // mouse X -> left/right rotation
        pitch = Mathf.Clamp(pitch - delta.y, minPitch, maxPitch); // mouse Y -> up/down rotation

        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }
}
