using System.Collections;
using Bhaptics.SDK2;
using UnityEngine;

// Тактильная отдача bHaptics (жилет TactSuit, перчатки TactGlove, Tactosy, TactVisor).
// Работает через bHaptics Player: подключённые устройства вибрируют, остальные просто пропускаются.
//   Ветер: чем быстрее летит дракон, тем сильнее гудит жилет спереди, лицо (TactVisor) — на большой скорости.
//   Вираж: сильнее вибрирует та сторона жилета, куда поворачиваем.
//   Разгон: давление на грудь.
//   Рукояти седла: перчатки и Tactosy слегка дрожат вместе со скоростью.
//   Огненное кольцо: волна по жилету сверху вниз и импульс в руки.
public class DragonHaptics : MonoBehaviour
{
    [SerializeField] private FlightTracker flight;
    [SerializeField] private FireRings rings;

    [Header("Общее")]
    [SerializeField] private bool hapticsOn = true;
    [Range(0f, 1f)] [SerializeField] private float strength = 1f;   // общая сила всех вибраций

    [Header("Ветер и скорость")]
    [SerializeField] private float slowSpeed = 10f;    // м/с: ниже — ветра почти нет
    [SerializeField] private float fastSpeed = 46f;    // м/с: ветер на полную
    [SerializeField] private int windMin = 5;          // сила 0..100 на медленной скорости
    [SerializeField] private int windMax = 35;         // и на максимальной

    [Header("Вираж и разгон")]
    [SerializeField] private float fullTurnRate = 40f; // градусов в секунду для полного эффекта
    [SerializeField] private int turnExtra = 30;
    [SerializeField] private float accelForFull = 6f;  // м/с² для полного давления на грудь
    [SerializeField] private int accelExtra = 30;

    [Header("Огненное кольцо")]
    [SerializeField] private string ringEventId = "ringpass";   // ивент из bHaptics Developer Portal; пусто — только моторы
    [SerializeField] private int ringPower = 80;

    // Посылаем вибрацию 10 раз в секунду, каждая длится чуть дольше, чтобы не было пауз
    private const float Tick = 0.1f;
    private const int TickMillis = 150;

    // Жилет: 32 мотора, 0–15 спереди, 16–31 сзади, по 4 в ряд (0 — левый край, 3 — правый)
    private readonly int[] _vest = new int[32];
    private readonly int[] _glove = new int[6];   // 0 большой … 4 мизинец, 5 запястье
    private readonly int[] _small = new int[3];   // Tactosy для рук и предплечий
    private readonly int[] _visor = new int[4];

    private float _timer;
    private bool _ringPlaying;

    private void OnEnable()
    {
        if (rings != null) rings.RingPassed += OnRingPassed;
    }

    private void OnDisable()
    {
        if (rings != null) rings.RingPassed -= OnRingPassed;
    }

    private void Update()
    {
        if (!hapticsOn || flight == null) return;
        _timer += Time.deltaTime;
        if (_timer < Tick) return;
        _timer = 0f;

        // Дракон стоит (меню) — ничего не шлём
        if (flight.Speed < 1f || _ringPlaying) return;

        float speed = Mathf.InverseLerp(slowSpeed, fastSpeed, flight.Speed);
        float turn = Mathf.Clamp(flight.TurnRate / fullTurnRate, -1f, 1f);       // + вправо
        float push = Mathf.Clamp01(flight.Acceleration / accelForFull);
        int wind = Mathf.RoundToInt(Mathf.Lerp(windMin, windMax, speed));

        // Жилет спереди: ветер + давление при разгоне, сбоку — вираж; сзади совсем слабо
        for (int i = 0; i < 32; i++)
        {
            bool front = i < 16;
            int column = i % 4;                   // 0 левый … 3 правый
            float side = column <= 1 ? -1f : 1f;  // левая или правая половина
            float value = front ? wind + push * accelExtra : wind * 0.3f;
            if (turn * side > 0f) value += Mathf.Abs(turn) * turnExtra;
            _vest[i] = Scale(value);
        }
        Send(PositionType.Vest, _vest);

        // Руки на рукоятях седла: дрожь от скорости
        for (int i = 0; i < 6; i++) _glove[i] = Scale(i == 5 ? wind : wind * 0.5f);
        Send(PositionType.GloveL, _glove);
        Send(PositionType.GloveR, _glove);
        for (int i = 0; i < 3; i++) _small[i] = Scale(wind * 0.6f);
        Send(PositionType.HandL, _small);
        Send(PositionType.HandR, _small);
        Send(PositionType.ForearmL, _small);
        Send(PositionType.ForearmR, _small);

        // Лицо: ветер только на большой скорости
        int face = speed > 0.6f ? Scale(Mathf.Lerp(0f, windMax, (speed - 0.6f) / 0.4f)) : 0;
        for (int i = 0; i < 4; i++) _visor[i] = face;
        Send(PositionType.Head, _visor);
    }

    private void OnRingPassed()
    {
        if (!hapticsOn) return;
        if (!string.IsNullOrEmpty(ringEventId))
            BhapticsLibrary.Play(ringEventId, 0, strength, 1f, 0f, 0f);
        StopAllCoroutines();
        StartCoroutine(RingWave());
    }

    // Волна по жилету сверху вниз (спереди и сзади), одновременно импульс в руки
    private IEnumerator RingWave()
    {
        _ringPlaying = true;
        int power = Scale(ringPower);

        for (int i = 0; i < 6; i++) _glove[i] = power;
        Send(PositionType.GloveL, _glove, 250);
        Send(PositionType.GloveR, _glove, 250);
        for (int i = 0; i < 3; i++) _small[i] = power;
        Send(PositionType.HandL, _small, 250);
        Send(PositionType.HandR, _small, 250);

        for (int row = 0; row < 4; row++)
        {
            for (int i = 0; i < 32; i++)
                _vest[i] = (i % 16) / 4 == row ? power : 0;
            Send(PositionType.Vest, _vest, 120);
            yield return new WaitForSeconds(0.08f);
        }
        _ringPlaying = false;
    }

    private int Scale(float value)
    {
        return Mathf.Clamp(Mathf.RoundToInt(value * strength), 0, 100);
    }

    private static void Send(PositionType device, int[] motors, int millis = TickMillis)
    {
        BhapticsLibrary.PlayMotors((int)device, motors, millis);
    }
}
