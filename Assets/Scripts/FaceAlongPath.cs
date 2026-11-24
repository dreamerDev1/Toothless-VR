using UnityEngine;

// Поворачивает Flight носом по направлению движения, горизонт всегда ровный.
// Spline Animate сам так не умеет: его режимы либо не поворачивают, либо заваливают горизонт.
public class FaceAlongPath : MonoBehaviour
{
    [SerializeField] private float smoothTime = 0.25f;
    [SerializeField] private float maxPitch = 45f;   // чтобы камера не смотрела отвесно вниз

    private Vector3 _lastPosition;
    private bool _hasLastFrame;

    private void OnEnable()
    {
        _hasLastFrame = false;
    }

    private void LateUpdate()
    {
        Vector3 position = transform.position;
        if (!_hasLastFrame)
        {
            _lastPosition = position;
            _hasLastFrame = true;
            return;
        }

        Vector3 delta = position - _lastPosition;
        _lastPosition = position;
        if (delta.sqrMagnitude < 1e-6f || Time.deltaTime <= 0f) return;

        Vector3 flat = new Vector3(delta.x, 0f, delta.z);
        if (flat.sqrMagnitude < 1e-6f) flat = transform.forward;
        float pitch = Mathf.Atan2(delta.y, flat.magnitude) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
        Quaternion target = Quaternion.LookRotation(flat, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f);

        float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, smoothTime));
        transform.rotation = Quaternion.Slerp(transform.rotation, target, k);
    }
}
