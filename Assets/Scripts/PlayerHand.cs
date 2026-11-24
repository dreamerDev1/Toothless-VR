using UnityEngine;

// Рука игрока (модель из примера XR Hands). Висит внутри седла CameraOffset.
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

    private static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
    private static readonly string[] FingerJoints = { "Proximal", "Intermediate", "Distal" };
    private static readonly float[] FingerCurl = { 70f, 85f, 55f };
    private static readonly string[] ThumbJoints = { "Metacarpal", "Proximal", "Distal" };
    private static readonly float[] ThumbCurl = { 15f, 35f, 35f };

    private Transform _wrist;
    private Quaternion _modelAlign;        // как модель повёрнута относительно «кисть вперёд, ладонь к ручке»
    private Transform[] _joints;
    private Quaternion[] _jointRest;
    private Vector3[] _jointAxis;
    private float[] _jointAngle;
    private float _grip;

    private void Awake()
    {
        string p = isLeft ? "L_" : "R_";
        _wrist = TransformUtils.FindDeep(transform, p + "Wrist");
        Transform middle = TransformUtils.FindDeep(transform, p + "MiddleProximal");
        Transform middleTip = TransformUtils.FindDeep(transform, p + "MiddleTip");
        Transform index = TransformUtils.FindDeep(transform, p + "IndexProximal");
        Transform little = TransformUtils.FindDeep(transform, p + "LittleProximal");
        if (_wrist == null || middle == null || middleTip == null || index == null || little == null)
        {
            Debug.LogError($"[Hand] Не найдены кости руки {name}");
            enabled = false;
            return;
        }

        // Оси кисти: вперёд — от запястья к пальцам, нормаль ладони — туда, куда сгибаются пальцы
        Vector3 forward = (middle.position - _wrist.position).normalized;
        Vector3 across = (index.position - little.position).normalized;
        Vector3 palm = Vector3.Cross(across, forward).normalized;
        if (Vector3.Dot(middleTip.position - middle.position, palm) < 0f) palm = -palm;
        _modelAlign = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(forward, palm);

        // Суставы пальцев и оси их сгибания (к ладони)
        int count = Fingers.Length * FingerJoints.Length + ThumbJoints.Length;
        _joints = new Transform[count];
        _jointRest = new Quaternion[count];
        _jointAxis = new Vector3[count];
        _jointAngle = new float[count];
        int n = 0;
        foreach (string finger in Fingers)
            for (int j = 0; j < FingerJoints.Length; j++)
                AddJoint(ref n, p + finger + FingerJoints[j], FingerCurl[j], palm);
        for (int j = 0; j < ThumbJoints.Length; j++)
            AddJoint(ref n, p + "Thumb" + ThumbJoints[j], ThumbCurl[j], palm);
    }

    private void AddJoint(ref int n, string jointName, float angle, Vector3 palm)
    {
        Transform joint = TransformUtils.FindDeep(transform, jointName);
        if (joint == null || joint.childCount == 0) { n++; return; }
        Vector3 dir = (joint.GetChild(0).position - joint.position).normalized;
        Vector3 axis = Vector3.Cross(dir, palm).normalized;   // поворот вокруг этой оси ведёт палец к ладони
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

        // Кисть вперёд вдоль контроллера (чуть вниз), ладонь — внутрь, к ручке
        Quaternion handInController = Quaternion.LookRotation(
            Quaternion.Euler(handPitch, 0f, 0f) * Vector3.forward, isLeft ? Vector3.right : Vector3.left);
        Quaternion worldRotation = seat.rotation * rotation * handInController * Quaternion.Inverse(_modelAlign);
        transform.rotation = worldRotation;
        Vector3 wristTarget = seat.TransformPoint(position + rotation * wristOffset);
        transform.position += wristTarget - _wrist.position;

        _grip = Mathf.Lerp(_grip, targetGrip, 1f - Mathf.Exp(-12f * Time.deltaTime));
        for (int i = 0; i < _joints.Length; i++)
            if (_joints[i] != null)
                _joints[i].localRotation = _jointRest[i] * Quaternion.AngleAxis(_jointAngle[i] * _grip, _jointAxis[i]);
    }
}
