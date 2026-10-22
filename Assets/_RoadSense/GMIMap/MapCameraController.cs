using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Simple map camera: drag to pan, scroll to zoom, Q/E to rotate.
/// Attach to a camera angled top-down.
/// </summary>
public class MapCameraController : MonoBehaviour
{
    public float panSpeed = 1.2f;
    public float zoomSpeed = 60f;
    public float minZoom = 60f, maxZoom = 1200f;
    public float rotateSpeed = 4f;

    private Camera cam;
    private Vector2 lastMouse;

    void Start()
    {
        cam = GetComponent<Camera>();
        transform.position = new Vector3(0, 400, -350);
        transform.rotation = Quaternion.Euler(65, 0, 0);
    }

    void Update()
    {
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        if (mouse == null) return;

        Vector2 mousePosition = mouse.position.ReadValue();
        if (mouse.leftButton.isPressed || mouse.middleButton.isPressed)
        {
            Vector2 delta = mousePosition - lastMouse;
            float scale = transform.position.y * 0.0015f * panSpeed;
            transform.position -= new Vector3(delta.x * scale, 0f, delta.y * scale);
        }

        if (keyboard != null)
        {
            if (keyboard.qKey.isPressed) transform.RotateAround(transform.position + transform.forward * 300f, Vector3.up, rotateSpeed * Time.deltaTime * 30f);
            if (keyboard.eKey.isPressed) transform.RotateAround(transform.position + transform.forward * 300f, Vector3.up, -rotateSpeed * Time.deltaTime * 30f);
        }

        float scroll = mouse.scroll.ReadValue().y / 120f;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            Vector3 pos = transform.position;
            pos.y = Mathf.Clamp(pos.y - scroll * zoomSpeed, minZoom, maxZoom);
            transform.position = pos;
        }

        lastMouse = mousePosition;
    }
}
