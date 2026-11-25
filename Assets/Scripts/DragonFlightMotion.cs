using System.Threading;
using UnityEngine;
using UnityEngine.Splines;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;

// Наклоняет капсулу FutuRift V2 по полёту дракона: подъём и разгон — наклон назад,
// поворот — крен. Данные уходят через плагин Futurift по UDP (в эмулятор или в капсулу).
public class DragonFlightMotion : MonoBehaviour
{
    [Header("Связь с капсулой")]
    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private int port = 6065;
    [SerializeField] private bool sendToCapsule = true;

    [Header("Полёт")]
    [SerializeField] private FlightTracker flight;
    [SerializeField] private SplineAnimate splineAnimate;   // в конце трассы капсула вернётся в ноль

    [Header("Сила эффекта")]
    [Range(0f, 1f)] [SerializeField] private float intensity = 0.5f;
    [SerializeField] private float rollFromTurn = 0.4f;     // градусов крена на 1 °/с поворота
    [SerializeField] private float pitchFromSlope = 0.5f;   // доля наклона траектории
    [SerializeField] private float pitchFromAccel = 1.5f;   // градусов на 1 м/с² разгона

    [Header("Плавность и пределы")]
    [SerializeField] private float smoothTime = 0.6f;
    [SerializeField] private float maxDegreesPerSecond = 8f;
    [SerializeField] private float pitchLimit = 12f;        // у плагина свои пределы: pitch -15..21
    [SerializeField] private float rollLimit = 15f;         // roll -18..18

    [Header("Если на капсуле направление обратное")]
    [SerializeField] private bool invertPitch = false;
    [SerializeField] private bool invertRoll = false;

    private FutuRiftController _controller;
    private bool _running;
    private bool _returningToNeutral;

    private float _pitch, _roll;
    private float _pitchVelocity, _rollVelocity;

    private float _testUntil;
    private float _testPitch, _testRoll;

    private void Awake()
    {
        if (!sendToCapsule) return;
        var options = new UdpOptions { ip = ipAddress, port = port };
        _controller = new FutuRiftController(new UdpPortSender(options));
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            _controller.Pitch = 0f;
            _controller.Roll = 0f;
            _controller.Start();
            _running = true;
        }
        if (splineAnimate != null) splineAnimate.Completed += ReturnToNeutral;
    }

    private void OnDisable()
    {
        if (splineAnimate != null) splineAnimate.Completed -= ReturnToNeutral;
        StopCapsule();
    }

    private void OnApplicationQuit()
    {
        StopCapsule();
    }

    public void ReturnToNeutral()
    {
        _returningToNeutral = true;
    }

    public void FollowFlight()
    {
        _returningToNeutral = false;
    }

    private void LateUpdate()
    {
        if (flight == null || Time.deltaTime <= 0f) return;

        float targetPitch = 0f;
        float targetRoll = 0f;
        if (Time.time < _testUntil)
        {
            targetPitch = _testPitch;
            targetRoll = _testRoll;
        }
        else if (!_returningToNeutral)
        {
            targetPitch = (flight.Slope * pitchFromSlope + flight.Acceleration * pitchFromAccel) * intensity;
            targetRoll = flight.TurnRate * rollFromTurn * intensity;
            targetPitch = Mathf.Clamp(targetPitch, -pitchLimit, pitchLimit);
            targetRoll = Mathf.Clamp(targetRoll, -rollLimit, rollLimit);
        }

        _pitch = Mathf.SmoothDamp(_pitch, targetPitch, ref _pitchVelocity, smoothTime, maxDegreesPerSecond);
        _roll = Mathf.SmoothDamp(_roll, targetRoll, ref _rollVelocity, smoothTime, maxDegreesPerSecond);

        if (_controller != null && _running)
        {
            // В плагине +Pitch = нос вниз, поэтому знак обратный.
            // Крен (ось Z) на капсуле совпадает с нашим знаком: проверено на занятии
            _controller.Pitch = invertPitch ? _pitch : -_pitch;
            _controller.Roll = invertRoll ? -_roll : _roll;
        }
    }

    private void StopCapsule()
    {
        if (_controller == null || !_running) return;
        _controller.Pitch = 0f;
        _controller.Roll = 0f;
        Thread.Sleep(250);   // плагин отправляет данные раз в 100 мс: ждём, пока уйдёт ноль
        _controller.Stop();
        _running = false;
    }

    // Проверка направлений на капсуле: три точки у компонента в инспекторе во время Play
    [ContextMenu("Тест: наклон назад 5° (3 сек)")]
    private void TestPitchBack()
    {
        StartTest(5f, 0f);
    }

    [ContextMenu("Тест: крен вправо 5° (3 сек)")]
    private void TestRollRight()
    {
        StartTest(0f, 5f);
    }

    private void StartTest(float pitch, float roll)
    {
        _testPitch = pitch;
        _testRoll = roll;
        _testUntil = Time.time + 3f;
    }
}
