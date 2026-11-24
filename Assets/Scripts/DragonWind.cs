using UnityEngine;

/// <summary>
/// Струи ветра мимо всадника. Частицы рождаются впереди на кольце вокруг головы (не ближе
/// ringInner, поэтому никогда не летят в лицо) и проносятся назад со скоростью полёта.
/// Чем быстрее летим и круче пике — тем струй больше, они длиннее и ярче; стоим — ветра нет.
/// Вешается на систему частиц у всадника (ребёнок CameraOffset): либо струи с хвостами из пакета
/// Vefects Wind VFX, либо свои крестовидные полоски (меш), если пакета нет.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class DragonWind : MonoBehaviour
{
    [Tooltip("Объект Flight, который едет по трассе")]
    [SerializeField] private Transform flight;

    [Header("Сколько струй")]
    [Tooltip("Струй в секунду на полной скорости")]
    [SerializeField] private float rateAtFull = 30f;
    [Tooltip("Струй в секунду на медленном планировании")]
    [SerializeField] private float rateAtSlow = 4f;
    [Tooltip("Во сколько раз больше струй в пике")]
    [SerializeField] private float diveBoost = 1.8f;
    [Tooltip("Скорость полёта (м/с), которая считается полной")]
    [SerializeField] private float speedForFull = 22f;
    [Tooltip("С какого угла снижения (°) пике считается полным")]
    [SerializeField] private float diveFullAngle = 30f;

    [Header("Где пролетают")]
    [Tooltip("Ближе этого к голове струи не подходят, м")]
    [SerializeField] private float ringInner = 2.4f;
    [SerializeField] private float ringOuter = 7f;
    [Tooltip("Насколько впереди рождаются, м")]
    [SerializeField] private float spawnAhead = 28f;
    [Tooltip("Насколько позади исчезают, м")]
    [SerializeField] private float despawnBehind = 8f;
    [Tooltip("Добавка к скорости полёта, чтобы струи обгоняли мир, м/с")]
    [SerializeField] private float extraAirSpeed = 6f;

    [Header("Вид")]
    [SerializeField] private float width = 0.06f;
    [Tooltip("Длина полоски на 1 м/с скорости, м")]
    [SerializeField] private float lengthPerSpeed = 0.12f;
    [Range(0f, 1f)] [SerializeField] private float brightness = 0.35f;

    private ParticleSystem _ps;
    private Vector3 _lastPos;
    private bool _init;
    private float _speed, _slope, _accum;
    private bool _size3D;

    private void Awake()
    {
        _ps = GetComponent<ParticleSystem>();
        var main = _ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        _size3D = main.startSize3D;
        var shape = _ps.shape;
        shape.enabled = false;
        var em = _ps.emission;
        em.enabled = false;   // рождаем вручную из Update
        if (flight == null) flight = transform.root;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || flight == null) return;

        Vector3 pos = flight.position;
        if (!_init) { _lastPos = pos; _init = true; return; }
        Vector3 vel = (pos - _lastPos) / dt;
        _lastPos = pos;
        float speed = vel.magnitude;
        float slope = speed > 0.1f ? Mathf.Asin(Mathf.Clamp(vel.y / speed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
        float k = 1f - Mathf.Exp(-dt * 3f);
        _speed = Mathf.Lerp(_speed, speed, k);
        _slope = Mathf.Lerp(_slope, slope, k);

        if (_speed < 1f) { _accum = 0f; return; }   // стоим на скале — ветра нет

        float sp = Mathf.Clamp01(_speed / speedForFull);
        float dive = Mathf.Clamp01(-_slope / diveFullAngle);
        float rate = Mathf.Lerp(rateAtSlow, rateAtFull, sp * sp) * (1f + (diveBoost - 1f) * dive);

        _accum += rate * dt;
        int n = Mathf.Min((int)_accum, 8);
        _accum -= n;
        if (n <= 0) return;

        float air = _speed + extraAirSpeed * (0.5f + 0.5f * sp) + 10f * dive;
        float life = (spawnAhead + despawnBehind) / air;
        float alpha = brightness * (0.5f + 0.5f * sp) * (1f + 0.6f * dive);

        var ep = new ParticleSystem.EmitParams();
        ep.applyShapeToPosition = false;
        for (int i = 0; i < n; i++)
        {
            // точка на кольце; чуть чаще по бокам и сверху, реже снизу (там сам дракон)
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Lerp(ringInner, ringOuter, Mathf.Sqrt(Random.value));
            Vector2 c = new Vector2(Mathf.Cos(ang) * 1.25f, Mathf.Sin(ang) * 0.8f) * r;
            if (c.y < 0f) c.y *= 0.6f;
            if (c.magnitude < ringInner) c = c.normalized * ringInner;

            ep.position = new Vector3(c.x, c.y, spawnAhead * Random.Range(0.85f, 1f));
            ep.velocity = new Vector3(0f, 0f, -air * Random.Range(0.9f, 1.1f));
            ep.startLifetime = life;
            float w = width * Random.Range(0.7f, 1.3f);
            if (_size3D) ep.startSize3D = new Vector3(w, w, Mathf.Max(0.5f, air * lengthPerSpeed * Random.Range(0.7f, 1.2f)));
            else ep.startSize = w;   // струи Vefects: ширина хвоста = размер частицы
            ep.startColor = new Color(1f, 1f, 1f, alpha * Random.Range(0.6f, 1f));
            _ps.Emit(ep, 1);
        }
    }
}
