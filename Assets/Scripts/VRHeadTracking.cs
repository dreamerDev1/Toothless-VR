using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Голова игрока в VR, игрок сидит на драконе. Вешается на камеру (Main Camera), которая лежит
/// внутри объекта-«седла» (CameraOffset) на драконе. Шлем вращает и немного сдвигает камеру
/// относительно седла. Сидячий режим: при старте и по клавише R взгляд выравнивается вперёд
/// по полёту, голова ставится ровно в седло.
/// Клавиши для подбора посадки (в Play, в шлеме): стрелки вверх/вниз — вперёд/назад,
/// PageUp/PageDown — выше/ниже, стрелки влево/вправо — вбок. Итог печатается в консоль:
/// перенесите его в Local Position объекта CameraOffset после выхода из Play.
/// Без шлема (обычный Play) скрипт ничего не делает, камера просто стоит в седле.
/// </summary>
[DisallowMultipleComponent]
public class VRHeadTracking : MonoBehaviour
{
    [Tooltip("Через сколько секунд после старта автоматически выровнять взгляд вперёд")]
    [SerializeField] private float autoRecenterDelay = 1.0f;
    [Tooltip("Шаг подстройки посадки клавишами, м")]
    [SerializeField] private float seatStep = 0.05f;

    private Quaternion _yawFix = Quaternion.identity;
    private Vector3 _posFix;
    private bool _centered;
    private float _startTime;
    private readonly List<XRInputSubsystem> _subsystems = new();

    private void OnEnable()
    {
        _startTime = Time.time;
        _centered = false;
        Application.onBeforeRender += ApplyPose;
        SetSeatedOrigin();
    }

    private void OnDisable() => Application.onBeforeRender -= ApplyPose;

    private void SetSeatedOrigin()
    {
        SubsystemManager.GetSubsystems(_subsystems);
        foreach (var s in _subsystems) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
    }

    private static bool TryGetHead(out Vector3 pos, out Quaternion rot)
    {
        var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
        pos = default;
        rot = Quaternion.identity;
        return head.isValid &&
               head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out pos) &&
               head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out rot);
    }

    /// <summary>Выровнять взгляд вперёд по полёту и поставить голову в седло.</summary>
    public void Recenter()
    {
        if (!TryGetHead(out var pos, out var rot)) return;
        _yawFix = Quaternion.Euler(0f, -rot.eulerAngles.y, 0f);
        _posFix = -(_yawFix * pos);
        _centered = true;
    }

    private void Update()
    {
        if (_subsystems.Count == 0) SetSeatedOrigin();
        if (!_centered && Time.time - _startTime > autoRecenterDelay) Recenter();

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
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
            var p = transform.parent.localPosition;
            Debug.Log($"[VR] Седло CameraOffset: Local Position = ({p.x:F2}, {p.y:F2}, {p.z:F2})");
        }
#endif
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (!TryGetHead(out var pos, out var rot)) return;
        transform.localPosition = _yawFix * pos + _posFix;
        transform.localRotation = _yawFix * rot;
    }
}
