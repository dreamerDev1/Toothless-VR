using System.Collections;
using System.Collections.Generic;
using TactSuitIntegration;
using UnityEngine;

// Тактильная отдача жилета bHaptics TactSuit во время полёта.
// Связь с жилетом — через TactSuitHaptics (напрямую с bHaptics Player на этом ПК, без SDK и ключей).
//   Ветер: чем быстрее летит дракон, тем сильнее вибрирует грудь, спина — слабее.
//   Вираж: дополнительно вибрирует бок, в сторону которого поворачиваем.
//   Разгон: сильнее давит на грудь.
//   Огненное кольцо: волна по жилету сверху вниз.
// Предплечья (Tactosy) и голова (TactVisor) вибрируют, если подключены, иначе Player их просто пропускает.
public class DragonHaptics : MonoBehaviour
{
    [SerializeField] private FlightTracker flight;
    [SerializeField] private FireRings rings;

    [Header("Общее")]
    [SerializeField] private bool hapticsOn = true;
    [Range(0f, 1f)] [SerializeField] private float strength = 1f;   // общая сила всех вибраций

    [Header("Ветер и скорость")]
    [SerializeField] private float slowSpeed = 5f;     // м/с: ниже — ветер минимальный
    [SerializeField] private float fastSpeed = 40f;    // м/с: ветер на полную
    [SerializeField] private int windMin = 30;         // сила 0..100 на медленной скорости
    [SerializeField] private int windMax = 75;         // и на максимальной

    [Header("Вираж и разгон")]
    [SerializeField] private float fullTurnRate = 40f; // градусов в секунду для полного эффекта
    [SerializeField] private int turnExtra = 40;
    [SerializeField] private float accelForFull = 6f;  // м/с² для полного давления на грудь
    [SerializeField] private int accelExtra = 40;

    [Header("Огненное кольцо")]
    [SerializeField] private int ringPower = 100;

    // Кадр вибрации 10 раз в секунду, каждый длится чуть дольше, чтобы не было пауз
    private const float Tick = 0.1f;
    private const int TickMillis = 150;

    private TactSuitHaptics _suit;
    private readonly List<TactPoint> _front = new List<TactPoint>();
    private readonly List<TactPoint> _back = new List<TactPoint>();
    private readonly List<TactPoint> _one = new List<TactPoint>();
    private float _timer;
    private bool _ringPlaying;

    private void Awake()
    {
        // Подключение к жилету: берём готовое или создаём своё
        _suit = TactSuitHaptics.Instance != null ? TactSuitHaptics.Instance : FindAnyObjectByType<TactSuitHaptics>();
        if (_suit == null) _suit = new GameObject("[TactSuit]").AddComponent<TactSuitHaptics>();
    }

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
        if (!hapticsOn || flight == null || _suit == null) return;
        _timer += Time.deltaTime;
        if (_timer < Tick) return;
        _timer = 0f;

        // Дракон стоит (меню) или идёт волна от кольца — ветер не шлём
        if (flight.Speed < 1f || _ringPlaying) return;

        float speed = Mathf.InverseLerp(slowSpeed, fastSpeed, flight.Speed);
        float turn = Mathf.Clamp(flight.TurnRate / fullTurnRate, -1f, 1f);       // + вправо
        float push = Mathf.Clamp01(flight.Acceleration / accelForFull);
        float wind = Mathf.Lerp(windMin, windMax, speed);

        // Грудь: ветер + давление при разгоне, четыре точки по всей груди
        int chest = Power(wind + push * accelExtra);
        _front.Clear();
        _front.Add(new TactPoint(0.3f, 0.25f, chest));
        _front.Add(new TactPoint(0.7f, 0.25f, chest));
        _front.Add(new TactPoint(0.3f, 0.7f, chest));
        _front.Add(new TactPoint(0.7f, 0.7f, chest));

        // Спина: слабый ветер
        int backPower = Power(wind * 0.3f);
        _back.Clear();
        _back.Add(new TactPoint(0.3f, 0.5f, backPower));
        _back.Add(new TactPoint(0.7f, 0.5f, backPower));

        // Вираж: бок в сторону поворота (спереди правый бок — x около 1, сзади — около 0)
        if (Mathf.Abs(turn) > 0.05f)
        {
            int sidePower = Power(wind + Mathf.Abs(turn) * turnExtra);
            float x = turn > 0f ? 0.95f : 0.05f;
            _front.Add(new TactPoint(x, 0.35f, sidePower));
            _front.Add(new TactPoint(x, 0.75f, sidePower));
            _back.Add(new TactPoint(1f - x, 0.35f, sidePower));
            _back.Add(new TactPoint(1f - x, 0.75f, sidePower));
        }

        _suit.PlayPoints("Dragon.Wind.Front", "VestFront", _front, TickMillis);
        _suit.PlayPoints("Dragon.Wind.Back", "VestBack", _back, TickMillis);

        // Руки на рукоятях седла — лёгкая дрожь от скорости
        Single("Dragon.Wind.ForearmL", "ForearmL", wind * 0.6f, TickMillis);
        Single("Dragon.Wind.ForearmR", "ForearmR", wind * 0.6f, TickMillis);

        // Лицо: ветер только на большой скорости
        if (speed > 0.6f)
            Single("Dragon.Wind.Head", "Head", Mathf.Lerp(0f, windMax, (speed - 0.6f) / 0.4f), TickMillis);
    }

    private void OnRingPassed()
    {
        if (!hapticsOn || _suit == null) return;
        StopAllCoroutines();
        StartCoroutine(RingWave());
    }

    // Волна по жилету сверху вниз (спереди и сзади) и импульс в руки
    private IEnumerator RingWave()
    {
        _ringPlaying = true;
        int power = Power(ringPower);
        Single("Dragon.Ring.ForearmL", "ForearmL", ringPower, 250);
        Single("Dragon.Ring.ForearmR", "ForearmR", ringPower, 250);

        for (int row = 0; row < 4; row++)
        {
            float y = 0.1f + row * 0.27f;
            _front.Clear();
            _front.Add(new TactPoint(0.15f, y, power));
            _front.Add(new TactPoint(0.5f, y, power));
            _front.Add(new TactPoint(0.85f, y, power));
            _suit.PlayPoints("Dragon.Ring.Front", "VestFront", _front, 120);
            _suit.PlayPoints("Dragon.Ring.Back", "VestBack", _front, 120);
            yield return new WaitForSeconds(0.08f);
        }
        _ringPlaying = false;
    }

    private void Single(string key, string position, float value, int millis)
    {
        _one.Clear();
        _one.Add(new TactPoint(0.5f, 0.5f, Power(value)));
        _suit.PlayPoints(key, position, _one, millis);
    }

    private int Power(float value)
    {
        return Mathf.Clamp(Mathf.RoundToInt(value * strength), 0, 100);
    }
}
