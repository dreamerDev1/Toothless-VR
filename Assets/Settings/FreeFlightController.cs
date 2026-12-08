using UnityEngine;

// Свободный полёт: дракон всегда летит вперёд, игрок управляет поворотом и высотой (SteeringInput).
// Горизонт остаётся ровным (так меньше укачивает в VR), крен показывает капсула.
// Дракон сам облетает скалы, не опускается к воде и не улетает за край карты.
public class FreeFlightController : MonoBehaviour
{
    [SerializeField] private SteeringInput input;

    [Header("Скорость, м/с")]
    [SerializeField] private float cruiseSpeed = 19.5f;
    [SerializeField] private float boostSpeed = 46f;
    [SerializeField] private float acceleration = 1.5f;       // как быстро меняется скорость
    [SerializeField] private float boostAcceleration = 4f;    // разгон при ускорении
    [SerializeField] private float takeoffTime = 3f;      // секунды разгона со скалы

    [Header("Повороты")]
    [SerializeField] private float turnRate = 40f;        // градусов в секунду
    [SerializeField] private float maxPitch = 25f;        // градусов вверх/вниз
    [SerializeField] private float pitchSmoothing = 2f;

    [Header("Границы")]
    [SerializeField] private float minHeight = 10f;
    [SerializeField] private float maxHeight = 260f;
    [SerializeField] private Vector3 areaCenter = new Vector3(0f, 0f, 450f);
    [SerializeField] private float areaRadius = 1100f;

    [Header("Облёт скал")]
    [SerializeField] private float avoidRadius = 5f;
    [SerializeField] private float lookAheadTime = 2.5f;  // секунд полёта вперёд

    private float _yaw, _pitch, _speed, _flightTime;

    // Для огненных колец: где можно летать
    public Vector3 AreaCenter => areaCenter;
    public float AreaRadius => areaRadius;
    public float MaxHeight => maxHeight;

    public float CurrentSpeed => _speed;

    private void OnEnable()
    {
        _yaw = transform.eulerAngles.y;
        _pitch = 0f;
        _speed = 0f;
        _flightTime = 0f;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || input == null) return;
        _flightTime += dt;

        float turn = input.Turn;
        float climb = input.Climb;
        Vector3 position = transform.position;

        AvoidRocks(position, ref turn, ref climb);
        StayInArea(position, ref turn);

        // Над островом «пол» выше: minHeight считаем от земли под драконом
        float floor = minHeight;
        if (Physics.Raycast(position + Vector3.up * 400f, Vector3.down, out RaycastHit ground, 800f))
            floor = Mathf.Max(floor, ground.point.y + minHeight);

        float targetPitch = climb * maxPitch;
        if (position.y < floor + 15f) targetPitch = Mathf.Max(targetPitch, Mathf.Lerp(15f, 0f, (position.y - floor) / 15f));
        if (position.y > maxHeight) targetPitch = Mathf.Min(targetPitch, -5f);

        _yaw += Mathf.Clamp(turn, -1f, 1f) * turnRate * dt;
        _pitch = Mathf.Lerp(_pitch, targetPitch, 1f - Mathf.Exp(-pitchSmoothing * dt));

        // В пике дракон разгоняется, на подъёме теряет скорость
        float takeoff = takeoffTime > 0f ? Mathf.Clamp01(_flightTime / takeoffTime) : 1f;
        float targetSpeed = Mathf.Lerp(cruiseSpeed, boostSpeed, input.Boost) - _pitch * 0.15f;
        float response = targetSpeed > _speed && input.Boost > 0.1f ? boostAcceleration : acceleration;
        _speed = Mathf.Lerp(_speed, targetSpeed * takeoff, 1f - Mathf.Exp(-response * dt));

        Quaternion rotation = Quaternion.Euler(-_pitch, _yaw, 0f);
        position += rotation * Vector3.forward * (_speed * dt);
        position.y = Mathf.Max(position.y, floor);
        transform.SetPositionAndRotation(position, rotation);
    }

    // Если впереди скала — отворачиваем в свободную сторону и набираем высоту
    private void AvoidRocks(Vector3 position, ref float turn, ref float climb)
    {
        float distance = Mathf.Max(20f, _speed * lookAheadTime);
        if (!Physics.SphereCast(position, avoidRadius, transform.forward, out RaycastHit hit, distance)) return;
        if (hit.collider.transform.IsChildOf(transform)) return;

        float danger = 1f - hit.distance / distance;
        float side = Vector3.Dot(hit.normal, transform.right) >= 0f ? 1f : -1f;
        turn = Mathf.Lerp(turn, side, danger);
        climb = Mathf.Lerp(climb, 1f, danger * 0.7f);
    }

    // За краем карты плавно поворачиваем обратно к центру
    private void StayInArea(Vector3 position, ref float turn)
    {
        Vector3 toCenter = areaCenter - position;
        toCenter.y = 0f;
        float outside = (toCenter.magnitude - areaRadius) / 150f;
        if (outside <= 0f) return;

        float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), toCenter, Vector3.up);
        turn = Mathf.Lerp(turn, Mathf.Sign(angle), Mathf.Clamp01(outside));
    }
}
