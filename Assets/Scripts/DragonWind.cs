using UnityEngine;

// Струи ветра мимо всадника. Частицы появляются впереди на кольце вокруг головы
// (не ближе ringInner, чтобы не лететь в лицо) и проносятся назад со скоростью полёта.
// Чем быстрее полёт и круче пике, тем струй больше.
[RequireComponent(typeof(ParticleSystem))]
public class DragonWind : MonoBehaviour
{
    [SerializeField] private FlightTracker flight;

    [Header("Количество струй в секунду")]
    [SerializeField] private float rateAtFull = 7f;
    [SerializeField] private float rateAtSlow = 1.5f;
    [SerializeField] private float diveBoost = 1.8f;       // во сколько раз больше в пике
    [SerializeField] private float speedForFull = 22f;     // м/с
    [SerializeField] private float diveFullAngle = 30f;    // градусы
    [SerializeField] private float turnFullRate = 40f;     // градусы в секунду

    [Header("Где пролетают, м")]
    [SerializeField] private float ringInner = 3f;
    [SerializeField] private float ringOuter = 7f;
    [SerializeField] private float spawnAhead = 28f;
    [SerializeField] private float despawnBehind = 8f;
    [SerializeField] private float extraAirSpeed = 6f;     // м/с, чтобы струи обгоняли мир

    [Header("Вид")]
    [SerializeField] private float width = 0.09f;
    [Range(0f, 1f)] [SerializeField] private float brightness = 0.22f;

    private const int MaxPerFrame = 8;

    private ParticleSystem _particles;
    private float _toEmit;

    private void Awake()
    {
        _particles = GetComponent<ParticleSystem>();

        // Частицы летят вместе со всадником, а появляются только из этого скрипта
        var main = _particles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var shape = _particles.shape;
        shape.enabled = false;
        var emission = _particles.emission;
        emission.enabled = false;
    }

    private void Update()
    {
        if (flight == null) return;
        if (flight.Speed < 1f)
        {
            _toEmit = 0f;
            return;
        }

        float speed01 = Mathf.Clamp01(flight.Speed / speedForFull);
        float dive01 = Mathf.Clamp01(-flight.Slope / diveFullAngle);
        float turn01 = Mathf.Clamp01(Mathf.Abs(flight.TurnRate) / turnFullRate);
        float rate = Mathf.Lerp(rateAtSlow, rateAtFull, speed01 * speed01) * (1f + (diveBoost - 1f) * dive01) * (1f - 0.4f * turn01);

        _toEmit += rate * Time.deltaTime;
        int count = Mathf.Min((int)_toEmit, MaxPerFrame);
        _toEmit -= count;

        float airSpeed = flight.Speed + extraAirSpeed * (0.5f + 0.5f * speed01) + 10f * dive01;
        // В вираже струи бледнее: они проносятся поперёк взгляда и бросаются в глаза
        float alpha = brightness * (0.5f + 0.5f * speed01) * (1f + 0.2f * dive01) * (1f - 0.5f * turn01);
        for (int i = 0; i < count; i++)
            EmitStreak(airSpeed, alpha);
    }

    private void EmitStreak(float airSpeed, float alpha)
    {
        // Точка на овальном кольце; снизу реже, там сам дракон
        float angle = Random.Range(0f, Mathf.PI * 2f);
        float radius = Mathf.Lerp(ringInner, ringOuter, Mathf.Sqrt(Random.value));
        Vector2 point = new Vector2(Mathf.Cos(angle) * 1.25f, Mathf.Sin(angle) * 0.8f) * radius;
        if (point.y < 0f) point.y *= 0.6f;
        if (point.magnitude < ringInner) point = point.normalized * ringInner;

        var p = new ParticleSystem.EmitParams();
        p.applyShapeToPosition = false;
        p.position = new Vector3(point.x, point.y, spawnAhead * Random.Range(0.85f, 1f));
        p.velocity = new Vector3(0f, 0f, -airSpeed * Random.Range(0.9f, 1.1f));
        p.startLifetime = (spawnAhead + despawnBehind) / airSpeed;
        p.startSize = width * Random.Range(0.7f, 1.3f);
        p.startColor = new Color(1f, 1f, 1f, alpha * Random.Range(0.6f, 1f));
        _particles.Emit(p, 1);
    }
}
