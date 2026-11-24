using UnityEngine;

// Выбирает анимацию Беззубика по полёту: подъём — взмахи, ровный полёт — планирование,
// крутой спуск — пике. На поворотах голова смотрит в сторону поворота, хвост — в обратную.
[RequireComponent(typeof(Animator))]
public class DragonFlightAnimator : MonoBehaviour
{
    [SerializeField] private FlightTracker flight;

    [Header("Выбор анимации")]
    [SerializeField] private float climbForFullFlap = 3f;    // м/с подъёма для полных взмахов
    [SerializeField] private float diveStartAngle = 14f;     // градусы спуска
    [SerializeField] private float diveFullAngle = 32f;
    [SerializeField] private float glideFlapEvery = 7f;      // секунды, 0 = не махать в планировании
    [SerializeField] private float glideFlapDuration = 2.3f;
    [SerializeField] private float blendTime = 0.6f;

    [Header("Повороты")]
    [SerializeField] private string headBone = "HeadControl.1";
    [SerializeField] private string[] tailBones = { "Tail.1", "TailBendy.1", "TailBendy.003", "Tail.4" };
    [SerializeField] private float headTurnPerDegree = 0.35f;
    [SerializeField] private float maxHeadTurn = 22f;
    [SerializeField] private float tailTurnPerDegree = 0.12f;

    // Параметр blend tree в ToothlessFlight.controller: -1 пике, 0 планирование, 1 взмахи
    private static readonly int FlightParam = Animator.StringToHash("Flight");

    private Animator _animator;
    private Transform _head;
    private Transform[] _tail;
    private float _blend, _blendVelocity;
    private float _turn, _turnVelocity;
    private float _glideTimer;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _head = TransformUtils.FindDeep(transform, headBone);
        _tail = new Transform[tailBones.Length];
        for (int i = 0; i < tailBones.Length; i++)
            _tail[i] = TransformUtils.FindDeep(transform, tailBones[i]);
    }

    private void Update()
    {
        if (flight == null) return;

        float target = ChooseAnimation(Time.deltaTime);
        _blend = Mathf.SmoothDamp(_blend, target, ref _blendVelocity, blendTime);
        _animator.SetFloat(FlightParam, _blend);

        float targetTurn = Mathf.Clamp(flight.TurnRate * headTurnPerDegree, -maxHeadTurn, maxHeadTurn);
        _turn = Mathf.SmoothDamp(_turn, targetTurn, ref _turnVelocity, 0.5f);
    }

    private float ChooseAnimation(float dt)
    {
        if (flight.Speed < 0.5f) return 0f;

        float descent = -flight.Slope;
        if (descent > diveStartAngle)
            return -Mathf.Clamp01((descent - diveStartAngle) / (diveFullAngle - diveStartAngle));

        if (flight.ClimbRate > 0.6f)
            return Mathf.Clamp01(flight.ClimbRate / climbForFullFlap);

        _glideTimer += dt;
        bool flapNow = glideFlapEvery > 0f && _glideTimer % glideFlapEvery < glideFlapDuration;
        return flapNow ? 0.85f : 0f;
    }

    // LateUpdate идёт после Animator, поэтому поворот добавляется поверх анимации
    private void LateUpdate()
    {
        if (flight == null || Mathf.Abs(_turn) < 0.01f) return;

        Vector3 up = flight.transform.up;
        if (_head != null)
            _head.rotation = Quaternion.AngleAxis(_turn, up) * _head.rotation;

        for (int i = 0; i < _tail.Length; i++)
        {
            if (_tail[i] == null) continue;
            float angle = -_turn * tailTurnPerDegree * (i + 1);
            _tail[i].rotation = Quaternion.AngleAxis(angle, up) * _tail[i].rotation;
        }
    }
}
