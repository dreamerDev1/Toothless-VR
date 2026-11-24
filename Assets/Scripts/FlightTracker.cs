using UnityEngine;

// Считает, как движется объект Flight: скорость, наклон траектории, поворот.
// Остальные скрипты (анимация, ветер, капсула) берут эти значения отсюда.
[DefaultExecutionOrder(-100)]
public class FlightTracker : MonoBehaviour
{
    [SerializeField] private float smoothing = 4f;

    public float Speed { get; private set; }        // м/с
    public float Slope { get; private set; }        // градусы: + подъём, - спуск
    public float ClimbRate { get; private set; }    // м/с по вертикали
    public float TurnRate { get; private set; }     // градусы в секунду: + вправо
    public float Acceleration { get; private set; } // м/с²

    private Vector3 _lastPosition;
    private Vector3 _lastForward;
    private bool _hasLastFrame;

    private void OnEnable()
    {
        ResetTracking();
    }

    // После телепорта дракона: иначе скачок положения посчитается огромной скоростью
    public void ResetTracking()
    {
        _hasLastFrame = false;
        Speed = Slope = ClimbRate = TurnRate = Acceleration = 0f;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 position = transform.position;
        Vector3 forward = transform.forward;

        if (!_hasLastFrame)
        {
            _lastPosition = position;
            _lastForward = forward;
            _hasLastFrame = true;
            return;
        }

        Vector3 velocity = (position - _lastPosition) / dt;
        float speed = velocity.magnitude;
        float slope = 0f;
        if (speed > 0.1f)
            slope = Mathf.Asin(Mathf.Clamp(velocity.y / speed, -1f, 1f)) * Mathf.Rad2Deg;
        float turn = Vector3.SignedAngle(Flat(_lastForward), Flat(forward), Vector3.up) / dt;

        float k = 1f - Mathf.Exp(-smoothing * dt);
        float newSpeed = Mathf.Lerp(Speed, speed, k);
        Acceleration = Mathf.Lerp(Acceleration, (newSpeed - Speed) / dt, k);
        Speed = newSpeed;
        Slope = Mathf.Lerp(Slope, slope, k);
        ClimbRate = Mathf.Lerp(ClimbRate, velocity.y, k);
        TurnRate = Mathf.Lerp(TurnRate, turn, k);

        _lastPosition = position;
        _lastForward = forward;
    }

    private static Vector3 Flat(Vector3 v)
    {
        return new Vector3(v.x, 0f, v.z);
    }
}
