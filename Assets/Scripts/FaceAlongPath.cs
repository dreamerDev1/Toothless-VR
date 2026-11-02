using UnityEngine;

/// <summary>
/// Разворачивает объект (Flight) носом по направлению движения, держа «верх» всегда вверх.
/// Нужен потому, что в Spline Animate режим World не поддерживается,
/// а режим Spline Element может заваливать горизонт.
/// </summary>
public class FaceAlongPath : MonoBehaviour
{
    [Tooltip("Плавность поворота, сек. Больше = мягче повороты")]
    [SerializeField] private float smoothTime = 0.25f;
    [Tooltip("Ограничение наклона носа вверх/вниз, градусы")]
    [SerializeField] private float maxPitch = 45f;

    private Vector3 _lastPos;
    private bool _initialized;

    private void OnEnable() => _initialized = false;

    private void LateUpdate()
    {
        Vector3 pos = transform.position;
        if (!_initialized) { _lastPos = pos; _initialized = true; return; }

        Vector3 delta = pos - _lastPos;
        _lastPos = pos;
        if (delta.sqrMagnitude < 1e-6f || Time.deltaTime <= 0f) return;

        // Ограничиваем крутизну, чтобы камера не смотрела отвесно вниз
        Vector3 flat = new Vector3(delta.x, 0f, delta.z);
        float pitch = Mathf.Atan2(delta.y, flat.magnitude) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
        Quaternion target = Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat : transform.forward, Vector3.up)
                            * Quaternion.Euler(-pitch, 0f, 0f);

        float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, smoothTime));
        transform.rotation = Quaternion.Slerp(transform.rotation, target, k);
    }
}
