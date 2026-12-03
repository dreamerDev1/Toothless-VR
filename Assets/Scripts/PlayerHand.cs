using UnityEngine;

// Рука игрока в перчатке. Модель рук (PolyOne Free VR Hands) одна на обе руки,
// поэтому на объекте два таких компонента: для левой и для правой.
// В шлеме кисть повторяет контроллер, пальцы держат рукоять и сильнее сжимаются кнопкой Grip.
// Без шлема рука лежит на рукояти седла и наклоняется вместе с управлением.
public class PlayerHand : MonoBehaviour
{
    [SerializeField] private bool isLeft;
    [SerializeField] private VRHeadTracking head;
    [SerializeField] private SteeringInput steering;

    [Header("Без шлема: рукоять седла (в осях седла)")]
    [SerializeField] private Vector3 restPosition = new Vector3(0.18f, -0.32f, 0.36f);

    [Header("Посадка кисти на контроллер")]
    [SerializeField] private Vector3 wristOffset = new Vector3(0f, -0.02f, -0.08f);
    [SerializeField] private float handPitch = 30f;   // кисть наклонена вниз относительно контроллера

    [Header("Пальцы")]
    [Range(0f, 1f)] [SerializeField] private float relaxedGrip = 0.6f;

    private static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };
    private static readonly float[] FingerCurl = { 60f, 70f, 45f };   // у основания, середина, кончик
    private static readonly float[] ThumbCurl = { 10f, 25f, 25f };

    private Transform _arm;                // предплечье: двигаем его, кисть идёт следом
    private Transform _wrist;
    private Quaternion _wristAlign;        // поворот кисти относительно «пальцы вперёд, ладонь к рукояти»
    private Transform[] _joints;
    private Quaternion[] _jointRest;
    private Vector3[] _jointAxis;
    private float[] _jointAngle;
    private float _grip;

    private void Awake()
    {
        string side = isLeft ? "J_Left" : "J_Right";
        _wrist = TransformUtils.FindDeep(transform, side + "_Hand");
        Transform middle = TransformUtils.FindDeep(transform, side + "_HandMiddle1");
        Transform middleTip = TransformUtils.FindDeep(transform, side + "_HandMiddle4");
        Transform index = TransformUtils.FindDeep(transform, side + "_HandIndex1");
        Transform pinky = TransformUtils.FindDeep(transform, side + "_HandPinky1");
        if (_wrist == null || middle == null || middleTip == null || index == null || pinky == null)
        {
            Debug.LogError($"[Hand] Не найдены кости руки {side}");
            enabled = false;
            return;
        }
        _arm = _wrist.parent;

        // Оси кисти: вперёд — от запястья к пальцам, ладонь — туда, куда чуть согнуты пальцы
        Vector3 forward = (middle.position - _wrist.position).normalized;
        Vector3 across = (index.position - pinky.position).normalized;
        Vector3 palm = Vector3.Cross(across, forward).normalized;
        if (Vector3.Dot(middleTip.position - middle.position, palm) < 0f) palm = -palm;
        _wristAlign = Quaternion.Inverse(_wrist.rotation) * Quaternion.LookRotation(forward, palm);

        // Рукоять лежит поперёк ладони: пальцы сгибаются к ней, большой палец — к её середине
        Vector3 grip = _wrist.position + forward * 0.075f + palm * 0.03f;

        int count = Fingers.Length * 3 + 3;
        _joints = new Transform[count];
        _jointRest = new Quaternion[count];
        _jointAxis = new Vector3[count];
        _jointAngle = new float[count];
        int n = 0;
        foreach (string finger in Fingers)
            for (int j = 0; j < 3; j++)
                AddJoint(ref n, $"{side}_Hand{finger}{j + 1}", FingerCurl[j], grip, across);
        for (int j = 0; j < 3; j++)
            AddJoint(ref n, $"{side}_HandThumb{j + 1}", ThumbCurl[j], grip, Vector3.zero);
    }

    // Ось сгиба выбираем так, чтобы сустав поворачивался к рукояти: каждый палец — к своему
    // месту на ней (без бокового завала), большой палец — к её середине
    private void AddJoint(ref int n, string jointName, float angle, Vector3 grip, Vector3 handle)
    {
        Transform joint = TransformUtils.FindDeep(transform, jointName);
        if (joint == null || joint.childCount == 0) { n++; return; }
        Vector3 dir = (joint.GetChild(0).position - joint.position).normalized;
        Vector3 target = grip + handle * Vector3.Dot(joint.position - grip, handle);
        Vector3 axis = Vector3.Cross(dir, target - joint.position).normalized;
        _joints[n] = joint;
        _jointRest[n] = joint.localRotation;
        _jointAxis[n] = Quaternion.Inverse(joint.rotation) * axis;
        _jointAngle[n] = angle;
        n++;
    }

    private void LateUpdate()
    {
        Transform seat = transform.parent;
        if (seat == null) return;

        Vector3 position;
        Quaternion rotation;
        float targetGrip;
        if (head != null && ControllerInput.TryGetPose(isLeft, out Vector3 p, out Quaternion r))
        {
            position = head.TrackingToSeat(p);
            rotation = head.TrackingToSeat(r);
            targetGrip = Mathf.Lerp(relaxedGrip, 1f, ControllerInput.Grip(isLeft));
        }
        else
        {
            // Без шлема: на рукояти седла, наклон рук показывает управление
            position = new Vector3(isLeft ? -restPosition.x : restPosition.x, restPosition.y, restPosition.z);
            float turn = steering != null ? steering.Turn : 0f;
            float climb = steering != null ? steering.Climb : 0f;
            rotation = Quaternion.Euler(-climb * 25f, 0f, -turn * 25f);
            targetGrip = 0.9f;
        }

        // Кисть вперёд вдоль контроллера (чуть вниз), ладонь — внутрь, к рукояти
        Quaternion handInController = Quaternion.LookRotation(
            Quaternion.Euler(handPitch, 0f, 0f) * Vector3.forward, isLeft ? Vector3.right : Vector3.left);
        Quaternion wristRotation = seat.rotation * rotation * handInController * Quaternion.Inverse(_wristAlign);
        _arm.rotation = wristRotation * Quaternion.Inverse(_wrist.localRotation);
        Vector3 wristTarget = seat.TransformPoint(position + rotation * wristOffset);
        _arm.position += wristTarget - _wrist.position;

        _grip = Mathf.Lerp(_grip, targetGrip, 1f - Mathf.Exp(-12f * Time.deltaTime));
        for (int i = 0; i < _joints.Length; i++)
            if (_joints[i] != null)
                _joints[i].localRotation = _jointRest[i] * Quaternion.AngleAxis(_jointAngle[i] * _grip, _jointAxis[i]);
    }
}
