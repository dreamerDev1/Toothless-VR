using System.Threading;
using UnityEngine;
using UnityEngine.Splines;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;

/// <summary>
/// Считает наклоны капсулы FutuRift V2 по движению дракона по трассе
/// и отправляет их через плагин Futurift (UDP, эмулятор или капсула).
/// Вешается на отдельный пустой объект (например, "CapsuleMotion").
/// SimpleController из плагина при этом НЕ нужен: этот скрипт заменяет его.
/// </summary>
public class DragonFlightMotion : MonoBehaviour
{
    [Header("Связь с капсулой")]
    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private int port = 6065;
    [Tooltip("Выключите, чтобы проверять игру без эмулятора и капсулы")]
    [SerializeField] private bool sendToCapsule = true;

    [Header("Источник движения")]
    [Tooltip("Объект Flight, который едет по трассе")]
    [SerializeField] private Transform flight;
    [Tooltip("Spline Animate на объекте Flight: в конце полёта капсула плавно вернётся в ноль")]
    [SerializeField] private SplineAnimate splineAnimate;

    [Header("Сила эффекта")]
    [Range(0f, 1f)]
    [Tooltip("Общая сила. На первом тесте на капсуле начните с 0.5")]
    [SerializeField] private float intensity = 0.5f;
    [Tooltip("Градусов крена на каждый градус/сек поворота")]
    [SerializeField] private float rollFromTurn = 0.4f;
    [Tooltip("Какая доля наклона траектории (подъём/пикирование) передаётся капсуле")]
    [SerializeField] private float pitchFromSlope = 0.5f;
    [Tooltip("Градусов наклона на 1 м/с² разгона или торможения")]
    [SerializeField] private float pitchFromAccel = 1.5f;

    [Header("Плавность")]
    [Tooltip("Время сглаживания, сек. Больше = мягче")]
    [SerializeField] private float smoothTime = 0.6f;
    [Tooltip("Максимальная скорость изменения наклона, градусов в секунду")]
    [SerializeField] private float maxDegreesPerSecond = 8f;

    [Header("Наши пределы (у плагина свои: pitch -15..21, roll -18..18)")]
    [SerializeField] private float pitchLimit = 12f;
    [SerializeField] private float rollLimit = 15f;

    [Header("Направления: проверить на капсуле тестовыми командами")]
    [SerializeField] private bool invertPitch = false;
    [SerializeField] private bool invertRoll = false;

    [Header("Отладка")]
    [Tooltip("Необязательно: куб в сцене, который наклоняется так же, как капсула")]
    [SerializeField] private Transform previewObject;
    [SerializeField] private float debugPitchBack;   // + = наклон назад (нос вверх)
    [SerializeField] private float debugRollRight;   // + = крен вправо

    private FutuRiftController _controller;
    private bool _stopped = true;

    private bool _initialized;
    private Vector3 _lastPos, _lastFwd;
    private float _lastSpeed;

    private float _pitch, _roll, _pitchVel, _rollVel;
    private bool _returningToNeutral;

    private float _testUntil;
    private float _testPitch, _testRoll;

    private void Awake()
    {
        if (sendToCapsule)
        {
            var udp = new UdpOptions { ip = ipAddress, port = port };
            _controller = new FutuRiftController(new UdpPortSender(udp));
        }
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            _controller.Pitch = 0f;
            _controller.Roll = 0f;
            _controller.Start();
            _stopped = false;
        }
        if (splineAnimate != null) splineAnimate.Completed += ReturnToNeutral;
    }

    private void OnDisable()
    {
        if (splineAnimate != null) splineAnimate.Completed -= ReturnToNeutral;
        EmergencyNeutralAndStop();
    }

    private void OnApplicationQuit() => EmergencyNeutralAndStop();

    /// <summary>Плавно вернуть капсулу в ноль (вызывается сам в конце трассы).</summary>
    public void ReturnToNeutral() => _returningToNeutral = true;

    /// <summary>Снова следовать за полётом (например, при перезапуске трассы).</summary>
    public void FollowFlight()
    {
        _returningToNeutral = false;
        _initialized = false;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || flight == null) return;

        Vector3 pos = flight.position;
        Vector3 fwd = flight.forward;

        if (!_initialized)
        {
            _lastPos = pos; _lastFwd = fwd; _lastSpeed = 0f;
            _initialized = true;
            return;
        }

        // Движение дракона за этот кадр
        Vector3 vel = (pos - _lastPos) / dt;
        float speed = vel.magnitude;
        float accel = (speed - _lastSpeed) / dt;
        float yawRate = Vector3.SignedAngle(
            Vector3.ProjectOnPlane(_lastFwd, Vector3.up),
            Vector3.ProjectOnPlane(fwd, Vector3.up),
            Vector3.up) / dt;                                  // + = поворот вправо
        float slope = speed > 0.1f
            ? Mathf.Asin(Mathf.Clamp(vel.y / speed, -1f, 1f)) * Mathf.Rad2Deg   // + = подъём
            : 0f;

        _lastPos = pos; _lastFwd = fwd; _lastSpeed = speed;

        // Цель: подъём и разгон = наклон назад, поворот вправо = крен вправо
        float targetPitch, targetRoll;
        if (Time.time < _testUntil)
        {
            targetPitch = _testPitch;
            targetRoll = _testRoll;
        }
        else if (_returningToNeutral)
        {
            targetPitch = 0f;
            targetRoll = 0f;
        }
        else
        {
            targetPitch = (slope * pitchFromSlope + accel * pitchFromAccel) * intensity;
            targetRoll = yawRate * rollFromTurn * intensity;
            targetPitch = Mathf.Clamp(targetPitch, -pitchLimit, pitchLimit);
            targetRoll = Mathf.Clamp(targetRoll, -rollLimit, rollLimit);
        }

        _pitch = Mathf.SmoothDamp(_pitch, targetPitch, ref _pitchVel, smoothTime, maxDegreesPerSecond, dt);
        _roll = Mathf.SmoothDamp(_roll, targetRoll, ref _rollVel, smoothTime, maxDegreesPerSecond, dt);

        debugPitchBack = _pitch;
        debugRollRight = _roll;

        if (previewObject != null)
            previewObject.localRotation = Quaternion.Euler(-_pitch, 0f, -_roll);

        if (_controller != null && !_stopped)
        {
            // Предположение: плагин понимает углы как поворот объекта в Unity
            // (как в SimpleController): +X = нос вниз, +Z = крен влево.
            // Если на капсуле направление обратное, включите invertPitch / invertRoll.
            _controller.Pitch = invertPitch ? _pitch : -_pitch;
            _controller.Roll = invertRoll ? _roll : -_roll;
        }
    }

    private void EmergencyNeutralAndStop()
    {
        if (_controller == null || _stopped) return;
        _controller.Pitch = 0f;
        _controller.Roll = 0f;
        // Плагин отправляет данные раз в 100 мс: ждём, чтобы ноль успел уйти
        Thread.Sleep(250);
        _controller.Stop();
        _stopped = true;
    }

    // ===== Тестовые команды: три точки у компонента в инспекторе (во время Play) =====

    [ContextMenu("Тест: наклон назад 5° (3 сек)")]
    private void TestPitchBack() => StartTest(5f, 0f);

    [ContextMenu("Тест: крен вправо 5° (3 сек)")]
    private void TestRollRight() => StartTest(0f, 5f);

    private void StartTest(float pitch, float roll)
    {
        _testPitch = pitch;
        _testRoll = roll;
        _testUntil = Time.time + 3f;
    }
}
