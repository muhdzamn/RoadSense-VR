using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    /// <summary>C toggles chase / cockpit. Chase view avoids clipping with a sphere cast.</summary>
    [RequireComponent(typeof(Camera))]
    public class LearnerCamera : MonoBehaviour
    {
        public PlayerCar target;
        public Vector3 chaseOffset = new Vector3(0f, 2.4f, -6.5f);
        public Vector3 cockpitOffset = new Vector3(0.38f, 1.15f, 0.25f);   // right-hand drive (Malaysia)
        public bool cockpit;
        public float follow = 8f;

        Camera cam;
        void Awake() { cam = GetComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.fieldOfView = 62f; }

        void LateUpdate()
        {
            if (target == null) return;
            if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame) cockpit = !cockpit;
            Transform t = target.transform;
            if (cockpit)
            {
                transform.SetPositionAndRotation(t.TransformPoint(cockpitOffset), t.rotation);
                return;
            }
            Quaternion yaw = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            Vector3 focus = t.position + Vector3.up * 1f;
            Vector3 want = t.position + yaw * chaseOffset;
            Vector3 d = want - focus;
            if (Physics.SphereCast(focus, 0.3f, d.normalized, out RaycastHit h, d.magnitude, ~0, QueryTriggerInteraction.Ignore) && h.rigidbody != target.Body)
                want = focus + d.normalized * Mathf.Max(1f, h.distance - 0.2f);
            transform.position = Vector3.Lerp(transform.position, want, Time.deltaTime * follow);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(focus - transform.position), Time.deltaTime * follow);
        }
    }

    /// <summary>Mirror: a camera rendering into a RenderTexture shown on the HUD.</summary>
    public class MirrorCamera : MonoBehaviour
    {
        public PlayerCar target;
        public Vector3 offset = new Vector3(0f, 1.3f, -1f);
        public RenderTexture texture;
        void LateUpdate()
        {
            if (target == null) return;
            Transform t = target.transform;
            transform.SetPositionAndRotation(t.TransformPoint(offset), t.rotation * Quaternion.Euler(0f, 180f, 0f));
        }
    }

    /// <summary>Top-down orthographic minimap following the car.</summary>
    public class MinimapCamera : MonoBehaviour
    {
        public PlayerCar target;
        public float height = 120f, size = 90f;
        Camera cam;
        void Awake() { cam = GetComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = size; }
        void LateUpdate()
        {
            if (target == null) return;
            transform.position = target.transform.position + Vector3.up * height;
            transform.rotation = Quaternion.Euler(90f, target.transform.eulerAngles.y, 0f);
        }
    }
}
