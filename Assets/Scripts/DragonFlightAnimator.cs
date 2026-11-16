using UnityEngine;

/// <summary>
/// Выбирает анимацию Беззубика по тому, как летит Flight: на подъёме — взмахи, на ровном —
/// планирование с редкими сериями взмахов, в крутом снижении — пике со сложенными крыльями.
/// Поверх анимации на виражах голова поворачивается в сторону поворота, хвост — в обратную.
/// Вешается на модель дракона (объект с Animator, контроллер ToothlessFlight).
/// </summary>
[RequireComponent(typeof(Animator))]
public class DragonFlightAnimator : MonoBehaviour
{
    [Tooltip("Объект Flight, который едет по трассе")]
    [SerializeField] private Transform flight;

    [Header("Когда махать")]
    [Tooltip("Скорость набора высоты (м/с), при которой взмахи полные")]
    [SerializeField] private float climbForFullFlap = 3f;
    [Tooltip("С какого угла снижения (°) начинается пике")]
    [SerializeField] private float diveStartAngle = 14f;
    [Tooltip("При каком угле снижения (°) крылья сложены полностью")]
    [SerializeField] private float diveFullAngle = 32f;
    [Tooltip("Серия взмахов в планировании раз в N секунд (0 = не махать)")]
    [SerializeField] private float glideFlapEvery = 7f;
    [SerializeField] private float glideFlapDuration = 2.3f;
    [Tooltip("Плавность переходов, сек")]
    [SerializeField] private float blendTime = 0.6f;

    [Header("Виражи")]
    [SerializeField] private string headBone = "HeadControl.1";
    [SerializeField] private string[] tailBones = { "Tail.1", "TailBendy.1", "TailBendy.003", "Tail.4" };
    [Tooltip("Градусов поворота головы на 1 °/с поворота")]
    [SerializeField] private float lookPerTurn = 0.35f;
    [SerializeField] private float maxLook = 22f;
    [SerializeField] private float tailPerTurn = 0.12f;

    private static readonly int FlightParam = Animator.StringToHash("Flight");
    private Animator _anim;
    private Transform _head;
    private Transform[] _tail;
    private Vector3 _lastPos, _lastFwd;
    private bool _init;
    private float _value, _valueVel, _turn, _turnVel, _glideTimer;

    private void Awake()
    {
        _anim = GetComponent<Animator>();
        _anim.applyRootMotion = false;
        _head = Find(transform, headBone);
        _tail = new Transform[tailBones.Length];
        for (int i = 0; i < tailBones.Length; i++) _tail[i] = Find(transform, tailBones[i]);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || flight == null) return;

        Vector3 pos = flight.position, fwd = flight.forward;
        if (!_init) { _lastPos = pos; _lastFwd = fwd; _init = true; return; }

        Vector3 vel = (pos - _lastPos) / dt;
        float speed = vel.magnitude;
        float climb = vel.y;
        float slope = speed > 0.1f ? Mathf.Asin(Mathf.Clamp(vel.y / speed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
        float yawRate = Vector3.SignedAngle(Vector3.ProjectOnPlane(_lastFwd, Vector3.up),
                                            Vector3.ProjectOnPlane(fwd, Vector3.up), Vector3.up) / dt;
        _lastPos = pos; _lastFwd = fwd;

        // -1 = пике, 0 = планирование, 1 = взмахи
        float target;
        if (-slope > diveStartAngle)
            target = -Mathf.Clamp01((-slope - diveStartAngle) / Mathf.Max(1f, diveFullAngle - diveStartAngle));
        else if (climb > 0.6f)
            target = Mathf.Clamp01(climb / climbForFullFlap);
        else
        {
            target = 0f;
            if (glideFlapEvery > 0f)
            {
                _glideTimer += dt;
                if (_glideTimer % glideFlapEvery < glideFlapDuration) target = 0.85f;
            }
        }
        if (speed < 0.5f) target = 0f;   // стоим на скале

        _value = Mathf.SmoothDamp(_value, target, ref _valueVel, blendTime);
        _anim.SetFloat(FlightParam, _value);

        float targetTurn = Mathf.Clamp(yawRate * lookPerTurn, -maxLook, maxLook);
        _turn = Mathf.SmoothDamp(_turn, targetTurn, ref _turnVel, 0.5f);
    }

    // После Animator: добавляем поворот головы и хвоста поверх клипа
    private void LateUpdate()
    {
        if (flight == null || Mathf.Abs(_turn) < 0.01f) return;
        Vector3 up = flight.up;
        if (_head != null) _head.rotation = Quaternion.AngleAxis(_turn, up) * _head.rotation;
        for (int i = 0; i < _tail.Length; i++)
            if (_tail[i] != null)
                _tail[i].rotation = Quaternion.AngleAxis(-_turn * tailPerTurn * (i + 1), up) * _tail[i].rotation;
    }

    private static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var r = Find(c, name);
            if (r != null) return r;
        }
        return null;
    }
}
