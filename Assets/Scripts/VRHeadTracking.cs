using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Голова игрока в VR. Висит на камере внутри седла CameraOffset: шлем поворачивает и сдвигает
// камеру относительно седла. Через секунду после старта и по клавише R взгляд выравнивается вперёд.
// Стрелки и PageUp/PageDown двигают седло, итог печатается в консоль.
[DisallowMultipleComponent]
public class VRHeadTracking : MonoBehaviour
{
    [SerializeField] private float autoRecenterDelay = 1f;
    [SerializeField] private float seatStep = 0.05f;

    private Quaternion _yawFix = Quaternion.identity;
    private Vector3 _positionFix;
    private bool _centered;
    private float _startTime;
    private readonly List<XRInputSubsystem> _subsystems = new List<XRInputSubsystem>();

    private void OnEnable()
    {
        _startTime = Time.time;
        _centered = false;
        Application.onBeforeRender += ApplyHeadPose;
        SetSeatedMode();
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= ApplyHeadPose;
    }

    private void Update()
    {
        if (_subsystems.Count == 0) SetSeatedMode();
        if (!_centered && Time.time - _startTime > autoRecenterDelay) Recenter();
        HandleKeyboard();
        ApplyHeadPose();
    }

    // Перевод из пространства трекинга шлема в оси седла (для контроллеров)
    public Vector3 TrackingToSeat(Vector3 position)
    {
        return _yawFix * position + _positionFix;
    }

    public Quaternion TrackingToSeat(Quaternion rotation)
    {
        return _yawFix * rotation;
    }

    public void Recenter()
    {
        if (!TryGetHead(out Vector3 position, out Quaternion rotation)) return;
        _yawFix = Quaternion.Euler(0f, -rotation.eulerAngles.y, 0f);
        _positionFix = -(_yawFix * position);
        _centered = true;
    }

    private void SetSeatedMode()
    {
        SubsystemManager.GetSubsystems(_subsystems);
        foreach (var s in _subsystems)
            s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
    }

    private void ApplyHeadPose()
    {
        if (!TryGetHead(out Vector3 position, out Quaternion rotation)) return;
        transform.localPosition = _yawFix * position + _positionFix;
        transform.localRotation = _yawFix * rotation;
    }

    private static bool TryGetHead(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
        return head.isValid
            && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out position)
            && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out rotation);
    }

    private void HandleKeyboard()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.rKey.wasPressedThisFrame) Recenter();

        Vector3 move = Vector3.zero;
        if (kb.upArrowKey.wasPressedThisFrame) move.z += seatStep;
        if (kb.downArrowKey.wasPressedThisFrame) move.z -= seatStep;
        if (kb.rightArrowKey.wasPressedThisFrame) move.x += seatStep;
        if (kb.leftArrowKey.wasPressedThisFrame) move.x -= seatStep;
        if (kb.pageUpKey.wasPressedThisFrame) move.y += seatStep;
        if (kb.pageDownKey.wasPressedThisFrame) move.y -= seatStep;

        if (move != Vector3.zero && transform.parent != null)
        {
            transform.parent.localPosition += move;
            Vector3 p = transform.parent.localPosition;
            Debug.Log($"[VR] CameraOffset Local Position = ({p.x:F2}, {p.y:F2}, {p.z:F2})");
        }
#endif
    }
}
