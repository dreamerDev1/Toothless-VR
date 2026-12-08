using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Управление драконом наклоном контроллеров: игрок держит их как рукояти седла.
// Наклон рук вправо/влево — вираж, на себя/от себя — подъём/пике, курки — ускорение.
// Берётся среднее по обоим контроллерам. Без шлема: A/D — поворот, W/S — вверх/вниз, Shift — ускорение.
public class SteeringInput : MonoBehaviour
{
    [SerializeField] private float deadZone = 5f;     // градусы, мелкие движения рук не считаются
    [SerializeField] private float fullAngle = 30f;   // наклон, при котором поворот максимальный

    public float Turn { get; private set; }     // -1 влево, +1 вправо
    public float Climb { get; private set; }    // -1 вниз, +1 вверх
    public float Boost { get; private set; }    // 0..1
    public bool UsingControllers { get; private set; }

    private Quaternion _neutralLeft = Quaternion.identity;
    private Quaternion _neutralRight = Quaternion.identity;

    // Запомнить, как игрок держит руки сейчас: это положение «прямо»
    public void CaptureNeutral()
    {
        if (ControllerInput.TryGetPose(true, out _, out Quaternion left)) _neutralLeft = left;
        if (ControllerInput.TryGetPose(false, out _, out Quaternion right)) _neutralRight = right;
    }

    private void Update()
    {
        bool hasLeft = ControllerInput.TryGetPose(true, out _, out Quaternion left);
        bool hasRight = ControllerInput.TryGetPose(false, out _, out Quaternion right);
        UsingControllers = hasLeft || hasRight;

        if (UsingControllers)
        {
            float pitch = 0f, roll = 0f;
            int count = 0;
            if (hasLeft) { AddTilt(_neutralLeft, left, ref pitch, ref roll); count++; }
            if (hasRight) { AddTilt(_neutralRight, right, ref pitch, ref roll); count++; }
            pitch /= count;
            roll /= count;

            // Контроллер носом вниз (от себя) — пике; правый край вниз — поворот вправо
            Climb = -Shape(pitch);
            Turn = -Shape(roll);
            Boost = Mathf.Max(ControllerInput.Trigger(true), ControllerInput.Trigger(false));
            return;
        }

        ReadKeyboard();
    }

    private static void AddTilt(Quaternion neutral, Quaternion current, ref float pitch, ref float roll)
    {
        Vector3 e = (Quaternion.Inverse(neutral) * current).eulerAngles;
        pitch += Mathf.DeltaAngle(0f, e.x);
        roll += Mathf.DeltaAngle(0f, e.z);
    }

    // Угол -> -1..1 с мёртвой зоной
    private float Shape(float angle)
    {
        float a = Mathf.Max(0f, Mathf.Abs(angle) - deadZone) / (fullAngle - deadZone);
        return Mathf.Sign(angle) * Mathf.Clamp01(a);
    }

    private void ReadKeyboard()
    {
        float turn = 0f, climb = 0f, boost = 0f;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.aKey.isPressed) turn -= 1f;
            if (kb.dKey.isPressed) turn += 1f;
            if (kb.wKey.isPressed) climb += 1f;
            if (kb.sKey.isPressed) climb -= 1f;
            if (kb.leftShiftKey.isPressed) boost = 1f;
        }
#endif
        // Плавно, как будто наклоняешь руки
        float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
        Turn = Mathf.Lerp(Turn, turn, k);
        Climb = Mathf.Lerp(Climb, climb, k);
        Boost = Mathf.Lerp(Boost, boost, k);
    }
}
