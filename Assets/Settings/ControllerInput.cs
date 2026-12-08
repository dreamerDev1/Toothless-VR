using UnityEngine;
using UnityEngine.XR;

// Чтение контроллеров Quest через XR Input (работает с OpenXR).
// Позиции и повороты — в пространстве трекинга шлема.
public static class ControllerInput
{
    private static InputDevice Device(bool left)
    {
        return InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
    }

    public static bool TryGetPose(bool left, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        InputDevice device = Device(left);
        return device.isValid
            && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position)
            && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation);
    }

    public static float Trigger(bool left)
    {
        return Device(left).TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float value) ? value : 0f;
    }

    public static float Grip(bool left)
    {
        return Device(left).TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float value) ? value : 0f;
    }

    public static bool TriggerPressed(bool left)
    {
        return Device(left).TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool value) && value;
    }

    // Кнопка B на правом или Y на левом контроллере
    public static bool SecondaryPressed(bool left)
    {
        return Device(left).TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool value) && value;
    }
}
